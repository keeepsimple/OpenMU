// <copyright file="WorldBossRaidPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;

using System.Runtime.InteropServices;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Bots;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;
using MUnique.OpenMU.GameLogic.Views.Inventory;
using MUnique.OpenMU.GameLogic.Views.World;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A periodic event plugin which runs the world boss raids: it announces the raid, spawns the
/// rotating boss with a server-wide shared health bar, tracks the damage of human players and bots,
/// rewards the human players by rank and coordinates the participating AI bots.
/// </summary>
[PlugIn]
[Display(Name = nameof(PlugInResources.WorldBossRaidPlugIn_Name), Description = nameof(PlugInResources.WorldBossRaidPlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("B5E4F2D8-6C3A-4A91-9E7B-1D2C5F8A6E34")]
public class WorldBossRaidPlugIn : PeriodicTaskBasePlugIn<WorldBossRaidConfiguration, WorldBossRaidGameServerState>,
    ISupportDefaultCustomConfiguration,
    IAttackableGotHitPlugIn,
    IObjectAddedToMapPlugIn,
    IPlayerStateChangedPlugIn,
    IDisabledByDefault
{
    /// <summary>
    /// Gets or sets the random roll in [0, 1) used for the item rewards. Replaceable for tests.
    /// </summary>
    internal Func<double> ItemRewardRoll { get; set; } = Rand.NextDouble;

    /// <summary>
    /// Gets the active world boss raid plugin of the specified game context.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <returns>The active plugin, or <c>null</c> when the plugin is not active.</returns>
    public static WorldBossRaidPlugIn? GetActivePlugIn(IGameContext gameContext)
        => gameContext.PlugInManager.GetActivePlugInsOf<IPeriodicTaskPlugIn>().OfType<WorldBossRaidPlugIn>().FirstOrDefault();

    /// <summary>
    /// Gets the configuration of the world boss raid plugin of the specified game context.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <returns>The configuration, or <c>null</c> when the plugin is not active or not configured.</returns>
    public static WorldBossRaidConfiguration? GetConfiguration(IGameContext gameContext)
        => GetActivePlugIn(gameContext)?.Configuration;

    /// <inheritdoc />
    public object CreateDefaultConfig() => WorldBossRaidConfiguration.CreateDefault();

    /// <summary>
    /// Gets the raid state of the specified game context.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <returns>The raid state.</returns>
    public WorldBossRaidGameServerState GetState(IGameContext gameContext) => this.GetStateByGameContext(gameContext);

    /// <summary>
    /// Determines whether the plugin runs on the game server which owns the specified context.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <returns><c>true</c> if the plugin is enabled on the server; otherwise, <c>false</c>.</returns>
    public bool IsEnabledOn(IGameContext gameContext) => this.IsEnabledOnContext(gameContext);

    /// <summary>
    /// Gets the current raid state as seen by the specified player, e.g. for the <c>/worldboss</c> command.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <param name="player">The receiving player.</param>
    /// <returns>The current raid state update.</returns>
    public WorldBossRaidStateUpdate GetRaidStateUpdate(IGameContext gameContext, Player player)
        => this.CreateStateUpdate(this.GetStateByGameContext(gameContext), player);

    /// <inheritdoc />
    public override async ValueTask ExecuteTaskAsync(GameContext gameContext)
    {
        var state = this.GetStateByGameContext(gameContext);
        if (!await state.ExecutionLock.WaitAsync(0).ConfigureAwait(false))
        {
            return;
        }

        try
        {
            if (state.BossDefeated && state.State == PeriodicTaskState.Started)
            {
                // The boss died between two periodic ticks: finish the run right away.
                state.NextRunUtc = DateTime.MinValue;
            }

            await base.ExecuteTaskAsync(gameContext).ConfigureAwait(false);

            var configuration = this.Configuration;
            if (configuration is not null
                && state.CurrentBoss is not null
                && state.State is (PeriodicTaskState.Prepared or PeriodicTaskState.Started)
                && this.IsEnabledOnContext(gameContext))
            {
                var now = DateTime.UtcNow;
                if (now >= state.NextBroadcastUtc)
                {
                    state.NextBroadcastUtc = now.AddSeconds(configuration.GetEffectiveBroadcastIntervalSeconds());
                    await this.BroadcastStateAsync(state).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            state.ExecutionLock.Release();
        }
    }

    /// <inheritdoc />
    public void AttackableGotHit(IAttackable attackable, IAttacker attacker, HitInfo hitInfo)
    {
        if (attackable is not Monster monster)
        {
            return;
        }

        var player = attacker as Player ?? (attacker as IPlayerSurrogate)?.Owner;
        if (player is null)
        {
            return;
        }

        var state = this.GetStateByGameContext(player.GameContext);
        if (state.State != PeriodicTaskState.Started || !ReferenceEquals(state.BossMonster, monster))
        {
            return;
        }

        state.DamageTracker.AddDamage(player, hitInfo.TotalDamage);
    }

    /// <inheritdoc />
    public async ValueTask ObjectAddedToMapAsync(GameMap map, ILocateable addedObject)
    {
        if (addedObject is not Player player
            || player.Account?.IsBot == true
            || player.SelectedCharacter is null)
        {
            return;
        }

        var state = this.GetStateByGameContext(player.GameContext);
        if (state.CurrentBoss is not { } boss
            || state.State is not (PeriodicTaskState.Prepared or PeriodicTaskState.Started)
            || map.Definition.Number != boss.MapNumber)
        {
            return;
        }

        await this.SendStateToPlayerAsync(state, player).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask PlayerStateChangedAsync(Player player, State previousState, State currentState)
    {
        if (player.Account?.IsBot == true
            || previousState != PlayerState.CharacterSelection
            || currentState != PlayerState.EnteredWorld)
        {
            return;
        }

        var state = this.GetStateByGameContext(player.GameContext);
        if (state.CurrentBoss is null
            || state.State is not (PeriodicTaskState.Prepared or PeriodicTaskState.Started))
        {
            return;
        }

        await this.SendStateToPlayerAsync(state, player).ConfigureAwait(false);
    }

    /// <summary>
    /// Picks the boss of the next raid. Equal weights rotate in order starting at <paramref name="nextIndex"/>;
    /// otherwise the boss is drawn randomly by <see cref="WorldBossDefinition.SpawnWeight"/>, so rare bosses appear less often.
    /// </summary>
    /// <param name="bosses">The configured bosses, at least one.</param>
    /// <param name="nextIndex">The rotation index.</param>
    /// <param name="roll">A random value in [0, 1).</param>
    /// <returns>The index of the picked boss.</returns>
    internal static int PickBossIndex(IList<WorldBossDefinition> bosses, int nextIndex, double roll)
    {
        var rotationIndex = ((nextIndex % bosses.Count) + bosses.Count) % bosses.Count;
        var total = bosses.Sum(b => (long)Math.Max(0, b.SpawnWeight));
        if (total <= 0 || bosses.All(b => b.SpawnWeight == bosses[0].SpawnWeight))
        {
            return rotationIndex;
        }

        var remaining = roll * total;
        var lastEnabled = rotationIndex;
        for (var i = 0; i < bosses.Count; i++)
        {
            if (bosses[i].SpawnWeight <= 0)
            {
                continue;
            }

            lastEnabled = i;
            remaining -= bosses[i].SpawnWeight;
            if (remaining < 0)
            {
                return i;
            }
        }

        return lastEnabled;
    }

    /// <summary>
    /// Rolls the item rewards of the boss for a player: every reward whose maximum rank covers
    /// <paramref name="playerRank"/> is rolled once, in list order.
    /// </summary>
    /// <param name="boss">The boss.</param>
    /// <param name="playerRank">The 1-based damage rank of the player; zero or less means no rewards.</param>
    /// <param name="roll">Gets a random value in [0, 1).</param>
    /// <param name="canWear">Determines whether the player can use the reward; if not, it's skipped without consuming a roll.</param>
    /// <returns>The rewards which the player won.</returns>
    internal static IEnumerable<WorldBossItemReward> RollItemRewards(WorldBossDefinition boss, int playerRank, Func<double> roll, Func<WorldBossItemReward, bool> canWear)
    {
        if (playerRank <= 0)
        {
            yield break;
        }

        foreach (var reward in boss.ItemRewards)
        {
            if (playerRank <= reward.MaximumRank && canWear(reward) && roll() < reward.Chance)
            {
                yield return reward;
            }
        }
    }

    /// <inheritdoc />
    protected override WorldBossRaidGameServerState CreateState(IGameContext gameContext)
        => new(gameContext);

    /// <inheritdoc />
    protected override ValueTask OnPrepareEventAsync(WorldBossRaidGameServerState state)
    {
        var configuration = this.Configuration;
        state.ResetForNewRaid();
        if (configuration?.Bosses is not { Count: > 0 } bosses)
        {
            state.CurrentBoss = null;
            return ValueTask.CompletedTask;
        }

        var index = PickBossIndex(bosses, state.NextBossIndex, Rand.NextDouble());
        state.CurrentBoss = bosses[index];
        state.NextBossIndex = (index + 1) % bosses.Count;
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override async ValueTask OnPreparedAsync(WorldBossRaidGameServerState state)
    {
        var configuration = this.Configuration;
        var boss = state.CurrentBoss;
        if (configuration is null || boss is null)
        {
            return;
        }

        var interval = configuration.GetEffectiveBroadcastIntervalSeconds();
        state.NextBroadcastUtc = DateTime.UtcNow.AddSeconds(interval);
        await this.BroadcastStateAsync(state).ConfigureAwait(false);
        await this.BroadcastCountdownMessageAsync(state, boss).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override async ValueTask OnStartedAsync(WorldBossRaidGameServerState state)
    {
        var configuration = this.Configuration;
        var boss = state.CurrentBoss;
        if (configuration is null || boss is null)
        {
            state.SpawnFailed = true;
            state.NextRunUtc = DateTime.MinValue;
            return;
        }

        var logger = state.Context.LoggerFactory.CreateLogger(this.GetType().Name);
        var monsterDefinition = state.Context.Configuration.Monsters
            .FirstOrDefault(monster => monster.Number == boss.BossMonsterNumber && monster.IsActive);
        if (monsterDefinition is null)
        {
            logger.LogWarning("World boss raid: monster definition {MonsterNumber} of boss {Boss} was not found.", boss.BossMonsterNumber, boss.BossName);
            state.SpawnFailed = true;
            state.NextRunUtc = DateTime.MinValue;
            return;
        }

        var gameMap = await state.Context.GetMapAsync(boss.MapNumber).ConfigureAwait(false);
        if (gameMap is null)
        {
            logger.LogWarning("World boss raid: map {MapNumber} of boss {Boss} was not found.", boss.MapNumber, boss.BossName);
            state.SpawnFailed = true;
            state.NextRunUtc = DateTime.MinValue;
            return;
        }

        var spawnPoint = this.GetSpawnPoint(gameMap, boss);
        var area = new MonsterSpawnArea
        {
            GameMap = gameMap.Definition,
            MonsterDefinition = monsterDefinition,
            SpawnTrigger = SpawnTrigger.OnceAtEventStart,
            Quantity = 1,
            X1 = spawnPoint.X,
            X2 = spawnPoint.X,
            Y1 = spawnPoint.Y,
            Y2 = spawnPoint.Y,
        };

        var intelligence = new BasicMonsterIntelligence();
        var monster = new Monster(
            area,
            monsterDefinition,
            gameMap,
            state.Context.DropGenerator,
            intelligence,
            state.Context.PlugInManager,
            state.Context.PathFinderPool);

        var healthMultiplier = boss.HealthMultiplier > 0 ? boss.HealthMultiplier : 1.0f;
        var healthElement = new SimpleElement(healthMultiplier, AggregateType.Multiplicate);
        monster.Attributes.AddElement(healthElement, Stats.MaximumHealth);
        monster.Initialize();
        await gameMap.AddAsync(monster).ConfigureAwait(false);
        monster.OnSpawn();

        state.BossMonster = monster;
        state.BossMap = gameMap;
        state.StartedAtUtc = DateTime.UtcNow;
        state.KillerName = string.Empty;
        state.BossDefeated = false;
        state.SpawnFailed = false;

        EventHandler<DeathInformation> diedHandler = (_, e) =>
        {
            state.KillerName = e.KillerName;
            state.BossDefeated = true;
            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
        };
        state.BossDiedHandler = diedHandler;
        monster.Died += diedHandler;

        try
        {
            var assignedBots = BotWorldBossRaidCoordinator.AssignRaidBots(state.Context, boss, configuration, state.NextRunUtc);
            state.AssignedBotCount = assignedBots.Count;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "World boss raid: failed to assign AI bots to boss {Boss}.", boss.BossName);
        }

        await this.BroadcastStateAsync(state).ConfigureAwait(false);
        await this.BroadcastStartMessageAsync(state, boss).ConfigureAwait(false);
        state.NextBroadcastUtc = DateTime.UtcNow.AddSeconds(configuration.GetEffectiveBroadcastIntervalSeconds());
        logger.LogInformation(
            "World boss raid started: {Boss} on map {MapNumber} at ({X}, {Y}) with {Health} health and {Bots} bot(s).",
            this.GetBossName(state),
            boss.MapNumber,
            spawnPoint.X,
            spawnPoint.Y,
            monster.Health,
            state.AssignedBotCount);
    }

    /// <inheritdoc />
    protected override async ValueTask OnFinishedAsync(WorldBossRaidGameServerState state)
    {
        var logger = state.Context.LoggerFactory.CreateLogger(this.GetType().Name);
        var boss = state.CurrentBoss;
        BotWorldBossRaidCoordinator.ClearRaidBots(state.Context);

        var wasSpawnFailed = state.SpawnFailed;
        var bossName = this.GetBossName(state);
        var outcome = state.BossDefeated ? WorldBossRaidOutcome.Defeated : WorldBossRaidOutcome.Escaped;
        var durationSeconds = state.StartedAtUtc == DateTime.MinValue
            ? (ushort)0
            : (ushort)Math.Clamp((int)Math.Round((DateTime.UtcNow - state.StartedAtUtc).TotalSeconds), 0, ushort.MaxValue);

        await this.RemoveBossMonsterAsync(state).ConfigureAwait(false);

        // The base class already switched the state to NotStarted, so this sends the Inactive phase
        // which hides the HUD on all clients.
        await this.BroadcastStateAsync(state).ConfigureAwait(false);

        if (!wasSpawnFailed && boss is not null)
        {
            await this.RewardAndSendResultsAsync(state, boss, outcome, bossName, durationSeconds).ConfigureAwait(false);
            await this.BroadcastEndMessageAsync(state, outcome, bossName).ConfigureAwait(false);
        }

        logger.LogInformation(
            "World boss raid finished: {Boss} {Outcome} after {Duration} second(s).",
            bossName,
            outcome,
            durationSeconds);

        state.ResetForNewRaid();
        state.CurrentBoss = null;
    }

    private static uint GetExpectedMaximumHealth(WorldBossDefinition boss, MonsterDefinition? definition)
    {
        var baseHealth = definition?.Attributes?.FirstOrDefault(attribute => attribute.AttributeDefinition == Stats.MaximumHealth)?.Value ?? 1f;
        var multiplier = boss.HealthMultiplier > 0 ? boss.HealthMultiplier : 1f;
        return (uint)Math.Max(1, Math.Round(baseHealth * (double)multiplier));
    }

    private static string GetMapName(WorldBossRaidGameServerState state, Player player, WorldBossDefinition boss)
    {
        var mapDefinition = state.Context.Configuration.Maps.FirstOrDefault(map => map.Number == boss.MapNumber);
        return mapDefinition?.Name.GetTranslation(player.Culture) ?? boss.MapNumber.ToString();
    }

    private static async ValueTask GiveItemRewardAsync(Player player, WorldBossItemReward reward)
    {
        var definition = player.GameContext.Configuration.Items
            .FirstOrDefault(i => i.Group == reward.ItemGroup && i.Number == reward.ItemNumber);
        if (definition is null)
        {
            player.Logger.LogWarning("World boss item reward {Group}/{Number} skipped: no such item definition.", reward.ItemGroup, reward.ItemNumber);
            return;
        }

        var item = new TemporaryItem { Definition = definition, Level = reward.ItemLevel };
        item.Durability = item.GetMaximumDurabilityOfOnePiece();
        if (player.Inventory is { } inventory
            && inventory.CheckInvSpace(item) is { } slot
            && await inventory.AddItemAsync(slot, item).ConfigureAwait(false))
        {
            var inventoryItem = inventory.GetItem(slot)!;
            await player.InvokeViewPlugInAsync<IItemAppearPlugIn>(p => p.ItemAppearAsync(inventoryItem)).ConfigureAwait(false);
        }
        else if (player.CurrentMap is { } map)
        {
            await map.AddAsync(new DroppedItem(item, player.Position, map, player, player.GetAsEnumerable())).ConfigureAwait(false);
        }
        else
        {
            player.Logger.LogWarning("World boss reward item {Item} of player {Player} is lost: the inventory is full and the player is on no map.", item, player);
        }
    }

    private async ValueTask ForEachHumanPlayerAsync(IGameContext gameContext, Func<Player, Task> action)
    {
        var players = await gameContext.GetPlayersAsync().ConfigureAwait(false);
        foreach (var player in players)
        {
            if (player.Account?.IsBot == true || player.PlayerState.CurrentState.IsDisconnectedOrFinished())
            {
                continue;
            }

            try
            {
                await action(player).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                player.Logger.LogDebug(ex, "Unexpected error while handling world boss raid notification.");
            }
        }
    }

    private string GetBossName(WorldBossRaidGameServerState state)
    {
        if (state.CurrentBoss is { } boss && !string.IsNullOrWhiteSpace(boss.BossName))
        {
            return boss.BossName;
        }

        var definition = state.BossMonster?.Definition
                         ?? (state.CurrentBoss is { } currentBoss
                             ? state.Context.Configuration.Monsters.FirstOrDefault(monster => monster.Number == currentBoss.BossMonsterNumber)
                             : null);
        return (definition is { } monsterDefinition ? monsterDefinition.Designation.ValueInNeutralLanguage : null)
               ?? state.CurrentBoss?.BossName
               ?? string.Empty;
    }

    private Point GetSpawnPoint(GameMap gameMap, WorldBossDefinition boss)
    {
        var configured = new Point(boss.PosX, boss.PosY);
        if (gameMap.Terrain.WalkMap[configured.X, configured.Y]
            && !gameMap.Terrain.SafezoneMap[configured.X, configured.Y])
        {
            return configured;
        }

        return gameMap.Terrain.RandomWalkableCoordinate ?? configured;
    }

    private async ValueTask RemoveBossMonsterAsync(WorldBossRaidGameServerState state)
    {
        if (state.BossMonster is not { } monster)
        {
            return;
        }

        if (state.BossDiedHandler is { } handler)
        {
            monster.Died -= handler;
            state.BossDiedHandler = null;
        }

        state.BossMonster = null;
        if (monster.IsDisposed || monster.IsDisposing)
        {
            return;
        }

        try
        {
            await monster.CurrentMap.RemoveAsync(monster).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            state.Context.LoggerFactory.CreateLogger(this.GetType().Name).LogDebug(ex, "Could not remove the world boss from its map.");
        }

        monster.Dispose();
    }

    private WorldBossRaidStateUpdate CreateStateUpdate(WorldBossRaidGameServerState state, Player player)
    {
        var boss = state.CurrentBoss;
        var phase = state.State switch
        {
            PeriodicTaskState.Prepared => WorldBossRaidPhase.Countdown,
            PeriodicTaskState.Started => WorldBossRaidPhase.Active,
            _ => WorldBossRaidPhase.Inactive,
        };

        if (boss is null || phase == WorldBossRaidPhase.Inactive)
        {
            return new WorldBossRaidStateUpdate(
                WorldBossRaidPhase.Inactive,
                boss?.BossMonsterNumber ?? 0,
                boss?.MapNumber ?? 0,
                boss?.PosX ?? 0,
                boss?.PosY ?? 0,
                0,
                0,
                0,
                0,
                0,
                0,
                boss is null ? string.Empty : this.GetBossName(state),
                []);
        }

        var now = DateTime.UtcNow;
        var remainingSeconds = (ushort)Math.Clamp((int)Math.Ceiling((state.NextRunUtc - now).TotalSeconds), 0, ushort.MaxValue);
        var bossName = this.GetBossName(state);
        var posX = boss.PosX;
        var posY = boss.PosY;
        uint currentHealth;
        uint maxHealth;
        if (state.BossMonster is { } monster && !monster.IsDisposed)
        {
            posX = monster.Position.X;
            posY = monster.Position.Y;
            currentHealth = (uint)Math.Max(0, monster.Health);
            maxHealth = (uint)Math.Max(1, Math.Round(monster.Attributes[Stats.MaximumHealth]));
        }
        else
        {
            var definition = state.Context.Configuration.Monsters.FirstOrDefault(m => m.Number == boss.BossMonsterNumber);
            maxHealth = GetExpectedMaximumHealth(boss, definition);
            currentHealth = maxHealth;
        }

        return new WorldBossRaidStateUpdate(
            phase,
            boss.BossMonsterNumber,
            boss.MapNumber,
            posX,
            posY,
            currentHealth,
            maxHealth,
            remainingSeconds,
            (ushort)Math.Min(ushort.MaxValue, state.DamageTracker.ParticipantCount),
            (ushort)Math.Min(ushort.MaxValue, state.DamageTracker.GetRank(player)),
            state.DamageTracker.GetDamage(player),
            bossName,
            state.DamageTracker.GetTopEntries(5, player));
    }

    private async ValueTask BroadcastStateAsync(WorldBossRaidGameServerState state)
    {
        await this.ForEachHumanPlayerAsync(state.Context, player => this.SendStateToPlayerAsync(state, player).AsTask()).ConfigureAwait(false);
    }

    private async ValueTask SendStateToPlayerAsync(WorldBossRaidGameServerState state, Player player)
    {
        var update = this.CreateStateUpdate(state, player);
        await player.InvokeViewPlugInAsync<IWorldBossRaidViewPlugIn>(plugIn => plugIn.UpdateRaidStateAsync(update)).ConfigureAwait(false);
    }

    private async ValueTask BroadcastCountdownMessageAsync(WorldBossRaidGameServerState state, WorldBossDefinition boss)
    {
        var bossName = this.GetBossName(state);
        var seconds = Math.Max(0, (int)Math.Ceiling((state.NextRunUtc - DateTime.UtcNow).TotalSeconds));
        await this.ForEachHumanPlayerAsync(state.Context, player =>
        {
            var mapName = GetMapName(state, player, boss);
            return player.ShowLocalizedGoldenMessageAsync(nameof(PlayerMessage.WorldBossRaidCountdownNotice), bossName, mapName, seconds).AsTask();
        }).ConfigureAwait(false);
    }

    private async ValueTask BroadcastStartMessageAsync(WorldBossRaidGameServerState state, WorldBossDefinition boss)
    {
        var bossName = this.GetBossName(state);
        await this.ForEachHumanPlayerAsync(state.Context, player =>
        {
            var mapName = GetMapName(state, player, boss);
            return player.ShowLocalizedGoldenMessageAsync(nameof(PlayerMessage.WorldBossRaidStartedNotice), bossName, mapName, boss.PosX, boss.PosY).AsTask();
        }).ConfigureAwait(false);
    }

    private async ValueTask BroadcastEndMessageAsync(WorldBossRaidGameServerState state, WorldBossRaidOutcome outcome, string bossName)
    {
        var killerName = state.KillerName;
        await this.ForEachHumanPlayerAsync(state.Context, player =>
        {
            if (outcome == WorldBossRaidOutcome.Defeated)
            {
                return player.ShowLocalizedGoldenMessageAsync(nameof(PlayerMessage.WorldBossRaidDefeatedNotice), bossName, string.IsNullOrWhiteSpace(killerName) ? "-" : killerName).AsTask();
            }

            return player.ShowLocalizedGoldenMessageAsync(nameof(PlayerMessage.WorldBossRaidEscapedNotice), bossName).AsTask();
        }).ConfigureAwait(false);
    }

    private async ValueTask RewardAndSendResultsAsync(
        WorldBossRaidGameServerState state,
        WorldBossDefinition boss,
        WorldBossRaidOutcome outcome,
        string bossName,
        ushort durationSeconds)
    {
        var configuration = this.Configuration;
        if (configuration is null)
        {
            return;
        }

        var players = await state.Context.GetPlayersAsync().ConfigureAwait(false);
        foreach (var player in players)
        {
            if (player.Account?.IsBot == true
                || player.SelectedCharacter is null
                || player.PlayerState.CurrentState.IsDisconnectedOrFinished())
            {
                continue;
            }

            var hasDamage = state.DamageTracker.GetDamage(player) > 0;
            var onBossMap = player.CurrentMap?.Definition.Number == boss.MapNumber
                            || player.SelectedCharacter.CurrentMap?.Number == boss.MapNumber;
            if (!hasDamage && !onBossMap)
            {
                continue;
            }

            var reward = default(WorldBossRaidReward);
            try
            {
                // This runs on the flow of the periodic task, so the changes have to be serialized
                // against the packet handlers and the progress saves of the player.
                await player.RunPersistenceExclusiveAsync(async () => reward = await this.GiveRewardAsync(state, boss, outcome, player, configuration).ConfigureAwait(false)).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                player.Logger.LogError(ex, "Failed to apply the world boss raid reward to player {Player}.", player.Name);
            }

            var result = new WorldBossRaidResultInfo(
                outcome,
                boss.MapNumber,
                durationSeconds,
                (ushort)Math.Min(ushort.MaxValue, state.DamageTracker.GetRank(player, includeBots: false)),
                state.DamageTracker.GetDamage(player),
                reward.Zen,
                reward.Experience,
                bossName,
                outcome == WorldBossRaidOutcome.Defeated ? state.KillerName : string.Empty,
                state.DamageTracker.GetTopEntries(5, player));
            await player.InvokeViewPlugInAsync<IWorldBossRaidViewPlugIn>(plugIn => plugIn.ShowRaidResultAsync(result)).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Gives the rewards to the player. The caller has to hold the persistence lock of the player.
    /// </summary>
    /// <returns>The reward which the player actually got.</returns>
    private async ValueTask<WorldBossRaidReward> GiveRewardAsync(
        WorldBossRaidGameServerState state,
        WorldBossDefinition boss,
        WorldBossRaidOutcome outcome,
        Player player,
        WorldBossRaidConfiguration configuration)
    {
        // The player may have left while we were waiting for the lock.
        if (player.SelectedCharacter is null || player.PlayerState.CurrentState.IsDisconnectedOrFinished())
        {
            return default;
        }

        var reward = state.DamageTracker.CalculateReward(player, configuration);

        // Only the zen which still fits into the inventory is given, and only that is reported.
        var freeMoney = Math.Max(0, player.GameContext.Configuration.MaximumInventoryMoney - player.Money);
        var zen = (int)Math.Min((uint)freeMoney, reward.Zen);
        reward = reward with { Zen = zen > 0 && player.TryAddMoney(zen) ? (uint)zen : 0 };

        if (reward.Experience > 0)
        {
            await player.AddExperienceAsync((int)Math.Min((uint)int.MaxValue, reward.Experience), state.BossMonster).ConfigureAwait(false);
        }

        if (reward.Zen > 0 || reward.Experience > 0)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.WorldBossRaidRewardMessage), reward.Zen, reward.Experience).ConfigureAwait(false);
        }

        if (outcome != WorldBossRaidOutcome.Defeated)
        {
            return reward;
        }

        var rank = state.DamageTracker.GetRank(player, includeBots: false);
        var missingDefinitions = 0;
        var characterClass = player.SelectedCharacter.CharacterClass;
        bool CanWear(WorldBossItemReward r)
        {
            var definition = player.GameContext.Configuration.Items.FirstOrDefault(i => i.Group == r.ItemGroup && i.Number == r.ItemNumber);
            if (definition is null)
            {
                missingDefinitions++;
                return false;
            }

            return characterClass is not null && definition.QualifiedCharacters.Contains(characterClass);
        }

        foreach (var itemReward in RollItemRewards(boss, rank, this.ItemRewardRoll, CanWear))
        {
            await GiveItemRewardAsync(player, itemReward).ConfigureAwait(false);
        }

        if (missingDefinitions > 0)
        {
            player.Logger.LogWarning("{Count} world boss item rewards skipped for player {Player}: no such item definitions.", missingDefinitions, player.Name);
        }

        return reward;
    }
}
