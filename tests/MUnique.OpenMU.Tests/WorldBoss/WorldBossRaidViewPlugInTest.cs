// <copyright file="WorldBossRaidViewPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;
using MUnique.OpenMU.GameLogic.Views.World;
using MUnique.OpenMU.GameServer.RemoteView.World;
using MUnique.OpenMU.Network.Packets.ServerToClient;

/// <summary>
/// Unit tests for <see cref="WorldBossRaidViewPlugIn"/> packet serialization (<c>0xBF/0x60</c> and <c>0xBF/0x61</c>).
/// </summary>
[TestFixture]
public class WorldBossRaidViewPlugInTest
{
    /// <summary>
    /// Verifies that <see cref="WorldBossRaidViewPlugIn.UpdateRaidStateAsync"/> serializes all fields,
    /// clamps the leaderboard to at most 5 entries and encodes the bot/self bit flags accurately.
    /// </summary>
    [Test]
    public async ValueTask UpdateRaidStateSerializesPacketAndClampsTopFiveEntriesAsync()
    {
        var (player, output) = CastleSiegeRemoteViewTestHelper.CreatePlayer();
        var view = new WorldBossRaidViewPlugIn(player);
        var entries = new[]
        {
            new MUnique.OpenMU.GameLogic.Views.World.WorldBossRaidLeaderboardEntry("BotLeader", 9500, IsBot: true, IsSelf: false),
            new MUnique.OpenMU.GameLogic.Views.World.WorldBossRaidLeaderboardEntry("SelfHero", 7200, IsBot: false, IsSelf: true),
            new MUnique.OpenMU.GameLogic.Views.World.WorldBossRaidLeaderboardEntry("AllyOne", 4100, IsBot: false, IsSelf: false),
            new MUnique.OpenMU.GameLogic.Views.World.WorldBossRaidLeaderboardEntry("BotSelf", 3000, IsBot: true, IsSelf: true),
            new MUnique.OpenMU.GameLogic.Views.World.WorldBossRaidLeaderboardEntry("AllyTwo", 1200, IsBot: false, IsSelf: false),
            new MUnique.OpenMU.GameLogic.Views.World.WorldBossRaidLeaderboardEntry("DroppedSix", 500, IsBot: false, IsSelf: false),
        };
        var state = new WorldBossRaidStateUpdate(
            WorldBossRaidPhase.Active,
            BossMonsterNumber: 459,
            MapNumber: 57,
            PosX: 80,
            PosY: 85,
            CurrentHealth: 125_000,
            MaxHealth: 500_000,
            RemainingSeconds: 185,
            ParticipantCount: 12,
            OwnRank: 2,
            OwnDamage: 7200,
            BossName: "Selupan",
            TopEntries: entries);

        await view.UpdateRaidStateAsync(state).ConfigureAwait(false);

        var bytes = output.ToArray().AsMemory();
        var expectedLength = WorldBossRaidState.GetRequiredSize(5);
        Assert.That(bytes.Length, Is.EqualTo(expectedLength));
        Assert.That(bytes.Span[..4].ToArray(), Is.EqualTo(new byte[] { 0xC1, (byte)expectedLength, 0xBF, 0x60 }));

        var packet = (WorldBossRaidState)bytes;
        Assert.That(packet.Phase, Is.EqualTo((byte)WorldBossRaidPhase.Active));
        Assert.That(packet.BossMonsterNumber, Is.EqualTo(459));
        Assert.That(packet.MapNumber, Is.EqualTo(57));
        Assert.That(packet.PosX, Is.EqualTo(80));
        Assert.That(packet.PosY, Is.EqualTo(85));
        Assert.That(packet.CurrentHealth, Is.EqualTo(125_000u));
        Assert.That(packet.MaxHealth, Is.EqualTo(500_000u));
        Assert.That(packet.RemainingSeconds, Is.EqualTo(185));
        Assert.That(packet.ParticipantCount, Is.EqualTo(12));
        Assert.That(packet.OwnRank, Is.EqualTo(2));
        Assert.That(packet.OwnDamage, Is.EqualTo(7200u));
        Assert.That(packet.BossName, Is.EqualTo("Selupan"));
        Assert.That(packet.TopCount, Is.EqualTo(5));

        Assert.That(packet[0].Name, Is.EqualTo("BotLeader"));
        Assert.That(packet[0].Damage, Is.EqualTo(9500u));
        Assert.That(packet[0].Flags, Is.EqualTo(0x01));

        Assert.That(packet[1].Name, Is.EqualTo("SelfHero"));
        Assert.That(packet[1].Damage, Is.EqualTo(7200u));
        Assert.That(packet[1].Flags, Is.EqualTo(0x02));

        Assert.That(packet[2].Flags, Is.Zero);
        Assert.That(packet[3].Flags, Is.EqualTo(0x03));
        Assert.That(packet[4].Name, Is.EqualTo("AllyTwo"));
    }

    /// <summary>
    /// Verifies that <see cref="WorldBossRaidViewPlugIn.ShowRaidResultAsync"/> serializes the result summary
    /// and truncates multi-byte UTF-8 names cleanly on rune boundaries without producing invalid UTF-8 sequences.
    /// </summary>
    [Test]
    public async ValueTask ShowRaidResultSerializesFieldsAndTruncatesMultiByteUtf8CleanlyAsync()
    {
        var (player, output) = CastleSiegeRemoteViewTestHelper.CreatePlayer();
        var view = new WorldBossRaidViewPlugIn(player);
        const string longVietnameseBossName = "Rồng Đỏ Huyền Thoại Cực Mạnh";
        const string longVietnameseKillerName = "ChiếnBinhSố1";
        var result = new WorldBossRaidResultInfo(
            WorldBossRaidOutcome.Defeated,
            MapNumber: 0,
            DurationSeconds: 142,
            OwnRank: 1,
            OwnDamage: 42_000,
            RewardZen: 2_000_000,
            RewardExperience: 10_000_000,
            BossName: longVietnameseBossName,
            KillerName: longVietnameseKillerName,
            TopEntries:
            [
                new MUnique.OpenMU.GameLogic.Views.World.WorldBossRaidLeaderboardEntry(longVietnameseKillerName, 42_000, IsBot: false, IsSelf: true),
            ]);

        await view.ShowRaidResultAsync(result).ConfigureAwait(false);

        var bytes = output.ToArray().AsMemory();
        var expectedLength = WorldBossRaidResult.GetRequiredSize(1);
        Assert.That(bytes.Length, Is.EqualTo(expectedLength));
        Assert.That(bytes.Span[..4].ToArray(), Is.EqualTo(new byte[] { 0xC1, (byte)expectedLength, 0xBF, 0x61 }));

        var packet = (WorldBossRaidResult)bytes;
        Assert.That(packet.Outcome, Is.EqualTo((byte)WorldBossRaidOutcome.Defeated));
        Assert.That(packet.MapNumber, Is.Zero);
        Assert.That(packet.DurationSeconds, Is.EqualTo(142));
        Assert.That(packet.OwnRank, Is.EqualTo(1));
        Assert.That(packet.OwnDamage, Is.EqualTo(42_000u));
        Assert.That(packet.RewardZen, Is.EqualTo(2_000_000u));
        Assert.That(packet.RewardExperience, Is.EqualTo(10_000_000u));
        Assert.That(packet.TopCount, Is.EqualTo(1));

        Assert.That(Encoding.UTF8.GetByteCount(packet.BossName), Is.LessThanOrEqualTo(24));
        Assert.That(longVietnameseBossName, Does.StartWith(packet.BossName));
        Assert.That(packet.BossName, Does.Not.Contain("\uFFFD"));

        Assert.That(Encoding.UTF8.GetByteCount(packet.KillerName), Is.LessThanOrEqualTo(10));
        Assert.That(longVietnameseKillerName, Does.StartWith(packet.KillerName));
        Assert.That(packet.KillerName, Does.Not.Contain("\uFFFD"));
        Assert.That(packet[0].Name, Is.EqualTo(packet.KillerName));
        Assert.That(packet[0].Flags, Is.EqualTo(0x02));
    }

    /// <summary>
    /// When <see cref="WorldBossRaidConfiguration.BroadcastRaidHudPackets"/> is disabled, the view plugin
    /// suppresses both custom packets so vanilla clients only receive standard chat notices.
    /// </summary>
    [Test]
    public async ValueTask DisabledHudBroadcastSuppressesCustomPacketsAsync()
    {
        var (player, output) = CastleSiegeRemoteViewTestHelper.CreatePlayer();
        var raidPlugIn = new WorldBossRaidPlugIn
        {
            Configuration = new WorldBossRaidConfiguration
            {
                BroadcastRaidHudPackets = false,
            },
        };
        player.GameContext.PlugInManager.RegisterPlugInAtPlugInPoint<IPeriodicTaskPlugIn>(raidPlugIn);
        var view = new WorldBossRaidViewPlugIn(player);

        await view.UpdateRaidStateAsync(new WorldBossRaidStateUpdate(
            WorldBossRaidPhase.Active,
            44,
            0,
            100,
            100,
            500,
            1000,
            60,
            1,
            1,
            500,
            "Red Dragon",
            [])).ConfigureAwait(false);
        await view.ShowRaidResultAsync(new WorldBossRaidResultInfo(
            WorldBossRaidOutcome.Defeated,
            0,
            60,
            1,
            500,
            1000,
            2000,
            "Red Dragon",
            "Hero",
            [])).ConfigureAwait(false);

        Assert.That(output.Length, Is.Zero);
    }
}
