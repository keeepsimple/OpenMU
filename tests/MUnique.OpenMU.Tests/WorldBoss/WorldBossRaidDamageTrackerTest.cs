// <copyright file="WorldBossRaidDamageTrackerTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;

/// <summary>
/// Tests the damage tracking, leaderboard building and fair reward calculation of
/// <see cref="WorldBossRaidDamageTracker"/>.
/// </summary>
[TestFixture]
public class WorldBossRaidDamageTrackerTest
{
    /// <summary>
    /// Damage of multiple hits and participants (including bots) is accumulated and the top entries
    /// are ordered by damage descending.
    /// </summary>
    [Test]
    public void AccumulatesDamageAndBuildsTopFive()
    {
        var tracker = new WorldBossRaidDamageTracker();
        var humanId = Guid.NewGuid();
        var botId = Guid.NewGuid();
        tracker.AddDamage(humanId, "Hero", false, 100);
        tracker.AddDamage(humanId, "Hero", false, 50);
        tracker.AddDamage(botId, "BotOne", true, 500);
        tracker.AddDamage(Guid.NewGuid(), "PlayerTwo", false, 300);
        tracker.AddDamage(Guid.NewGuid(), "PlayerThree", false, 250);
        tracker.AddDamage(Guid.NewGuid(), "PlayerFour", false, 200);
        tracker.AddDamage(Guid.NewGuid(), "PlayerFive", false, 150);

        var top = tracker.GetTopEntries(5);

        Assert.That(tracker.GetDamage(humanId), Is.EqualTo(150u));
        Assert.That(tracker.ParticipantCount, Is.EqualTo(6));
        Assert.That(top.Count, Is.EqualTo(5));
        Assert.That(top.Select(entry => entry.Damage), Is.EqualTo(new uint[] { 500, 300, 250, 200, 150 }));
        Assert.That(top[0].Name, Is.EqualTo("BotOne"));
        Assert.That(top[0].IsBot, Is.True);
        Assert.That(top.Skip(1).Any(entry => entry.IsBot), Is.False);
    }

    /// <summary>
    /// The receiving player's entry is flagged as self, and bots can be excluded from the leaderboard.
    /// </summary>
    [Test]
    public async ValueTask MarksSelfOnLeaderboardAndCanExcludeBotsAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.SelectedCharacter!.Id = Guid.NewGuid();
        player.SelectedCharacter.Name = "SelfHero";
        player.Account!.IsBot = false;
        var tracker = new WorldBossRaidDamageTracker();
        tracker.AddDamage(player, 400);
        tracker.AddDamage(Guid.NewGuid(), "BotStrong", true, 1000);

        var top = tracker.GetTopEntries(5, player);
        var humanOnly = tracker.GetTopEntries(5, player, includeBots: false);

        Assert.That(top.Count, Is.EqualTo(2));
        Assert.That(top[0].IsBot, Is.True);
        Assert.That(top[0].IsSelf, Is.False);
        Assert.That(top[1].IsSelf, Is.True);
        Assert.That(top[1].IsBot, Is.False);
        Assert.That(humanOnly.Count, Is.EqualTo(1));
        Assert.That(humanOnly[0].Name, Is.EqualTo("SelfHero"));
        Assert.That(humanOnly[0].IsSelf, Is.True);
    }

    /// <summary>
    /// Lost damage is capped instead of wrapping around.
    /// </summary>
    [Test]
    public void DamageAccumulationDoesNotOverflow()
    {
        var tracker = new WorldBossRaidDamageTracker();
        var id = Guid.NewGuid();
        tracker.AddDamage(id, "Hero", false, uint.MaxValue - 10);
        tracker.AddDamage(id, "Hero", false, 100);

        Assert.That(tracker.GetDamage(id), Is.EqualTo(uint.MaxValue));
    }

    /// <summary>
    /// Only human players receive a reward and bots never reduce the human player's reward rank.
    /// </summary>
    [Test]
    public void RewardsOnlyHumanPlayersAndBotsDoNotReduceHumanRank()
    {
        var configuration = new WorldBossRaidConfiguration
        {
            BaseRewardZen = 1000,
            BaseRewardExperience = 500,
            TopRankBonusMultipliers = [2.0f, 1.5f, 1.25f],
        };
        var tracker = new WorldBossRaidDamageTracker();
        var botId = Guid.NewGuid();
        var bestHumanId = Guid.NewGuid();
        var secondHumanId = Guid.NewGuid();
        tracker.AddDamage(botId, "BotStrong", true, 10000);
        tracker.AddDamage(bestHumanId, "BestHuman", false, 500);
        tracker.AddDamage(secondHumanId, "SecondHuman", false, 100);

        var botReward = tracker.CalculateReward(botId, configuration);
        var bestHumanReward = tracker.CalculateReward(bestHumanId, configuration);
        var secondHumanReward = tracker.CalculateReward(secondHumanId, configuration);

        Assert.That(tracker.GetRank(bestHumanId), Is.EqualTo(2));
        Assert.That(tracker.GetRank(bestHumanId, includeBots: false), Is.EqualTo(1));
        Assert.That(botReward, Is.EqualTo(default(WorldBossRaidReward)));
        Assert.That(bestHumanReward, Is.EqualTo(new WorldBossRaidReward(2000, 1000)));
        Assert.That(secondHumanReward, Is.EqualTo(new WorldBossRaidReward(1500, 750)));
    }

    /// <summary>
    /// Ranks beyond the configured bonus list receive the base reward, and rank 0 receives nothing.
    /// </summary>
    [Test]
    public void RewardForRankWithoutBonusUsesBaseReward()
    {
        var reward = WorldBossRaidDamageTracker.ComputeReward(4, 1000, 500, [2.0f, 1.5f, 1.25f]);

        Assert.That(reward, Is.EqualTo(new WorldBossRaidReward(1000, 500)));
        Assert.That(WorldBossRaidDamageTracker.ComputeReward(0, 1000, 500, [2.0f]), Is.EqualTo(default(WorldBossRaidReward)));
    }

    /// <summary>
    /// Resetting the tracker clears the leaderboard for the next raid.
    /// </summary>
    [Test]
    public void ResetClearsEntries()
    {
        var tracker = new WorldBossRaidDamageTracker();
        tracker.AddDamage(Guid.NewGuid(), "Hero", false, 100);
        tracker.Reset();

        Assert.That(tracker.ParticipantCount, Is.Zero);
        Assert.That(tracker.GetTopEntries(5), Is.Empty);
    }

    /// <summary>
    /// Zero damage, non-positive leaderboard counts, missing configurations and bot reward ranks are handled safely.
    /// </summary>
    [Test]
    public async ValueTask ZeroDamageAndBoundaryInputsAreHandledSafelyAsync()
    {
        var tracker = new WorldBossRaidDamageTracker();
        var id = Guid.NewGuid();
        var bot = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        bot.SelectedCharacter!.Id = Guid.NewGuid();
        bot.SelectedCharacter.Name = "BotParticipant";
        bot.Account!.IsBot = true;

        tracker.AddDamage(id, "ZeroHit", false, 0);
        tracker.AddDamage(bot, 0);
        Assert.That(tracker.ParticipantCount, Is.Zero);
        Assert.That(tracker.GetRank(id), Is.Zero);
        Assert.That(tracker.GetDamage(id), Is.Zero);

        tracker.AddDamage(bot, 250);
        Assert.That(tracker.GetHumanOnlyRank(bot), Is.Zero);
        Assert.That(tracker.CalculateReward(bot, new WorldBossRaidConfiguration()), Is.EqualTo(default(WorldBossRaidReward)));
        Assert.That(tracker.GetTopEntries(0), Is.Empty);
        Assert.That(tracker.GetTopEntries(-1), Is.Empty);
    }

    /// <summary>
    /// Equal damage entries break ties deterministically by name (case-insensitive) and reward calculation
    /// clamps negative multipliers to zero and saturates on overflow.
    /// </summary>
    [Test]
    public void TiesBreakByNameAndRewardMultipliersClampSafely()
    {
        var tracker = new WorldBossRaidDamageTracker();
        tracker.AddDamage(Guid.NewGuid(), "zeta", false, 500);
        tracker.AddDamage(Guid.NewGuid(), "Alpha", false, 500);
        tracker.AddDamage(Guid.NewGuid(), "beta", false, 500);

        var top = tracker.GetTopEntries(5);

        Assert.That(top.Select(entry => entry.Name), Is.EqualTo(new[] { "Alpha", "beta", "zeta" }));
        Assert.That(WorldBossRaidDamageTracker.ComputeReward(1, 1000, 500, [-2.0f]), Is.EqualTo(default(WorldBossRaidReward)));
        Assert.That(
            WorldBossRaidDamageTracker.ComputeReward(1, uint.MaxValue, uint.MaxValue, [2.5f]),
            Is.EqualTo(new WorldBossRaidReward(uint.MaxValue, uint.MaxValue)));
    }

    /// <summary>
    /// Damage added by character identifier can be resolved for a player instance: the player is marked as
    /// self on the leaderboard, receives the human-only rank reward by both overloads, and blank names do
    /// not overwrite an existing participant name.
    /// </summary>
    [Test]
    public async ValueTask GuidParticipantMatchesPlayerSelfFlagAndRewardAndKeepsExistingNameAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var humanId = Guid.NewGuid();
        player.SelectedCharacter!.Id = humanId;
        player.SelectedCharacter.Name = "Hero";
        player.Account!.IsBot = false;

        var configuration = new WorldBossRaidConfiguration
        {
            BaseRewardZen = 1000,
            BaseRewardExperience = 400,
            TopRankBonusMultipliers = [2.0f, 1.5f],
        };
        var tracker = new WorldBossRaidDamageTracker();
        tracker.AddDamage(humanId, "Hero", false, 1000);
        tracker.AddDamage(Guid.NewGuid(), "BotStrong", true, 5000);

        var top = tracker.GetTopEntries(5, player);
        Assert.That(top.Count, Is.EqualTo(2));
        Assert.That(top[0].IsBot, Is.True);
        Assert.That(top[0].IsSelf, Is.False);
        Assert.That(top[1].Name, Is.EqualTo("Hero"));
        Assert.That(top[1].IsSelf, Is.True);
        Assert.That(tracker.GetDamage(player), Is.EqualTo(1000u));
        Assert.That(tracker.GetRank(player), Is.EqualTo(2));
        Assert.That(tracker.GetHumanOnlyRank(player), Is.EqualTo(1));
        Assert.That(tracker.CalculateReward(player, configuration), Is.EqualTo(new WorldBossRaidReward(2000, 800)));
        Assert.That(tracker.CalculateReward(humanId, configuration), Is.EqualTo(new WorldBossRaidReward(2000, 800)));

        var humanOnly = tracker.GetTopEntries(5, player, includeBots: false);
        Assert.That(humanOnly.Count, Is.EqualTo(1));
        Assert.That(humanOnly[0].IsSelf, Is.True);

        tracker.AddDamage(humanId, "   ", false, 500);
        var updated = tracker.GetTopEntries(1, player, includeBots: false);
        Assert.That(updated.Single().Name, Is.EqualTo("Hero"));
        Assert.That(updated.Single().Damage, Is.EqualTo(1500u));
    }

    /// <summary>
    /// A player whose character has an empty identifier still accumulates damage consistently across multiple hits.
    /// </summary>
    [Test]
    public async ValueTask PlayerWithEmptyCharacterIdAccumulatesConsistentlyAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.SelectedCharacter!.Id = Guid.Empty;
        player.SelectedCharacter.Name = "TransientHero";
        player.Account!.IsBot = false;

        var tracker = new WorldBossRaidDamageTracker();
        tracker.AddDamage(player, 120);
        tracker.AddDamage(player, 80);

        var top = tracker.GetTopEntries(5, player);

        Assert.That(tracker.ParticipantCount, Is.EqualTo(1));
        Assert.That(tracker.GetDamage(player), Is.EqualTo(200u));
        Assert.That(tracker.GetRank(player), Is.EqualTo(1));
        Assert.That(tracker.GetHumanOnlyRank(player), Is.EqualTo(1));
        Assert.That(top.Single().IsSelf, Is.True);
    }
}
