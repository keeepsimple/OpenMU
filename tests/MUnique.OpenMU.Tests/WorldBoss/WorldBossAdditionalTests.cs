// <copyright file="WorldBossAdditionalTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Bots;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;
using MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;
using MUnique.OpenMU.GameLogic.Properties;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameLogic.Views.World;
using MUnique.OpenMU.GameServer.RemoteView.World;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.PlugIns;
using BasicAttributeRequirement = MUnique.OpenMU.Persistence.BasicModel.AttributeRequirement;
using BasicGameMapDefinition = MUnique.OpenMU.Persistence.BasicModel.GameMapDefinition;
using BasicMonsterAttribute = MUnique.OpenMU.Persistence.BasicModel.MonsterAttribute;
using BasicMonsterDefinition = MUnique.OpenMU.Persistence.BasicModel.MonsterDefinition;

/// <summary>
/// Additional boundary and edge case tests for the world boss raid feature.
/// </summary>
[TestFixture]
public class WorldBossAdditionalTests
{
    /// <summary>
    /// Verifies that valid configuration values are preserved, default boss definitions are consistent
    /// and the default reward settings are sensible.
    /// </summary>
    [Test]
    public void ConfigurationPreservesValidValuesAndDefaultBossesAreConsistent()
    {
        var configuration = WorldBossRaidConfiguration.CreateDefault();
        configuration.BroadcastIntervalSeconds = 7;
        configuration.MaxParticipatingBots = 3;

        Assert.That(configuration.GetEffectiveBroadcastIntervalSeconds(), Is.EqualTo(7));
        Assert.That(configuration.GetEffectiveMaxParticipatingBots(), Is.EqualTo(3));
        Assert.That(configuration.TopRankBonusMultipliers, Is.EqualTo(new[] { 2.0f, 1.5f, 1.25f }));
        Assert.That(configuration.BaseRewardZen, Is.GreaterThan(0u));
        Assert.That(configuration.BaseRewardExperience, Is.GreaterThan(0u));
        Assert.That(configuration.Bosses.Select(boss => boss.BossMonsterNumber), Is.Unique);
        Assert.That(configuration.Bosses.Select(boss => boss.BossName), Is.Unique);
        Assert.That(configuration.Bosses.All(boss => !string.IsNullOrWhiteSpace(boss.BossName)), Is.True);
        Assert.That(configuration.Bosses.All(boss => boss.HealthMultiplier > 0.0f), Is.True);
        Assert.That(configuration.Bosses.All(boss => boss.MinimumLevel >= 0), Is.True);
    }

    /// <summary>
    /// Verifies that resetting the raid state clears all per-run fields but keeps the configured boss
    /// rotation index and reports the current boss as its description.
    /// </summary>
    [Test]
    public async ValueTask StateResetClearsPerRunFieldsAndKeepsBossInfoAsync()
    {
        var gameContext = (GameContext)GameContextTestHelper.CreateGameContext();
        gameContext.StopPeriodicTasks();
        try
        {
            var state = new WorldBossRaidGameServerState(gameContext)
            {
                CurrentBoss = new WorldBossDefinition { BossName = "Selupan", BossMonsterNumber = 459 },
                NextBossIndex = 3,
                StartedAtUtc = DateTime.UtcNow,
                KillerName = "Hero",
                BossDefeated = true,
                SpawnFailed = true,
                NextBroadcastUtc = DateTime.UtcNow.AddSeconds(5),
                AssignedBotCount = 4,
            };
            state.DamageTracker.AddDamage(Guid.NewGuid(), "Hero", false, 100);

            Assert.That(state.Description, Is.EqualTo("Selupan"));

            state.ResetForNewRaid();

            Assert.That(state.BossMonster, Is.Null);
            Assert.That(state.BossMap, Is.Null);
            Assert.That(state.BossDiedHandler, Is.Null);
            Assert.That(state.DamageTracker.ParticipantCount, Is.Zero);
            Assert.That(state.StartedAtUtc, Is.EqualTo(DateTime.MinValue));
            Assert.That(state.KillerName, Is.Empty);
            Assert.That(state.BossDefeated, Is.False);
            Assert.That(state.SpawnFailed, Is.False);
            Assert.That(state.NextBroadcastUtc, Is.EqualTo(DateTime.MinValue));
            Assert.That(state.AssignedBotCount, Is.Zero);
            Assert.That(state.NextBossIndex, Is.EqualTo(3));
            Assert.That(state.CurrentBoss?.BossName, Is.EqualTo("Selupan"));
            Assert.That(state.Description, Is.EqualTo("Selupan"));
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Verifies that null inputs, unknown participants, zero damage and default leaderboard counts
    /// are handled gracefully by the damage tracker and reward computation.
    /// </summary>
    [Test]
    public void DamageTrackerHandlesUnknownParticipantsAndNullInputsSafely()
    {
        var configuration = new WorldBossRaidConfiguration
        {
            BaseRewardZen = 1000,
            BaseRewardExperience = 500,
        };
        var tracker = new WorldBossRaidDamageTracker();
        tracker.AddDamage((Player)null!, 500);
        tracker.AddDamage(Guid.NewGuid(), "ZeroHit", false, 0);

        for (var i = 0; i < 6; i++)
        {
            tracker.AddDamage(Guid.NewGuid(), $"Player{i}", false, (uint)(100 + i));
        }

        Assert.That(tracker.ParticipantCount, Is.EqualTo(6));
        Assert.That(tracker.GetTopEntries(), Has.Count.EqualTo(5));
        Assert.That(tracker.GetDamage((Player)null!), Is.Zero);
        Assert.That(tracker.GetDamage(Guid.NewGuid()), Is.Zero);
        Assert.That(tracker.GetRank((Player)null!), Is.Zero);
        Assert.That(tracker.GetRank(Guid.NewGuid()), Is.Zero);
        Assert.That(tracker.GetHumanOnlyRank(null!), Is.Zero);
        Assert.That(tracker.CalculateReward((Player)null!, configuration), Is.EqualTo(default(WorldBossRaidReward)));
        Assert.That(tracker.CalculateReward(Guid.NewGuid(), configuration), Is.EqualTo(default(WorldBossRaidReward)));
        Assert.That(tracker.CalculateReward(Guid.NewGuid(), null!), Is.EqualTo(default(WorldBossRaidReward)));
        Assert.That(WorldBossRaidDamageTracker.ComputeReward(1, 1000, 500, null), Is.EqualTo(new WorldBossRaidReward(1000, 500)));
        Assert.That(WorldBossRaidDamageTracker.ComputeReward(2, 1000, 500, []), Is.EqualTo(new WorldBossRaidReward(1000, 500)));
    }

    /// <summary>
    /// Verifies that the state packet supports empty leaderboards, empty names and truncated multi-byte
    /// UTF-8 boss names without producing invalid UTF-8.
    /// </summary>
    [Test]
    public async ValueTask RaidStatePacketHandlesEmptyLeaderboardAndMultiByteBossNamesAsync()
    {
        var (player, output) = CastleSiegeRemoteViewTestHelper.CreatePlayer();
        var view = new WorldBossRaidViewPlugIn(player);
        var state = new WorldBossRaidStateUpdate(
            WorldBossRaidPhase.Inactive,
            BossMonsterNumber: 0,
            MapNumber: 0,
            PosX: 0,
            PosY: 0,
            CurrentHealth: 0,
            MaxHealth: 0,
            RemainingSeconds: 0,
            ParticipantCount: 0,
            OwnRank: 0,
            OwnDamage: 0,
            BossName: "RồngĐỏ",
            TopEntries: []);

        await view.UpdateRaidStateAsync(state).ConfigureAwait(false);

        var bytes = output.ToArray().AsMemory();
        var expectedLength = WorldBossRaidState.GetRequiredSize(0);
        Assert.That(bytes.Length, Is.EqualTo(expectedLength));
        var packet = (WorldBossRaidState)bytes;
        Assert.That(packet.Phase, Is.Zero);
        Assert.That(packet.TopCount, Is.Zero);
        Assert.That(packet.BossName, Is.EqualTo("RồngĐỏ"));

        output.SetLength(0);
        await view.UpdateRaidStateAsync(state with { BossName = "Rồng Đỏ Huyền Thoại Cực Mạnh" }).ConfigureAwait(false);
        var truncated = (WorldBossRaidState)output.ToArray().AsMemory();
        Assert.That(Encoding.UTF8.GetByteCount(truncated.BossName), Is.LessThanOrEqualTo(24));
        Assert.That("Rồng Đỏ Huyền Thoại Cực Mạnh", Does.StartWith(truncated.BossName));
        Assert.That(truncated.BossName, Does.Not.Contain("\uFFFD"));
    }

    /// <summary>
    /// Verifies that the result packet supports the escaped outcome, empty leaderboards, null names and
    /// clamps more than five leaderboard entries to the protocol limit.
    /// </summary>
    [Test]
    public async ValueTask RaidResultPacketHandlesEscapedOutcomeAndClampsEntriesAsync()
    {
        var (player, output) = CastleSiegeRemoteViewTestHelper.CreatePlayer();
        var view = new WorldBossRaidViewPlugIn(player);
        var manyEntries = Enumerable.Range(0, 6)
            .Select(i => new MUnique.OpenMU.GameLogic.Views.World.WorldBossRaidLeaderboardEntry($"Player{i}", (uint)(100 - i), IsBot: i % 2 == 0, IsSelf: i == 1))
            .ToArray();
        var result = new WorldBossRaidResultInfo(
            WorldBossRaidOutcome.Escaped,
            MapNumber: 57,
            DurationSeconds: 300,
            OwnRank: 0,
            OwnDamage: 0,
            RewardZen: 0,
            RewardExperience: 0,
            BossName: null!,
            KillerName: null!,
            TopEntries: manyEntries);

        await view.ShowRaidResultAsync(result).ConfigureAwait(false);

        var bytes = output.ToArray().AsMemory();
        var expectedLength = WorldBossRaidResult.GetRequiredSize(5);
        Assert.That(bytes.Length, Is.EqualTo(expectedLength));
        var packet = (WorldBossRaidResult)bytes;
        Assert.That(packet.Outcome, Is.EqualTo((byte)WorldBossRaidOutcome.Escaped));
        Assert.That(packet.MapNumber, Is.EqualTo(57));
        Assert.That(packet.DurationSeconds, Is.EqualTo(300));
        Assert.That(packet.BossName, Is.Empty);
        Assert.That(packet.KillerName, Is.Empty);
        Assert.That(packet.TopCount, Is.EqualTo(5));
        Assert.That(packet[4].Name, Is.EqualTo("Player4"));

        var emptyLength = WorldBossRaidResult.GetRequiredSize(0);
        output.SetLength(0);
        await view.ShowRaidResultAsync(result with { TopEntries = [] }).ConfigureAwait(false);
        Assert.That(output.Length, Is.EqualTo(emptyLength));
    }

    /// <summary>
    /// Verifies that the bot coordinator tolerates null and empty bot collections.
    /// </summary>
    [Test]
    public void BotCoordinatorHandlesNullAndEmptyCollections()
    {
        var boss = new WorldBossDefinition
        {
            BossMonsterNumber = 44,
            BossName = "Red Dragon",
            MapNumber = 0,
            MinimumLevel = 1,
        };
        var configuration = new WorldBossRaidConfiguration { MaxParticipatingBots = 5 };

        Assert.That(BotWorldBossRaidCoordinator.SelectEligibleBots(null!, boss, configuration), Is.Empty);
        Assert.That(BotWorldBossRaidCoordinator.SelectEligibleBots([], boss, configuration), Is.Empty);
        Assert.That(
            BotWorldBossRaidCoordinator.AssignRaidBots([], boss, configuration, DateTime.UtcNow.AddMinutes(1)),
            Is.Empty);
        Assert.DoesNotThrow(() => BotWorldBossRaidCoordinator.ClearRaidBots((IEnumerable<BotPlayer>?)null));
    }

    /// <summary>
    /// Verifies that concurrent damage updates across multiple threads and simultaneous leaderboard reads
    /// preserve exact hit totals and human-only reward ranks without race conditions.
    /// </summary>
    [Test]
    public async ValueTask ConcurrentDamageUpdatesAndReadsStayConsistentAsync()
    {
        var tracker = new WorldBossRaidDamageTracker();
        var humanOne = Guid.NewGuid();
        var humanTwo = Guid.NewGuid();
        var botOne = Guid.NewGuid();
        const int workersPerParticipant = 4;
        const int hitsPerWorker = 200;

        var tasks = new List<Task>();
        for (var worker = 0; worker < workersPerParticipant; worker++)
        {
            tasks.Add(Task.Run(() =>
            {
                for (var i = 0; i < hitsPerWorker; i++)
                {
                    tracker.AddDamage(botOne, "BotTitan", true, 50);
                    tracker.AddDamage(humanOne, "AlphaHero", false, 20);
                    tracker.AddDamage(humanTwo, "BetaHero", false, 10);
                    _ = tracker.GetTopEntries(5);
                    _ = tracker.ParticipantCount;
                }
            }));
        }

        await Task.WhenAll(tasks).ConfigureAwait(false);

        const uint expectedBotDamage = workersPerParticipant * hitsPerWorker * 50u;
        const uint expectedHumanOneDamage = workersPerParticipant * hitsPerWorker * 20u;
        const uint expectedHumanTwoDamage = workersPerParticipant * hitsPerWorker * 10u;

        Assert.That(tracker.ParticipantCount, Is.EqualTo(3));
        Assert.That(tracker.GetDamage(botOne), Is.EqualTo(expectedBotDamage));
        Assert.That(tracker.GetDamage(humanOne), Is.EqualTo(expectedHumanOneDamage));
        Assert.That(tracker.GetDamage(humanTwo), Is.EqualTo(expectedHumanTwoDamage));
        Assert.That(tracker.GetRank(humanOne, includeBots: true), Is.EqualTo(2));
        Assert.That(tracker.GetRank(humanOne, includeBots: false), Is.EqualTo(1));
        Assert.That(tracker.GetRank(humanTwo, includeBots: false), Is.EqualTo(2));
    }

    /// <summary>
    /// Verifies that an empty boss rotation list ends the forced run cleanly without throwing or sending
    /// results, and that out-of-range or negative rotation indices wrap safely modulo the boss count.
    /// </summary>
    [Test]
    public async ValueTask EmptyBossListAndWrappedBossIndexAreHandledGracefullyAsync()
    {
        var (gameContext, plugIn) = CreateRaidContext();
        try
        {
            AddBossMonsterDefinition(gameContext, monsterNumber: 44, baseMaxHealth: 1000, designation: "Red Dragon");
            AddBossMonsterDefinition(gameContext, monsterNumber: 49, baseMaxHealth: 1200, designation: "Hydra");
            plugIn.Configuration = new WorldBossRaidConfiguration
            {
                PreStartMessageDelay = TimeSpan.Zero,
                RaidDuration = TimeSpan.FromMinutes(2),
                MaxParticipatingBots = 0,
                Timetable = [],
                Bosses = [],
            };

            var player = await CreateEnteredPlayerAsync(gameContext, "Observer", level: 20).ConfigureAwait(false);
            var results = new List<WorldBossRaidResultInfo>();
            Mock.Get(player.ViewPlugIns.GetPlugIn<IWorldBossRaidViewPlugIn>()!)
                .Setup(v => v.ShowRaidResultAsync(It.IsAny<WorldBossRaidResultInfo>()))
                .Callback((WorldBossRaidResultInfo info) => results.Add(info))
                .Returns(ValueTask.CompletedTask);

            plugIn.ForceStart();
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            var state = plugIn.GetState(gameContext);
            Assert.That(state.CurrentBoss, Is.Null);

            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            Assert.That(state.SpawnFailed, Is.True);

            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            Assert.That(state.State, Is.EqualTo(PeriodicTaskState.NotStarted));
            Assert.That(results, Is.Empty);

            // Shrink/update boss list with an out-of-range index and a negative index.
            plugIn.Configuration.Bosses =
            [
                new WorldBossDefinition { BossMonsterNumber = 44, BossName = "Red Dragon", MapNumber = 0, PosX = 100, PosY = 100 },
                new WorldBossDefinition { BossMonsterNumber = 49, BossName = "Hydra", MapNumber = 0, PosX = 110, PosY = 110 },
            ];

            state.LastRunUtc = DateTime.MinValue;
            state.NextBossIndex = 5;
            plugIn.ForceStart();
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            Assert.That(state.CurrentBoss?.BossName, Is.EqualTo("Hydra"));
            Assert.That(state.NextBossIndex, Is.Zero);

            // Reset back to idle and test negative NextBossIndex wrapping to the last boss.
            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);

            state.LastRunUtc = DateTime.MinValue;
            state.NextBossIndex = -1;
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
    /// Verifies that a blank boss name falls back to the monster definition's designation, a non-positive
    /// health multiplier falls back to 1x, a safezone spawn coordinate relocates to a walkable non-safezone
    /// tile, and an escaped boss broadcasts the localized escaped golden notice.
    /// </summary>
    [Test]
    public async ValueTask BlankBossNameNonPositiveMultiplierAndSafezoneSpawnFallbackWorkAsync()
    {
        var (gameContext, plugIn) = CreateRaidContext();
        try
        {
            AddBossMonsterDefinition(gameContext, monsterNumber: 44, baseMaxHealth: 1500, designation: "Golden Dragon");
            var map = (await gameContext.GetMapAsync(0).ConfigureAwait(false))!;
            map.Terrain.ApplyTerrainAttribute(10, 10, TerrainAttributeType.Safezone, true);

            plugIn.Configuration = new WorldBossRaidConfiguration
            {
                PreStartMessageDelay = TimeSpan.FromSeconds(5),
                RaidDuration = TimeSpan.FromMinutes(2),
                MaxParticipatingBots = 0,
                Timetable = [],
                Bosses =
                [
                    new WorldBossDefinition
                    {
                        BossMonsterNumber = 44,
                        BossName = "   ",
                        MapNumber = 0,
                        PosX = 10,
                        PosY = 10,
                        HealthMultiplier = -3.0f,
                        MinimumLevel = 1,
                    },
                ],
            };

            var player = await CreateEnteredPlayerAsync(gameContext, "Hero", level: 30).ConfigureAwait(false);
            var states = new List<WorldBossRaidStateUpdate>();
            Mock.Get(player.ViewPlugIns.GetPlugIn<IWorldBossRaidViewPlugIn>()!)
                .Setup(v => v.UpdateRaidStateAsync(It.IsAny<WorldBossRaidStateUpdate>()))
                .Callback((WorldBossRaidStateUpdate update) => states.Add(update))
                .Returns(ValueTask.CompletedTask);
            var goldenMessages = new List<string>();
            Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!)
                .Setup(v => v.ShowMessageAsync(It.IsAny<string>(), MessageType.GoldenCenter))
                .Callback((string text, MessageType _) => goldenMessages.Add(text))
                .Returns(ValueTask.CompletedTask);

            // Countdown phase uses MonsterDefinition.Designation and 1.0x fallback health.
            plugIn.ForceStart();
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            Assert.That(states.Last().Phase, Is.EqualTo(WorldBossRaidPhase.Countdown));
            Assert.That(states.Last().BossName, Is.EqualTo("Golden Dragon"));
            Assert.That(states.Last().MaxHealth, Is.EqualTo(1500u));

            // Active phase relocates away from safezone tile (10, 10) and spawns with 1500 HP.
            var state = plugIn.GetState(gameContext);
            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);

            var bossMonster = state.BossMonster!;
            Assert.That(bossMonster.Health, Is.EqualTo(1500));
            Assert.That(bossMonster.Position, Is.Not.EqualTo(new Point(10, 10)));
            Assert.That(map.Terrain.SafezoneMap[bossMonster.Position.X, bossMonster.Position.Y], Is.False);
            Assert.That(map.Terrain.WalkMap[bossMonster.Position.X, bossMonster.Position.Y], Is.True);

            // Timeout sends escaped golden notice with the fallback designation.
            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            Assert.That(goldenMessages.Any(m => m.Contains("Golden Dragon") && m.Contains("escaped")), Is.True);
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Verifies periodic broadcast interval throttling, non-reentrant execution lock protection,
    /// blank killer fallback in golden victory notices, and fault isolation when one player's view throws.
    /// </summary>
    [Test]
    public async ValueTask BroadcastThrottlingExecutionLockAndFaultyPlayerIsolationWorkAsync()
    {
        var (gameContext, plugIn) = CreateRaidContext();
        try
        {
            AddBossMonsterDefinition(gameContext, monsterNumber: 44, baseMaxHealth: 1000, designation: "Red Dragon");
            plugIn.Configuration = new WorldBossRaidConfiguration
            {
                PreStartMessageDelay = TimeSpan.Zero,
                RaidDuration = TimeSpan.FromMinutes(5),
                BroadcastIntervalSeconds = 30,
                BaseRewardZen = 500,
                BaseRewardExperience = 250,
                TopRankBonusMultipliers = [2.0f],
                MaxParticipatingBots = 0,
                Timetable = [],
                Bosses =
                [
                    new WorldBossDefinition { BossMonsterNumber = 44, BossName = "Red Dragon", MapNumber = 0, PosX = 120, PosY = 120, HealthMultiplier = 1.0f },
                ],
            };

            var healthyPlayer = await CreateEnteredPlayerAsync(gameContext, "Healthy", level: 50).ConfigureAwait(false);
            var faultyPlayer = await CreateEnteredPlayerAsync(gameContext, "Faulty", level: 50).ConfigureAwait(false);
            var disconnectedPlayer = await CreateEnteredPlayerAsync(gameContext, "Gone", level: 50).ConfigureAwait(false);
            await disconnectedPlayer.DisconnectAsync().ConfigureAwait(false);

            var healthyStates = new List<WorldBossRaidStateUpdate>();
            var healthyResults = new List<WorldBossRaidResultInfo>();
            var healthyView = Mock.Get(healthyPlayer.ViewPlugIns.GetPlugIn<IWorldBossRaidViewPlugIn>()!);
            healthyView.Setup(v => v.UpdateRaidStateAsync(It.IsAny<WorldBossRaidStateUpdate>()))
                .Callback((WorldBossRaidStateUpdate u) => healthyStates.Add(u))
                .Returns(ValueTask.CompletedTask);
            healthyView.Setup(v => v.ShowRaidResultAsync(It.IsAny<WorldBossRaidResultInfo>()))
                .Callback((WorldBossRaidResultInfo r) => healthyResults.Add(r))
                .Returns(ValueTask.CompletedTask);

            var goldenMessages = new List<string>();
            Mock.Get(healthyPlayer.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!)
                .Setup(v => v.ShowMessageAsync(It.IsAny<string>(), MessageType.GoldenCenter))
                .Callback((string text, MessageType _) => goldenMessages.Add(text))
                .Returns(ValueTask.CompletedTask);

            var faultyView = Mock.Get(faultyPlayer.ViewPlugIns.GetPlugIn<IWorldBossRaidViewPlugIn>()!);
            faultyView.Setup(v => v.UpdateRaidStateAsync(It.IsAny<WorldBossRaidStateUpdate>()))
                .Throws(new InvalidOperationException("Simulated broken view"));

            // Start the raid.
            plugIn.ForceStart();
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            var state = plugIn.GetState(gameContext);
            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);

            var countAfterStart = healthyStates.Count;
            Assert.That(countAfterStart, Is.GreaterThanOrEqualTo(2));

            // Tick before NextBroadcastUtc must be throttled (no extra broadcast).
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            Assert.That(healthyStates.Count, Is.EqualTo(countAfterStart));

            // Once NextBroadcastUtc is reached, a new periodic broadcast is sent even though Faulty throws.
            state.NextBroadcastUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            Assert.That(healthyStates.Count, Is.EqualTo(countAfterStart + 1));

            // Holding ExecutionLock makes an overlapping tick return immediately without ending a defeated boss.
            plugIn.AttackableGotHit(state.BossMonster!, healthyPlayer, new HitInfo(1200, 0, DamageAttributes.Undefined));
            state.BossDefeated = true;
            state.KillerName = "   ";
            Assert.That(await state.ExecutionLock.WaitAsync(0).ConfigureAwait(false), Is.True);
            try
            {
                await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
                Assert.That(state.State, Is.EqualTo(PeriodicTaskState.Started));
            }
            finally
            {
                state.ExecutionLock.Release();
            }

            // Releasing the lock lets the next tick finish the raid, reward Healthy and format '-' for blank KillerName.
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            Assert.That(state.State, Is.EqualTo(PeriodicTaskState.NotStarted));
            Assert.That(healthyPlayer.Money, Is.EqualTo(1000));
            Assert.That(healthyResults.Count, Is.EqualTo(1));
            Assert.That(goldenMessages.Any(m => m.Contains("Killing blow: -")), Is.True);
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Verifies that <c>/worldboss go</c> blocks players who fail the target map's own requirements and
    /// falls back to the boss coordinates when the target map defines no safezone spawn gate.
    /// </summary>
    [Test]
    public async ValueTask WorldBossGoEnforcesMapRequirementsAndFallsBackToBossCoordinatesWithoutSpawnGateAsync()
    {
        var (gameContext, plugIn) = CreateRaidContext();
        try
        {
            var restrictedMap = new BasicGameMapDefinition
            {
                Number = 9,
                IsActive = true,
                TerrainData = new byte[ushort.MaxValue + 3],
            };
            restrictedMap.MapRequirements.Add(new BasicAttributeRequirement
            {
                Attribute = Stats.Level,
                MinimumValue = 150,
            });
            gameContext.Configuration.Maps.Add(restrictedMap);

            plugIn.Configuration = new WorldBossRaidConfiguration
            {
                PreStartMessageDelay = TimeSpan.FromSeconds(30),
                RaidDuration = TimeSpan.FromMinutes(5),
                MaxParticipatingBots = 0,
                Timetable = [],
                Bosses =
                [
                    new WorldBossDefinition
                    {
                        BossMonsterNumber = 59,
                        BossName = "Zaikan",
                        MapNumber = 9,
                        PosX = 88,
                        PosY = 99,
                        MinimumLevel = 50,
                    },
                ],
            };

            var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
            await player.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
            player.Attributes![Stats.Level] = 100;

            var blueMessages = new List<string>();
            Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!)
                .Setup(v => v.ShowMessageAsync(It.IsAny<string>(), MessageType.BlueNormal))
                .Callback((string text, MessageType _) => blueMessages.Add(text))
                .Returns(ValueTask.CompletedTask);
            var mapChangeView = Mock.Get(player.ViewPlugIns.GetPlugIn<IMapChangePlugIn>()!);
            var command = new WorldBossChatCommandPlugIn();

            plugIn.ForceStart();
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);

            // Player meets boss.MinimumLevel (50) but fails restrictedMap's MapRequirements (150).
            await command.HandleCommandAsync(player, "/worldboss go").ConfigureAwait(false);
            Assert.That(blueMessages, Is.Not.Empty);
            Assert.That(player.SelectedCharacter!.CurrentMap?.Number, Is.Zero);
            mapChangeView.Verify(v => v.MapChangeAsync(), Times.Never);

            // Raising level to 160 satisfies MapRequirements; with no spawn gate on map 9, warp falls back to (88, 99).
            player.Attributes[Stats.Level] = 160;
            await command.HandleCommandAsync(player, "/worldboss go").ConfigureAwait(false);
            Assert.That(player.SelectedCharacter.CurrentMap, Is.SameAs(restrictedMap));
            Assert.That(player.SelectedCharacter.PositionX, Is.EqualTo(88));
            Assert.That(player.SelectedCharacter.PositionY, Is.EqualTo(99));
            mapChangeView.Verify(v => v.MapChangeAsync(), Times.Once);
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Verifies that the offline combat handler refuses to engage an overwhelming monster with the same
    /// monster number when the bot's raid objective points to a different map.
    /// </summary>
    [Test]
    public async ValueTask CombatHandlerRejectsOverwhelmingMonsterWhenObjectiveTargetsAnotherMapAsync()
    {
        const ushort bossMonsterNumber = 4501;
        var gameContext = (GameContext)GameContextTestHelper.CreateGameContext();
        gameContext.StopPeriodicTasks();
        try
        {
            var template = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
            var bot = new BotPlayer(gameContext) { Account = template.Account };
            await bot.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);
            await bot.PlayerState.TryAdvanceToAsync(PlayerState.Authenticated).ConfigureAwait(false);
            await bot.PlayerState.TryAdvanceToAsync(PlayerState.CharacterSelection).ConfigureAwait(false);
            await bot.SetSelectedCharacterAsync(template.SelectedCharacter!).ConfigureAwait(false);
            await bot.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
            bot.Account!.IsBot = true;
            bot.Attributes![Stats.Level] = 40;
            bot.IsAlive = true;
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

            var spawnArea = new MonsterSpawnArea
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
            var monsterOnCurrentMap = new Monster(
                spawnArea,
                bossDefinition,
                map,
                gameContext.DropGenerator,
                new BasicMonsterIntelligence(),
                gameContext.PlugInManager,
                gameContext.PathFinderPool);
            try
            {
                monsterOnCurrentMap.Initialize();
                await map.AddAsync(monsterOnCurrentMap).ConfigureAwait(false);
                monsterOnCurrentMap.OnSpawn();

                var settings = new BotMuHelperSettings();
                var combatHandler = new CombatHandler(bot, settings, new MovementHandler(bot, settings));

                // Same BossMonsterNumber, but objective is on map 57 while bot is still on map 0 -> must not engage.
                bot.WorldBossRaidObjective = new BotWorldBossRaidObjective(57, bossMonsterNumber, monsterOnCurrentMap.Position, "Raid Boss", DateTime.UtcNow, DateTime.UtcNow.AddMinutes(5));
                await combatHandler.PerformAttackAsync().ConfigureAwait(false);
                Assert.That(bot.Rotation, Is.EqualTo(Direction.North));
            }
            finally
            {
                await monsterOnCurrentMap.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Verifies that <see cref="WorldBossRaidViewPlugIn"/> ignores disconnected players with a null
    /// connection and cleanly truncates 4-byte UTF-8 surrogate-pair runes straddling 24-byte and 10-byte limits.
    /// </summary>
    [Test]
    public async ValueTask ViewPlugInHandlesNullConnectionAndFourByteUtf8RuneBoundariesAsync()
    {
        var (connectedPlayer, output) = CastleSiegeRemoteViewTestHelper.CreatePlayer();
        var (disconnectedPlayer, disconnectedOutput) = CastleSiegeRemoteViewTestHelper.CreatePlayer();
        await disconnectedPlayer.DisposeAsync().ConfigureAwait(false);
        var disconnectedView = new WorldBossRaidViewPlugIn(disconnectedPlayer);

        // Null connection returns cleanly without throwing or writing bytes.
        await disconnectedView.UpdateRaidStateAsync(new WorldBossRaidStateUpdate(
            WorldBossRaidPhase.Active, 44, 0, 10, 10, 100, 100, 30, 1, 1, 100, "Boss", [])).ConfigureAwait(false);
        await disconnectedView.ShowRaidResultAsync(new WorldBossRaidResultInfo(
            WorldBossRaidOutcome.Defeated, 0, 30, 1, 100, 10, 20, "Boss", "Hero", [])).ConfigureAwait(false);
        Assert.That(disconnectedOutput.Length, Is.Zero);

        // 22 ASCII bytes + 4-byte emoji (26 bytes) -> truncated cleanly to 22 bytes without splitting the surrogate pair.
        // 8 ASCII bytes + 4-byte emoji (12 bytes) -> truncated cleanly to 8 bytes.
        const string bossWith4ByteRuneAtBoundary = "1234567890123456789012\U0001F525";
        const string playerWith4ByteRuneAtBoundary = "12345678\U0001F525";
        var connectedView = new WorldBossRaidViewPlugIn(connectedPlayer);
        await connectedView.ShowRaidResultAsync(new WorldBossRaidResultInfo(
            WorldBossRaidOutcome.Defeated,
            MapNumber: 0,
            DurationSeconds: 90,
            OwnRank: 1,
            OwnDamage: 5000,
            RewardZen: 1000,
            RewardExperience: 2000,
            BossName: bossWith4ByteRuneAtBoundary,
            KillerName: playerWith4ByteRuneAtBoundary,
            TopEntries:
            [
                new MUnique.OpenMU.GameLogic.Views.World.WorldBossRaidLeaderboardEntry(playerWith4ByteRuneAtBoundary, 5000, IsBot: false, IsSelf: true),
            ])).ConfigureAwait(false);

        var packet = (WorldBossRaidResult)output.ToArray().AsMemory();
        Assert.That(packet.BossName, Is.EqualTo("1234567890123456789012"));
        Assert.That(packet.KillerName, Is.EqualTo("12345678"));
        Assert.That(packet[0].Name, Is.EqualTo("12345678"));
    }

    /// <summary>
    /// Verifies that all localized World Boss player message templates format without placeholder mismatches
    /// across every shipped culture and that all admin-panel <see cref="DisplayAttribute"/> resources resolve.
    /// </summary>
    [Test]
    public void AllLocalizedWorldBossMessagesAndAdminDisplayAttributesResolveCleanly()
    {
        var templates = new (string Key, object[] Args)[]
        {
            (nameof(PlayerMessage.WorldBossRaidUnavailable), []),
            (nameof(PlayerMessage.WorldBossRaidNotActive), []),
            (nameof(PlayerMessage.WorldBossRaidStatusMessage), ["Hydra", "Atlans", 20, 25, 4000u, 8000u, 50, (ushort)120, (ushort)5]),
            (nameof(PlayerMessage.WorldBossRaidNextScheduleMessage), ["22/12/2026 16:00"]),
            (nameof(PlayerMessage.WorldBossRaidNoScheduleMessage), []),
            (nameof(PlayerMessage.WorldBossRaidLevelRequired), [100]),
            (nameof(PlayerMessage.WorldBossRaidWarpUnavailable), []),
            (nameof(PlayerMessage.WorldBossRaidRewardMessage), [2_000_000u, 5_000_000u]),
            (nameof(PlayerMessage.WorldBossRaidCountdownNotice), ["Hydra", "Atlans", 10]),
            (nameof(PlayerMessage.WorldBossRaidStartedNotice), ["Hydra", "Atlans", (byte)20, (byte)25]),
            (nameof(PlayerMessage.WorldBossRaidDefeatedNotice), ["Hydra", "Hero"]),
            (nameof(PlayerMessage.WorldBossRaidEscapedNotice), ["Hydra"]),
            (nameof(PlayerMessage.WorldBossRaidForceStartInitiated), []),
            (nameof(PlayerMessage.WorldBossRaidForceStartUnavailable), []),
        };

        foreach (var cultureName in new[] { "en", "de", "es", "pt", "zh-CN", "vi" })
        {
            var culture = CultureInfo.GetCultureInfo(cultureName);
            foreach (var (key, args) in templates)
            {
                var pattern = PlayerMessage.ResourceManager.GetString(key, culture);
                Assert.That(pattern, Is.Not.Null.And.Not.Empty, $"Missing resource '{key}' for culture '{cultureName}'.");
                var formatted = args.Length == 0 ? pattern! : string.Format(culture, pattern!, args);
                Assert.That(formatted, Is.Not.Empty);
                Assert.That(formatted, Does.Not.Contain("{0}"));
            }
        }

        var plugInTypes = new[]
        {
            typeof(WorldBossRaidPlugIn),
            typeof(WorldBossChatCommandPlugIn),
            typeof(StartWorldBossChatCommandPlugIn),
            typeof(WorldBossRaidViewPlugIn),
        };

        foreach (var type in plugInTypes)
        {
            var display = type.GetCustomAttribute<DisplayAttribute>();
            Assert.That(display, Is.Not.Null, $"Missing DisplayAttribute on {type.Name}.");
            Assert.That(display!.GetName(), Is.Not.Null.And.Not.Empty, $"Empty DisplayAttribute.Name on {type.Name}.");
            Assert.That(display.GetDescription(), Is.Not.Null.And.Not.Empty, $"Empty DisplayAttribute.Description on {type.Name}.");
        }

        foreach (var configType in new[] { typeof(WorldBossRaidConfiguration), typeof(WorldBossDefinition) })
        {
            foreach (var prop in configType.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                var display = prop.GetCustomAttribute<DisplayAttribute>();
                Assert.That(display, Is.Not.Null, $"Missing DisplayAttribute on {configType.Name}.{prop.Name}.");
                Assert.That(display!.GetName(), Is.Not.Null.And.Not.Empty, $"Empty DisplayAttribute.Name on {configType.Name}.{prop.Name}.");
            }
        }
    }

    private static (GameContext GameContext, WorldBossRaidPlugIn PlugIn) CreateRaidContext()
    {
        var gameContext = (GameContext)GameContextTestHelper.CreateGameContext(
            [new PlugInConfiguration { TypeId = typeof(WorldBossRaidPlugIn).GUID, IsActive = true }],
            maximumLevel: 400);
        gameContext.StopPeriodicTasks();
        var plugIn = WorldBossRaidPlugIn.GetActivePlugIn(gameContext)!;
        return (gameContext, plugIn);
    }

    private static void AddBossMonsterDefinition(IGameContext gameContext, short monsterNumber, float baseMaxHealth, string designation)
    {
        var definition = new BasicMonsterDefinition
        {
            Id = Guid.NewGuid(),
            Number = monsterNumber,
            Designation = designation,
            ObjectKind = NpcObjectKind.Monster,
            IsActive = true,
        };
        definition.Attributes.Add(new BasicMonsterAttribute { AttributeDefinition = Stats.Level, Value = 80 });
        definition.Attributes.Add(new BasicMonsterAttribute { AttributeDefinition = Stats.MaximumHealth, Value = baseMaxHealth });
        gameContext.Configuration.Monsters.Add(definition);
    }

    private static async ValueTask<Player> CreateEnteredPlayerAsync(GameContext gameContext, string name, int level)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        player.SelectedCharacter!.Id = Guid.NewGuid();
        player.SelectedCharacter.Name = name;
        player.Account!.IsBot = false;
        await player.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
        player.Attributes![Stats.Level] = level;
        await gameContext.AddPlayerAsync(player).ConfigureAwait(false);
        return player;
    }
}
