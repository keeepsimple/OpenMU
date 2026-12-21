// <copyright file="WorldBossAdditionalTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Bots;
using MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;
using MUnique.OpenMU.GameLogic.Views.World;
using MUnique.OpenMU.GameServer.RemoteView.World;
using MUnique.OpenMU.Network.Packets.ServerToClient;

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
}
