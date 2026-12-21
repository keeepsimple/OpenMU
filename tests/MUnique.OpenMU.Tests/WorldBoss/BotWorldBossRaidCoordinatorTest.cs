// <copyright file="BotWorldBossRaidCoordinatorTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Runtime.CompilerServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Bots;
using MUnique.OpenMU.GameLogic.MiniGames;
using MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.PlugIns;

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
