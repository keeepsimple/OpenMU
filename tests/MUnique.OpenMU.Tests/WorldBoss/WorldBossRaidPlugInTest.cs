// <copyright file="WorldBossRaidPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Collections;
using System.Reflection;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Bots;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;
using MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameLogic.Views.World;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.PlugIns;
using BasicGameMapDefinition = MUnique.OpenMU.Persistence.BasicModel.GameMapDefinition;
using BasicMonsterAttribute = MUnique.OpenMU.Persistence.BasicModel.MonsterAttribute;
using BasicMonsterDefinition = MUnique.OpenMU.Persistence.BasicModel.MonsterDefinition;

/// <summary>
/// Integration and unit tests for <see cref="WorldBossRaidPlugIn"/>, <see cref="WorldBossRaidConfiguration"/>
/// and <see cref="WorldBossRaidGameServerState"/>.
/// </summary>
[TestFixture]
public class WorldBossRaidPlugInTest
{
    /// <summary>
    /// Verifies that bosses are drawn by spawn weight (rare bosses less often), disabled bosses are never drawn,
    /// and equal weights keep the plain rotation.
    /// </summary>
    [Test]
    public void PickBossIndexUsesSpawnWeights()
    {
        var bosses = WorldBossRaidConfiguration.CreateDefault().Bosses; // weights 40, 25, 20, 10, 5
        var counts = new int[bosses.Count];
        for (var i = 0; i < 1000; i++)
        {
            counts[WorldBossRaidPlugIn.PickBossIndex(bosses, 0, i / 1000.0)]++;
        }

        Assert.That(counts, Is.EqualTo(new[] { 400, 250, 200, 100, 50 }));

        bosses[0].SpawnWeight = 0;
        Assert.That(WorldBossRaidPlugIn.PickBossIndex(bosses, 0, 0), Is.EqualTo(1));
        bosses[4].SpawnWeight = 0;
        Assert.That(WorldBossRaidPlugIn.PickBossIndex(bosses, 0, 0.999999), Is.EqualTo(3));

        foreach (var boss in bosses)
        {
            boss.SpawnWeight = 7;
        }

        Assert.That(WorldBossRaidPlugIn.PickBossIndex(bosses, 3, 0.99), Is.EqualTo(3));
        Assert.That(WorldBossRaidPlugIn.PickBossIndex(bosses, -1, 0), Is.EqualTo(4));
    }

    /// <summary>
    /// Verifies default configuration creation, duration aliasing and clamping of invalid numeric settings.
    /// </summary>
    [Test]
    public void ConfigurationClampsInvalidValuesAndCreatesExpectedDefaults()
    {
        var defaults = WorldBossRaidConfiguration.CreateDefault();

        Assert.That(defaults.Bosses.Count, Is.EqualTo(5));
        Assert.That(defaults.PreStartMessageDelay, Is.EqualTo(TimeSpan.FromSeconds(10)));
        Assert.That(defaults.RaidDuration, Is.EqualTo(TimeSpan.FromMinutes(5)));
        Assert.That(defaults.TaskDuration, Is.EqualTo(TimeSpan.FromMinutes(5)));
        Assert.That(defaults.Timetable.Count, Is.EqualTo(24));
        Assert.That(defaults.BroadcastRaidHudPackets, Is.True);

        defaults.RaidDuration = TimeSpan.FromMinutes(8);
        defaults.BroadcastIntervalSeconds = 0;
        defaults.MaxParticipatingBots = -4;

        Assert.That(defaults.TaskDuration, Is.EqualTo(TimeSpan.FromMinutes(8)));
        Assert.That(defaults.GetEffectiveBroadcastIntervalSeconds(), Is.EqualTo(1));
        Assert.That(defaults.GetEffectiveMaxParticipatingBots(), Is.Zero);
    }

    /// <summary>
    /// Verifies the full raid victory lifecycle: countdown preparation, scaled boss spawn, hit tracking
    /// (including player surrogates and bots), immediate completion on boss death, human-only rank rewards
    /// and HUD/result view notifications.
    /// </summary>
    [Test]
    public async ValueTask DefeatedBossLifecycleTracksDamageRewardsHumansAndSendsViewsAsync()
    {
        var (gameContext, plugIn) = CreateRaidContext();
        try
        {
            var map2 = new BasicGameMapDefinition
            {
                Number = 2,
                IsActive = true,
                TerrainData = new byte[ushort.MaxValue + 3],
            };
            gameContext.Configuration.Maps.Add(map2);
            AddBossMonsterDefinition(gameContext, monsterNumber: 44, baseMaxHealth: 1000);

            plugIn.Configuration = new WorldBossRaidConfiguration
            {
                PreStartMessageDelay = TimeSpan.FromSeconds(15),
                RaidDuration = TimeSpan.FromMinutes(5),
                BaseRewardZen = 1000,
                BaseRewardExperience = 400,
                TopRankBonusMultipliers = [2.0f, 1.5f],
                MaxParticipatingBots = 0,
                Timetable = [],
                Bosses =
                [
                    new WorldBossDefinition
                    {
                        BossMonsterNumber = 44,
                        BossName = "Red Dragon",
                        MapNumber = 0,
                        PosX = 135,
                        PosY = 125,
                        HealthMultiplier = 5.0f,
                        MinimumLevel = 1,
                    },
                ],
            };

            var hero = await CreateEnteredPlayerAsync(gameContext, "Hero", level: 10, isBot: false).ConfigureAwait(false);
            var secondHuman = await CreateEnteredPlayerAsync(gameContext, "Ally", level: 10, isBot: false).ConfigureAwait(false);
            var bystander = await CreateEnteredPlayerAsync(gameContext, "Bystander", level: 10, isBot: false).ConfigureAwait(false);
            var offMapPlayer = await CreateEnteredPlayerAsync(gameContext, "OffMap", level: 10, isBot: false, mapDefinition: map2).ConfigureAwait(false);
            var botFighter = await CreateEnteredPlayerAsync(gameContext, "BotAlpha", level: 10, isBot: true).ConfigureAwait(false);

            var heroStates = CaptureStates(hero);
            var heroResults = CaptureResults(hero);
            var secondResults = CaptureResults(secondHuman);
            var bystanderResults = CaptureResults(bystander);
            var offMapResults = CaptureResults(offMapPlayer);
            var botResults = CaptureResults(botFighter);

            // 1. Force start -> transitions to Prepared (Countdown phase).
            plugIn.ForceStart();
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);

            var state = plugIn.GetState(gameContext);
            Assert.That(state.State, Is.EqualTo(PeriodicTaskState.Prepared));
            Assert.That(heroStates.Last().Phase, Is.EqualTo(WorldBossRaidPhase.Countdown));
            Assert.That(heroStates.Last().MaxHealth, Is.EqualTo(5000u));
            Assert.That(heroStates.Last().CurrentHealth, Is.EqualTo(5000u));

            // 2. Countdown elapses -> spawns boss with 5x scaled health and broadcasts Active phase.
            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);

            Assert.That(state.State, Is.EqualTo(PeriodicTaskState.Started));
            Assert.That(state.BossMonster, Is.Not.Null);
            Assert.That(state.BossMonster!.Health, Is.EqualTo(5000));
            Assert.That(heroStates.Last().Phase, Is.EqualTo(WorldBossRaidPhase.Active));

            // 3. Record damage from a bot, a player surrogate (e.g. summon), a second human and the killing blow.
            var bossMonster = state.BossMonster;
            plugIn.AttackableGotHit(bossMonster, botFighter, new HitInfo(8000, 0, DamageAttributes.Undefined));
            plugIn.AttackableGotHit(bossMonster, secondHuman, new HitInfo(1000, 0, DamageAttributes.Undefined));

            var summon = new Mock<IAttacker>();
            summon.As<IPlayerSurrogate>().SetupGet(s => s.Owner).Returns(hero);
            plugIn.AttackableGotHit(bossMonster, summon.Object, new HitInfo(400, 100, DamageAttributes.Undefined));

            // Hits on unrelated monsters must be ignored.
            var otherMonster = CreateStandaloneMonster(gameContext, bossMonster.CurrentMap, monsterNumber: 44);
            try
            {
                plugIn.AttackableGotHit(otherMonster, bystander, new HitInfo(999, 0, DamageAttributes.Undefined));
                Assert.That(state.DamageTracker.GetDamage(bystander), Is.Zero);
            }
            finally
            {
                await otherMonster.DisposeAsync().ConfigureAwait(false);
            }

            // Hero deals the lethal hit (5000 damage), triggering bossMonster.Died -> BossDefeated = true.
            await bossMonster.ApplyDamageAsync(hero, 5000).ConfigureAwait(false);
            Assert.That(state.BossDefeated, Is.True);
            Assert.That(state.KillerName, Is.EqualTo("Hero"));

            // 4. Next periodic tick finishes immediately, hides HUD, rewards human players by human-only rank and sends results.
            // The rewards wait for a running operation (e.g. a save) of the player.
            // The second human has only space for a part of the zen, which is what it gets and sees.
            secondHuman.Money = gameContext.Configuration.MaximumInventoryMoney - 100;
            var operationEnd = new TaskCompletionSource();
            var runningOperation = hero.RunPersistenceExclusiveAsync(async () => await operationEnd.Task.ConfigureAwait(false)).AsTask();
            var finish = plugIn.ExecuteTaskAsync(gameContext).AsTask();
            await Task.Delay(100).ConfigureAwait(false);
            Assert.That(finish.IsCompleted, Is.False);
            Assert.That(hero.Money, Is.Zero);
            operationEnd.SetResult();
            await runningOperation.ConfigureAwait(false);
            await finish.ConfigureAwait(false);

            Assert.That(state.State, Is.EqualTo(PeriodicTaskState.NotStarted));
            Assert.That(state.BossMonster, Is.Null);
            Assert.That(heroStates.Last().Phase, Is.EqualTo(WorldBossRaidPhase.Inactive));

            Assert.That(hero.Money, Is.EqualTo(2000));
            Assert.That(hero.SelectedCharacter!.Experience, Is.EqualTo(800));
            Assert.That(secondHuman.Money, Is.EqualTo(gameContext.Configuration.MaximumInventoryMoney));
            Assert.That(secondHuman.SelectedCharacter!.Experience, Is.EqualTo(600));
            Assert.That(bystander.Money, Is.Zero);
            Assert.That(bystander.SelectedCharacter!.Experience, Is.Zero);
            Assert.That(botFighter.Money, Is.Zero);
            Assert.That(botFighter.SelectedCharacter!.Experience, Is.Zero);

            Assert.That(heroResults.Count, Is.EqualTo(1));
            var heroResult = heroResults.Single();
            Assert.That(heroResult.Outcome, Is.EqualTo(WorldBossRaidOutcome.Defeated));
            Assert.That(heroResult.KillerName, Is.EqualTo("Hero"));
            Assert.That(heroResult.OwnRank, Is.EqualTo(1));
            Assert.That(heroResult.OwnDamage, Is.EqualTo(5500u));
            Assert.That(heroResult.RewardZen, Is.EqualTo(2000u));
            Assert.That(heroResult.RewardExperience, Is.EqualTo(800u));
            Assert.That(heroResult.TopEntries.Select(e => e.Name), Is.EqualTo(new[] { "BotAlpha", "Hero", "Ally" }));
            Assert.That(heroResult.TopEntries[0].IsBot, Is.True);
            Assert.That(heroResult.TopEntries[1].IsSelf, Is.True);

            Assert.That(secondResults.Single().OwnRank, Is.EqualTo(2));
            Assert.That(secondResults.Single().RewardZen, Is.EqualTo(100u));
            Assert.That(bystanderResults.Single().OwnRank, Is.Zero);
            Assert.That(bystanderResults.Single().RewardZen, Is.Zero);
            Assert.That(offMapResults, Is.Empty);
            Assert.That(botResults, Is.Empty);
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Verifies that an unbeaten boss escapes when the raid duration elapses, its monster instance is disposed,
    /// and the next raid rotates to the next configured boss definition.
    /// </summary>
    [Test]
    public async ValueTask TimeoutMarksBossEscapedDisposesMonsterAndRotatesBossListAsync()
    {
        var (gameContext, plugIn) = CreateRaidContext();
        try
        {
            AddBossMonsterDefinition(gameContext, monsterNumber: 44, baseMaxHealth: 1000);
            AddBossMonsterDefinition(gameContext, monsterNumber: 49, baseMaxHealth: 2000);

            plugIn.Configuration = new WorldBossRaidConfiguration
            {
                PreStartMessageDelay = TimeSpan.Zero,
                RaidDuration = TimeSpan.FromMinutes(3),
                MaxParticipatingBots = 0,
                Timetable = [],
                Bosses =
                [
                    new WorldBossDefinition { BossMonsterNumber = 44, BossName = "Red Dragon", MapNumber = 0, PosX = 120, PosY = 120, HealthMultiplier = 2.0f },
                    new WorldBossDefinition { BossMonsterNumber = 49, BossName = "Hydra", MapNumber = 0, PosX = 130, PosY = 130, HealthMultiplier = 3.0f },
                ],
            };

            var player = await CreateEnteredPlayerAsync(gameContext, "Watcher", level: 50, isBot: false).ConfigureAwait(false);
            var results = CaptureResults(player);

            // First raid: Red Dragon -> Prepared -> Started -> Escaped on timeout.
            plugIn.ForceStart();
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            var state = plugIn.GetState(gameContext);
            Assert.That(state.CurrentBoss?.BossName, Is.EqualTo("Red Dragon"));

            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            var spawnedMonster = state.BossMonster!;
            Assert.That(spawnedMonster.IsAlive, Is.True);

            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);

            Assert.That(state.State, Is.EqualTo(PeriodicTaskState.NotStarted));
            Assert.That(spawnedMonster.IsDisposed, Is.True);
            Assert.That(results.Single().Outcome, Is.EqualTo(WorldBossRaidOutcome.Escaped));
            Assert.That(results.Single().KillerName, Is.Empty);

            // Second raid rotates to Hydra.
            state.LastRunUtc = DateTime.MinValue;
            plugIn.ForceStart();
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            Assert.That(state.CurrentBoss?.BossName, Is.EqualTo("Hydra"));
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Verifies that a missing boss map sets <see cref="WorldBossRaidGameServerState.SpawnFailed"/>
    /// and ends the raid cleanly without sending a misleading result window.
    /// </summary>
    [Test]
    public async ValueTask MissingBossMapFailsGracefullyWithoutSendingResultAsync()
    {
        var (gameContext, plugIn) = CreateRaidContext();
        try
        {
            AddBossMonsterDefinition(gameContext, monsterNumber: 44, baseMaxHealth: 1000);
            plugIn.Configuration = new WorldBossRaidConfiguration
            {
                PreStartMessageDelay = TimeSpan.Zero,
                RaidDuration = TimeSpan.FromMinutes(3),
                MaxParticipatingBots = 0,
                Timetable = [],
                Bosses =
                [
                    new WorldBossDefinition { BossMonsterNumber = 44, BossName = "Lost Boss", MapNumber = 55, PosX = 100, PosY = 100 },
                ],
            };

            var player = await CreateEnteredPlayerAsync(gameContext, "Observer", level: 20, isBot: false).ConfigureAwait(false);
            var states = CaptureStates(player);
            var results = CaptureResults(player);

            plugIn.ForceStart();
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            var state = plugIn.GetState(gameContext);
            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);

            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            Assert.That(state.SpawnFailed, Is.True);

            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            Assert.That(state.State, Is.EqualTo(PeriodicTaskState.NotStarted));
            Assert.That(states.Last().Phase, Is.EqualTo(WorldBossRaidPhase.Inactive));
            Assert.That(results, Is.Empty);
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Verifies that the raid assigns the objective to online eligible bots from the bot feature plugin
    /// when the boss spawns and clears it again when the raid finishes.
    /// </summary>
    [Test]
    public async ValueTask RaidAssignsEligibleBotOnStartAndClearsObjectiveOnFinishAsync()
    {
        var gameContext = (GameContext)GameContextTestHelper.CreateGameContext(
            [
                new PlugInConfiguration { TypeId = typeof(WorldBossRaidPlugIn).GUID, IsActive = true },
                new PlugInConfiguration { TypeId = typeof(BotFeaturePlugIn).GUID, IsActive = true },
            ],
            maximumLevel: 400);
        gameContext.StopPeriodicTasks();
        try
        {
            var plugIn = WorldBossRaidPlugIn.GetActivePlugIn(gameContext)!;
            AddBossMonsterDefinition(gameContext, monsterNumber: 44, baseMaxHealth: 1000);
            plugIn.Configuration = new WorldBossRaidConfiguration
            {
                PreStartMessageDelay = TimeSpan.Zero,
                RaidDuration = TimeSpan.FromMinutes(3),
                MaxParticipatingBots = 2,
                Timetable = [],
                Bosses =
                [
                    new WorldBossDefinition
                    {
                        BossMonsterNumber = 44,
                        BossName = "Red Dragon",
                        MapNumber = 0,
                        PosX = 120,
                        PosY = 120,
                        MinimumLevel = 10,
                        HealthMultiplier = 2.0f,
                    },
                ],
            };

            var bot = await CreateBotAsync(gameContext, "RaidBot", level: 100).ConfigureAwait(false);
            var getBotManager = typeof(BotFeaturePlugIn).GetMethod("GetBotManager", BindingFlags.Static | BindingFlags.NonPublic)!;
            var botManager = (BotManager)getBotManager.Invoke(null, [gameContext])!;
            var botsField = typeof(BotManager).GetField("_bots", BindingFlags.Instance | BindingFlags.NonPublic)!;
            ((IDictionary)botsField.GetValue(botManager)!).Add("raidbot", bot);

            plugIn.ForceStart();
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            var state = plugIn.GetState(gameContext);
            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);

            Assert.That(state.State, Is.EqualTo(PeriodicTaskState.Started));
            Assert.That(state.AssignedBotCount, Is.EqualTo(1));
            Assert.That(bot.WorldBossRaidObjective, Is.Not.Null);
            Assert.That(bot.WorldBossRaidObjective!.BossMonsterNumber, Is.EqualTo(44));
            Assert.That(bot.WorldBossRaidObjective.MapNumber, Is.Zero);

            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            Assert.That(state.State, Is.EqualTo(PeriodicTaskState.NotStarted));
            Assert.That(bot.WorldBossRaidObjective, Is.Null);
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Verifies that a missing monster definition sets <see cref="WorldBossRaidGameServerState.SpawnFailed"/>
    /// and ends the raid cleanly without sending a misleading result window.
    /// </summary>
    [Test]
    public async ValueTask MissingMonsterDefinitionFailsGracefullyWithoutSendingResultAsync()
    {
        var (gameContext, plugIn) = CreateRaidContext();
        try
        {
            plugIn.Configuration = new WorldBossRaidConfiguration
            {
                PreStartMessageDelay = TimeSpan.Zero,
                RaidDuration = TimeSpan.FromMinutes(3),
                MaxParticipatingBots = 0,
                Timetable = [],
                Bosses =
                [
                    new WorldBossDefinition { BossMonsterNumber = 9999, BossName = "Missing Boss", MapNumber = 0, PosX = 100, PosY = 100 },
                ],
            };

            var player = await CreateEnteredPlayerAsync(gameContext, "Observer", level: 20, isBot: false).ConfigureAwait(false);
            var states = CaptureStates(player);
            var results = CaptureResults(player);

            plugIn.ForceStart();
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            var state = plugIn.GetState(gameContext);
            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);

            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            Assert.That(state.SpawnFailed, Is.True);

            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            Assert.That(state.State, Is.EqualTo(PeriodicTaskState.NotStarted));
            Assert.That(states.Last().Phase, Is.EqualTo(WorldBossRaidPhase.Inactive));
            Assert.That(results, Is.Empty);
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Verifies that human players entering the raid map or logging into the world mid-raid receive the live
    /// HUD state update immediately, whereas bots and players entering unrelated maps do not.
    /// </summary>
    [Test]
    public async ValueTask MapEntrantsAndLateLoginsReceiveLiveStateWhileBotsDoNotAsync()
    {
        var (gameContext, plugIn) = CreateRaidContext();
        try
        {
            var otherMapDef = new BasicGameMapDefinition
            {
                Number = 3,
                IsActive = true,
                TerrainData = new byte[ushort.MaxValue + 3],
            };
            gameContext.Configuration.Maps.Add(otherMapDef);
            AddBossMonsterDefinition(gameContext, monsterNumber: 44, baseMaxHealth: 1000);

            plugIn.Configuration = new WorldBossRaidConfiguration
            {
                PreStartMessageDelay = TimeSpan.Zero,
                RaidDuration = TimeSpan.FromMinutes(5),
                MaxParticipatingBots = 0,
                Timetable = [],
                Bosses =
                [
                    new WorldBossDefinition { BossMonsterNumber = 44, BossName = "Red Dragon", MapNumber = 0, PosX = 110, PosY = 115, HealthMultiplier = 2.0f },
                ],
            };

            plugIn.ForceStart();
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            var state = plugIn.GetState(gameContext);
            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);

            var bossMap = (await gameContext.GetMapAsync(0).ConfigureAwait(false))!;
            var otherMap = (await gameContext.GetMapAsync(3).ConfigureAwait(false))!;

            var lateHuman = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
            lateHuman.Account!.IsBot = false;
            var lateHumanStates = CaptureStates(lateHuman);

            var bot = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
            bot.Account!.IsBot = true;
            var botStates = CaptureStates(bot);

            // Entering another map does not send the boss map nudge, entering the boss map does.
            await plugIn.ObjectAddedToMapAsync(otherMap, lateHuman).ConfigureAwait(false);
            Assert.That(lateHumanStates, Is.Empty);

            await plugIn.ObjectAddedToMapAsync(bossMap, lateHuman).ConfigureAwait(false);
            Assert.That(lateHumanStates.Count, Is.EqualTo(1));
            Assert.That(lateHumanStates[0].Phase, Is.EqualTo(WorldBossRaidPhase.Active));

            // CharacterSelection -> EnteredWorld sends the raid state, unrelated transitions and bots do not.
            await plugIn.PlayerStateChangedAsync(lateHuman, PlayerState.EnteredWorld, PlayerState.ChangingMap).ConfigureAwait(false);
            Assert.That(lateHumanStates.Count, Is.EqualTo(1));

            await plugIn.PlayerStateChangedAsync(lateHuman, PlayerState.CharacterSelection, PlayerState.EnteredWorld).ConfigureAwait(false);
            Assert.That(lateHumanStates.Count, Is.EqualTo(2));

            await plugIn.ObjectAddedToMapAsync(bossMap, bot).ConfigureAwait(false);
            await plugIn.PlayerStateChangedAsync(bot, PlayerState.CharacterSelection, PlayerState.EnteredWorld).ConfigureAwait(false);
            Assert.That(botStates, Is.Empty);
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Verifies that standard golden system notices for countdown, start and victory as well as the blue
    /// reward message are still sent when the custom HUD packets are disabled.
    /// </summary>
    [Test]
    public async ValueTask StandardLocalizedMessagesAreSentWhenHudPacketsAreDisabledAsync()
    {
        var (gameContext, plugIn) = CreateRaidContext();
        try
        {
            AddBossMonsterDefinition(gameContext, monsterNumber: 44, baseMaxHealth: 1000);
            plugIn.Configuration = new WorldBossRaidConfiguration
            {
                PreStartMessageDelay = TimeSpan.FromSeconds(10),
                RaidDuration = TimeSpan.FromMinutes(5),
                BroadcastRaidHudPackets = false,
                BaseRewardZen = 100,
                BaseRewardExperience = 200,
                MaxParticipatingBots = 0,
                Timetable = [],
                Bosses =
                [
                    new WorldBossDefinition { BossMonsterNumber = 44, BossName = "Red Dragon", MapNumber = 0, PosX = 135, PosY = 125, HealthMultiplier = 5.0f },
                ],
            };
            var player = await CreateEnteredPlayerAsync(gameContext, "Hero", level: 10, isBot: false).ConfigureAwait(false);
            var messages = new List<(string Text, MessageType Type)>();
            var messageView = Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!);
            messageView.Setup(v => v.ShowMessageAsync(It.IsAny<string>(), It.IsAny<MessageType>()))
                .Callback((string text, MessageType type) => messages.Add((text, type)))
                .Returns(ValueTask.CompletedTask);

            plugIn.ForceStart();
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            Assert.That(messages.Any(m => m.Type == MessageType.GoldenCenter && m.Text.Contains("Red Dragon")), Is.True);

            var state = plugIn.GetState(gameContext);
            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            Assert.That(messages.Any(m => m.Type == MessageType.GoldenCenter && m.Text.Contains("has appeared")), Is.True);

            await state.BossMonster!.ApplyDamageAsync(player, 5000).ConfigureAwait(false);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);

            Assert.That(messages.Any(m => m.Type == MessageType.GoldenCenter && m.Text.Contains("was defeated")), Is.True);
            Assert.That(messages.Any(m => m.Type == MessageType.BlueNormal && m.Text.Contains("World Boss Raid reward")), Is.True);
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Verifies that damage callbacks ignore hits on non-monster targets, attackers without an owning
    /// player and hits which occur after the raid has finished.
    /// </summary>
    [Test]
    public async ValueTask AttackableGotHitIgnoresNonMonsterTargetsNonPlayerAttackersAndFinishedRaidsAsync()
    {
        var (gameContext, plugIn) = CreateRaidContext();
        try
        {
            AddBossMonsterDefinition(gameContext, monsterNumber: 44, baseMaxHealth: 1000);
            plugIn.Configuration = new WorldBossRaidConfiguration
            {
                PreStartMessageDelay = TimeSpan.Zero,
                RaidDuration = TimeSpan.FromMinutes(3),
                MaxParticipatingBots = 0,
                Timetable = [],
                Bosses =
                [
                    new WorldBossDefinition { BossMonsterNumber = 44, BossName = "Red Dragon", MapNumber = 0, PosX = 120, PosY = 120, HealthMultiplier = 2.0f },
                ],
            };
            var player = await CreateEnteredPlayerAsync(gameContext, "Hero", level: 10, isBot: false).ConfigureAwait(false);

            plugIn.ForceStart();
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            var state = plugIn.GetState(gameContext);
            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            var bossMonster = state.BossMonster!;

            var nonPlayerAttacker = new Mock<IAttacker>().Object;
            plugIn.AttackableGotHit(bossMonster, nonPlayerAttacker, new HitInfo(500, 0, DamageAttributes.Undefined));

            var nonMonsterTarget = new Mock<IAttackable>().Object;
            plugIn.AttackableGotHit(nonMonsterTarget, player, new HitInfo(500, 0, DamageAttributes.Undefined));

            Assert.That(state.DamageTracker.ParticipantCount, Is.Zero);
            Assert.That(state.DamageTracker.GetDamage(player), Is.Zero);

            // Finish the raid, then a late hit from the old monster reference must be ignored as well.
            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            Assert.That(state.State, Is.EqualTo(PeriodicTaskState.NotStarted));

            plugIn.AttackableGotHit(bossMonster, player, new HitInfo(500, 0, DamageAttributes.Undefined));
            Assert.That(state.DamageTracker.ParticipantCount, Is.Zero);
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    internal static (GameContext GameContext, WorldBossRaidPlugIn PlugIn) CreateRaidContext()
    {
        var gameContext = (GameContext)GameContextTestHelper.CreateGameContext(
            [new PlugInConfiguration { TypeId = typeof(WorldBossRaidPlugIn).GUID, IsActive = true }],
            maximumLevel: 400);
        gameContext.StopPeriodicTasks();
        var plugIn = WorldBossRaidPlugIn.GetActivePlugIn(gameContext)!;
        return (gameContext, plugIn);
    }

    internal static void AddBossMonsterDefinition(IGameContext gameContext, short monsterNumber, float baseMaxHealth)
    {
        var definition = new BasicMonsterDefinition
        {
            Id = Guid.NewGuid(),
            Number = monsterNumber,
            ObjectKind = NpcObjectKind.Monster,
            IsActive = true,
        };
        definition.Attributes.Add(new BasicMonsterAttribute { AttributeDefinition = Stats.Level, Value = 80 });
        definition.Attributes.Add(new BasicMonsterAttribute { AttributeDefinition = Stats.MaximumHealth, Value = baseMaxHealth });
        gameContext.Configuration.Monsters.Add(definition);
    }

    private static Monster CreateStandaloneMonster(IGameContext gameContext, GameMap map, short monsterNumber)
    {
        var definition = gameContext.Configuration.Monsters.First(m => m.Number == monsterNumber);
        var area = new MonsterSpawnArea
        {
            GameMap = map.Definition,
            MonsterDefinition = definition,
            SpawnTrigger = SpawnTrigger.OnceAtEventStart,
            Quantity = 1,
            X1 = 50,
            X2 = 50,
            Y1 = 50,
            Y2 = 50,
        };
        var monster = new Monster(
            area,
            definition,
            map,
            gameContext.DropGenerator,
            new BasicMonsterIntelligence(),
            gameContext.PlugInManager,
            gameContext.PathFinderPool);
        monster.Initialize();
        return monster;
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

    internal static async ValueTask<Player> CreateEnteredPlayerAsync(
        GameContext gameContext,
        string name,
        int level,
        bool isBot,
        GameMapDefinition? mapDefinition = null)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        player.SelectedCharacter!.Id = Guid.NewGuid();
        player.SelectedCharacter.Name = name;
        if (mapDefinition is not null)
        {
            player.SelectedCharacter.CurrentMap = mapDefinition;
            player.SetCurrentMapSilently(await gameContext.GetMapAsync((ushort)mapDefinition.Number).ConfigureAwait(false));
        }

        player.Account!.IsBot = isBot;
        await player.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
        player.Attributes![Stats.Level] = level;
        await gameContext.AddPlayerAsync(player).ConfigureAwait(false);
        return player;
    }

    private static List<WorldBossRaidStateUpdate> CaptureStates(Player player)
    {
        var captured = new List<WorldBossRaidStateUpdate>();
        var mock = Mock.Get(player.ViewPlugIns.GetPlugIn<IWorldBossRaidViewPlugIn>()!);
        mock.Setup(v => v.UpdateRaidStateAsync(It.IsAny<WorldBossRaidStateUpdate>()))
            .Callback((WorldBossRaidStateUpdate update) => captured.Add(update))
            .Returns(ValueTask.CompletedTask);
        return captured;
    }

    private static List<WorldBossRaidResultInfo> CaptureResults(Player player)
    {
        var captured = new List<WorldBossRaidResultInfo>();
        var mock = Mock.Get(player.ViewPlugIns.GetPlugIn<IWorldBossRaidViewPlugIn>()!);
        mock.Setup(v => v.ShowRaidResultAsync(It.IsAny<WorldBossRaidResultInfo>()))
            .Callback((WorldBossRaidResultInfo info) => captured.Add(info))
            .Returns(ValueTask.CompletedTask);
        return captured;
    }
}
