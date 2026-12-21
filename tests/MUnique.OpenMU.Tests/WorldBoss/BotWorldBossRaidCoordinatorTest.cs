// <copyright file="BotWorldBossRaidCoordinatorTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Runtime.CompilerServices;
using System.Threading;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Bots;
using MUnique.OpenMU.GameLogic.MiniGames;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.PlugIns;
using BasicGameMapDefinition = MUnique.OpenMU.Persistence.BasicModel.GameMapDefinition;
using BasicMonsterAttribute = MUnique.OpenMU.Persistence.BasicModel.MonsterAttribute;
using BasicMonsterDefinition = MUnique.OpenMU.Persistence.BasicModel.MonsterDefinition;

/// <summary>
/// Tests the bot selection and objective cleanup of <see cref="BotWorldBossRaidCoordinator"/>.
/// </summary>
[TestFixture]
public class BotWorldBossRaidCoordinatorTest
{
    /// <summary>
    /// The coordinator respects the maximum number of participating bots and filters bots which are
    /// below the minimum level, are inside a mini game or have an open personal store.
    /// </summary>
    [Test]
    public async ValueTask RespectsMaxBotsAndFiltersIneligibleBotsAsync()
    {
        var gameContext = GameContextTestHelper.CreateGameContext();
        var boss = CreateBoss(mapNumber: 0, minimumLevel: 50);
        var configuration = new WorldBossRaidConfiguration { MaxParticipatingBots = 2 };
        var tooLow = await CreateBotAsync(gameContext, "LowLevel", 10).ConfigureAwait(false);
        var inMiniGame = await CreateBotAsync(gameContext, "InMiniGame", 100).ConfigureAwait(false);
        inMiniGame.CurrentMiniGame = (MiniGameContext)RuntimeHelpers.GetUninitializedObject(typeof(MiniGameContext));
        var selling = await CreateBotAsync(gameContext, "Selling", 100).ConfigureAwait(false);
        selling.SelectedCharacter!.IsStoreOpened = true;
        var eligibleOne = await CreateBotAsync(gameContext, "EligibleOne", 100).ConfigureAwait(false);
        var eligibleTwo = await CreateBotAsync(gameContext, "EligibleTwo", 120).ConfigureAwait(false);
        var eligibleThree = await CreateBotAsync(gameContext, "EligibleThree", 140).ConfigureAwait(false);

        var bots = new[] { tooLow, inMiniGame, selling, eligibleOne, eligibleTwo, eligibleThree };
        var selected = BotWorldBossRaidCoordinator.SelectEligibleBots(bots, boss, configuration);

        Assert.That(selected.Count, Is.EqualTo(2));
        Assert.That(selected, Is.SubsetOf(new[] { eligibleOne, eligibleTwo, eligibleThree }));
        Assert.That(BotWorldBossRaidCoordinator.IsEligible(tooLow, boss, out var reason), Is.False);
        Assert.That(reason, Does.Contain("level"));
        Assert.That(BotWorldBossRaidCoordinator.IsEligible(inMiniGame, boss, out _), Is.False);
        Assert.That(BotWorldBossRaidCoordinator.IsEligible(selling, boss, out _), Is.False);
    }

    /// <summary>
    /// Bots are not selected for a boss map which is forbidden for bots.
    /// </summary>
    [Test]
    public async ValueTask RejectsBotsForForbiddenMapsAsync()
    {
        var gameContext = GameContextTestHelper.CreateGameContext(
            [new PlugInConfiguration { TypeId = typeof(BotFeaturePlugIn).GUID, IsActive = true }]);
        var map = gameContext.Configuration.Maps.First();
        var botFeaturePlugIn = gameContext.FeaturePlugIns.GetPlugIn<BotFeaturePlugIn>()!;
        botFeaturePlugIn.Configuration = new BotConfiguration
        {
            MapsForbiddenForBots = new List<GameMapDefinition> { map },
        };
        var bot = await CreateBotAsync(gameContext, "Bot", 100).ConfigureAwait(false);
        var boss = CreateBoss(mapNumber: (ushort)map.Number, minimumLevel: 1);

        var eligible = BotWorldBossRaidCoordinator.IsEligible(bot, boss, out var reason);

        Assert.That(eligible, Is.False);
        Assert.That(reason, Does.Contain("forbidden"));
    }

    /// <summary>
    /// A forbidden map reference which only exists in the bot configuration (not in the game
    /// configuration map list) is still matched by its map number and keeps bots away.
    /// </summary>
    [Test]
    public async ValueTask RejectsBotsForForbiddenMapReferenceMissingFromGameConfigurationAsync()
    {
        var gameContext = GameContextTestHelper.CreateGameContext(
            [new PlugInConfiguration { TypeId = typeof(BotFeaturePlugIn).GUID, IsActive = true }]);
        var botFeaturePlugIn = gameContext.FeaturePlugIns.GetPlugIn<BotFeaturePlugIn>()!;
        botFeaturePlugIn.Configuration = new BotConfiguration
        {
            MapsForbiddenForBots = new List<GameMapDefinition>
            {
                new BasicGameMapDefinition { Number = 42 },
            },
        };
        var bot = await CreateBotAsync(gameContext, "Bot", 100).ConfigureAwait(false);
        var boss = CreateBoss(mapNumber: 42, minimumLevel: 1);

        var eligible = BotWorldBossRaidCoordinator.IsEligible(bot, boss, out var reason);

        Assert.That(eligible, Is.False);
        Assert.That(reason, Does.Contain("forbidden"));
    }

    /// <summary>
    /// Assigning the objective stores an immutable record on each selected bot, and clearing the raid
    /// removes the objective again.
    /// </summary>
    [Test]
    public async ValueTask AssignsAndClearsObjectivesAsync()
    {
        var gameContext = GameContextTestHelper.CreateGameContext();
        var boss = CreateBoss(mapNumber: 0, minimumLevel: 1);
        var configuration = new WorldBossRaidConfiguration { MaxParticipatingBots = 5 };
        var bot = await CreateBotAsync(gameContext, "Bot", 100).ConfigureAwait(false);
        var expiresAt = DateTime.UtcNow.AddMinutes(5);

        var assigned = BotWorldBossRaidCoordinator.AssignRaidBots([bot], boss, configuration, expiresAt);

        Assert.That(assigned, Is.EquivalentTo(new[] { bot }));
        Assert.That(bot.WorldBossRaidObjective, Is.Not.Null);
        Assert.That(bot.WorldBossRaidObjective!.MapNumber, Is.EqualTo(boss.MapNumber));
        Assert.That(bot.WorldBossRaidObjective.BossMonsterNumber, Is.EqualTo(boss.BossMonsterNumber));
        Assert.That(bot.WorldBossRaidObjective.BossPosition, Is.EqualTo(new Point(boss.PosX, boss.PosY)));
        Assert.That(bot.WorldBossRaidObjective.ExpiresAtUtc, Is.EqualTo(expiresAt));

        BotWorldBossRaidCoordinator.ClearRaidBots([bot]);

        Assert.That(bot.WorldBossRaidObjective, Is.Null);
    }

    /// <summary>
    /// With a limit of zero no bot is assigned.
    /// </summary>
    [Test]
    public async ValueTask ZeroMaxBotsAssignsNobodyAsync()
    {
        var gameContext = GameContextTestHelper.CreateGameContext();
        var boss = CreateBoss(mapNumber: 0, minimumLevel: 1);
        var configuration = new WorldBossRaidConfiguration { MaxParticipatingBots = 0 };
        var bot = await CreateBotAsync(gameContext, "Bot", 100).ConfigureAwait(false);

        var assigned = BotWorldBossRaidCoordinator.AssignRaidBots([bot], boss, configuration, DateTime.UtcNow.AddMinutes(1));

        Assert.That(assigned, Is.Empty);
        Assert.That(bot.WorldBossRaidObjective, Is.Null);
    }

    /// <summary>
    /// The raid objective expires inclusively at its expiration timestamp, and eligibility checks reject
    /// missing arguments as well as bots on an active market shift.
    /// </summary>
    [Test]
    public async ValueTask ObjectiveExpirationAndMarketShiftEligibilityChecksWorkAsync()
    {
        var assignedAt = new DateTime(2026, 12, 21, 5, 0, 0, DateTimeKind.Utc);
        var expiresAt = assignedAt.AddMinutes(5);
        var objective = new BotWorldBossRaidObjective(0, 44, new Point(100, 110), "Red Dragon", assignedAt, expiresAt);

        Assert.That(objective.IsExpired(expiresAt.AddTicks(-1)), Is.False);
        Assert.That(objective.IsExpired(expiresAt), Is.True);
        Assert.That(objective.IsExpired(expiresAt.AddSeconds(1)), Is.True);

        var gameContext = GameContextTestHelper.CreateGameContext();
        var boss = CreateBoss(mapNumber: 0, minimumLevel: 1);
        var bot = await CreateBotAsync(gameContext, "MarketBot", 100).ConfigureAwait(false);
        bot.MarketShift = new BotMarketShift(
            gameContext.Configuration.Maps.First(),
            new Point(10, 10),
            "Bot Store",
            assignedAt,
            expiresAt);

        Assert.That(BotWorldBossRaidCoordinator.IsEligible(null, boss, out _), Is.False);
        Assert.That(BotWorldBossRaidCoordinator.IsEligible(bot, null, out _), Is.False);
        Assert.That(BotWorldBossRaidCoordinator.IsEligible(bot, boss, out var reason), Is.False);
        Assert.That(reason, Does.Contain("store"));
    }

    /// <summary>
    /// The bot navigator clears expired or unreachable raid objectives and warps eligible bots to the boss
    /// map before setting their hunting origin to the boss coordinates.
    /// </summary>
    [Test]
    public async ValueTask NavigatorHandlesObjectiveLifecycleAndWarpsToBossMapAsync()
    {
        var gameContext = GameContextTestHelper.CreateGameContext();
        ((GameContext)gameContext).StopPeriodicTasks();
        var raidMapDefinition = new BasicGameMapDefinition
        {
            Number = 7,
            IsActive = true,
            TerrainData = new byte[ushort.MaxValue + 3],
        };
        gameContext.Configuration.Maps.Add(raidMapDefinition);

        var bot = await CreateBotAsync(gameContext, "RaiderBot", 150).ConfigureAwait(false);
        await bot.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
        var startMap = bot.CurrentMap!;
        var navigator = new BotNavigator(bot);
        try
        {
            // No objective -> navigator does not consume the tick.
            Assert.That(await navigator.TryWorldBossRaidAsync(startMap, CancellationToken.None).ConfigureAwait(false), Is.False);

            // Expired objective -> cleared and does not consume the tick.
            var now = DateTime.UtcNow;
            bot.WorldBossRaidObjective = new BotWorldBossRaidObjective(7, 49, new Point(40, 50), "Hydra", now.AddMinutes(-10), now.AddSeconds(-1));
            Assert.That(await navigator.TryWorldBossRaidAsync(startMap, CancellationToken.None).ConfigureAwait(false), Is.False);
            Assert.That(bot.WorldBossRaidObjective, Is.Null);

            // Non-existent map -> cleared and does not consume the tick.
            bot.WorldBossRaidObjective = new BotWorldBossRaidObjective(999, 49, new Point(40, 50), "Hydra", now, now.AddMinutes(5));
            Assert.That(await navigator.TryWorldBossRaidAsync(startMap, CancellationToken.None).ConfigureAwait(false), Is.False);
            Assert.That(bot.WorldBossRaidObjective, Is.Null);

            // Active objective on map 7 but forbidden in the bot configuration -> objective is cleared without warping.
            var botFeaturePlugIn = gameContext.FeaturePlugIns.GetPlugIn<BotFeaturePlugIn>()!;
            botFeaturePlugIn.Configuration = new BotConfiguration
            {
                MapsForbiddenForBots = new List<GameMapDefinition> { raidMapDefinition },
            };
            bot.WorldBossRaidObjective = new BotWorldBossRaidObjective(7, 49, new Point(40, 50), "Hydra", now, now.AddMinutes(5));
            Assert.That(await navigator.TryWorldBossRaidAsync(startMap, CancellationToken.None).ConfigureAwait(false), Is.False);
            Assert.That(bot.WorldBossRaidObjective, Is.Null);
            Assert.That(bot.CurrentMap?.Definition.Number, Is.EqualTo(startMap.Definition.Number));
            botFeaturePlugIn.Configuration = new BotConfiguration();

            // Active objective on map 7 -> first tick warps the bot to map 7; second tick aligns HuntingOrigin with the boss position.
            var bossPoint = new Point(40, 50);
            bot.WorldBossRaidObjective = new BotWorldBossRaidObjective(7, 49, bossPoint, "Hydra", now, now.AddMinutes(5));
            Assert.That(await navigator.TryWorldBossRaidAsync(startMap, CancellationToken.None).ConfigureAwait(false), Is.True);
            Assert.That(bot.CurrentMap?.Definition.Number, Is.EqualTo(7));

            Assert.That(await navigator.TryWorldBossRaidAsync(bot.CurrentMap!, CancellationToken.None).ConfigureAwait(false), Is.True);
            Assert.That(bot.HuntingOrigin, Is.EqualTo(bossPoint));
        }
        finally
        {
            await navigator.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The offline combat handler ignores overwhelming monsters under <see cref="BotMuHelperSettings.OnlyHuntSafeMonsters"/>
    /// unless the monster matches the bot's active <see cref="BotWorldBossRaidObjective"/>.
    /// </summary>
    [Test]
    public async ValueTask CombatHandlerTargetsOverwhelmingBossOnlyWithMatchingRaidObjectiveAsync()
    {
        const ushort bossMonsterNumber = 4499;
        var gameContext = GameContextTestHelper.CreateGameContext();
        ((GameContext)gameContext).StopPeriodicTasks();
        var bot = await CreateBotAsync(gameContext, "CombatBot", 50).ConfigureAwait(false);
        await bot.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
        var map = bot.CurrentMap!;
        bot.Position = new Point(100, 100);
        bot.HuntingOrigin = new Point(100, 100);
        bot.Rotation = Direction.North;

        var bossDefinition = new BasicMonsterDefinition
        {
            Id = Guid.NewGuid(),
            Number = (short)bossMonsterNumber,
            ObjectKind = NpcObjectKind.Monster,
            IsActive = true,
        };
        bossDefinition.Attributes.Add(new BasicMonsterAttribute { AttributeDefinition = Stats.Level, Value = 400 });
        bossDefinition.Attributes.Add(new BasicMonsterAttribute { AttributeDefinition = Stats.MaximumHealth, Value = 500_000 });
        bossDefinition.Attributes.Add(new BasicMonsterAttribute { AttributeDefinition = Stats.MinimumPhysBaseDmg, Value = 20_000 });
        bossDefinition.Attributes.Add(new BasicMonsterAttribute { AttributeDefinition = Stats.MaximumPhysBaseDmg, Value = 25_000 });
        bossDefinition.Attributes.Add(new BasicMonsterAttribute { AttributeDefinition = Stats.DefenseBase, Value = 5_000 });
        bossDefinition.Attributes.Add(new BasicMonsterAttribute { AttributeDefinition = Stats.AttackRatePvm, Value = 10_000 });

        var bossSpawnArea = new MonsterSpawnArea
        {
            GameMap = map.Definition,
            MonsterDefinition = bossDefinition,
            SpawnTrigger = SpawnTrigger.OnceAtEventStart,
            Quantity = 1,
            X1 = 100,
            X2 = 100,
            Y1 = 103,
            Y2 = 103,
        };
        var bossMonster = new Monster(
            bossSpawnArea,
            bossDefinition,
            map,
            gameContext.DropGenerator,
            new BasicMonsterIntelligence(),
            gameContext.PlugInManager,
            gameContext.PathFinderPool);
        try
        {
            bossMonster.Initialize();
            await map.AddAsync(bossMonster).ConfigureAwait(false);
            bossMonster.OnSpawn();

            var settings = new BotMuHelperSettings();
            var combatHandler = new CombatHandler(bot, settings, new MovementHandler(bot, settings));

            // Without an objective (or with an objective for a different boss), the bot refuses the unsafe target.
            await combatHandler.PerformAttackAsync().ConfigureAwait(false);
            Assert.That(bot.Rotation, Is.EqualTo(Direction.North));

            bot.WorldBossRaidObjective = new BotWorldBossRaidObjective(0, bossMonsterNumber + 1, bossMonster.Position, "Other Boss", DateTime.UtcNow, DateTime.UtcNow.AddMinutes(5));
            await combatHandler.PerformAttackAsync().ConfigureAwait(false);
            Assert.That(bot.Rotation, Is.EqualTo(Direction.North));

            // With a matching world boss objective, the bot acquires the boss as target and turns to engage it.
            var expectedDirection = bot.GetDirectionTo(bossMonster);
            Assert.That(expectedDirection, Is.Not.EqualTo(Direction.North));
            bot.WorldBossRaidObjective = new BotWorldBossRaidObjective(0, bossMonsterNumber, bossMonster.Position, "Raid Boss", DateTime.UtcNow, DateTime.UtcNow.AddMinutes(5));
            await combatHandler.PerformAttackAsync().ConfigureAwait(false);
            Assert.That(bot.Rotation, Is.EqualTo(expectedDirection));
        }
        finally
        {
            await bossMonster.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// A bot at exactly the minimum level is eligible even when the boss map has no matching entry in the
    /// game configuration, as long as it is not listed as forbidden for bots.
    /// </summary>
    [Test]
    public async ValueTask BotAtMinimumLevelOnUnconfiguredBossMapIsEligibleAsync()
    {
        var gameContext = GameContextTestHelper.CreateGameContext(
            [new PlugInConfiguration { TypeId = typeof(BotFeaturePlugIn).GUID, IsActive = true }]);
        var bot = await CreateBotAsync(gameContext, "ExactLevelBot", 50).ConfigureAwait(false);
        var boss = CreateBoss(mapNumber: 123, minimumLevel: 50);

        var eligible = BotWorldBossRaidCoordinator.IsEligible(bot, boss, out var reason);
        var assigned = BotWorldBossRaidCoordinator.AssignRaidBots(gameContext, boss, new WorldBossRaidConfiguration { MaxParticipatingBots = 1 }, DateTime.UtcNow.AddMinutes(1));

        Assert.That(eligible, Is.True);
        Assert.That(reason, Is.Empty);
        Assert.That(assigned, Is.Empty);
    }

    private static WorldBossDefinition CreateBoss(ushort mapNumber, int minimumLevel)
    {
        return new WorldBossDefinition
        {
            BossMonsterNumber = 44,
            BossName = "Test Boss",
            MapNumber = mapNumber,
            PosX = 100,
            PosY = 110,
            HealthMultiplier = 5,
            MinimumLevel = minimumLevel,
        };
    }

    private static async ValueTask<BotPlayer> CreateBotAsync(IGameContext gameContext, string name, int level)
    {
        var template = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        var bot = new BotPlayer(gameContext) { Account = template.Account };
        await bot.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);
        await bot.PlayerState.TryAdvanceToAsync(PlayerState.Authenticated).ConfigureAwait(false);
        await bot.PlayerState.TryAdvanceToAsync(PlayerState.CharacterSelection).ConfigureAwait(false);
        await bot.SetSelectedCharacterAsync(template.SelectedCharacter!).ConfigureAwait(false);
        await bot.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
        bot.SelectedCharacter!.Name = name;
        bot.SelectedCharacter.Id = Guid.NewGuid();
        bot.Account!.IsBot = true;
        bot.Attributes![Stats.Level] = level;
        bot.IsAlive = true;
        return bot;
    }
}
