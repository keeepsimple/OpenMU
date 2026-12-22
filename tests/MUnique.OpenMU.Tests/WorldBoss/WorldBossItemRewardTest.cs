// <copyright file="WorldBossItemRewardTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.CustomItems;
using MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;
using BasicItemDefinition = MUnique.OpenMU.Persistence.BasicModel.ItemDefinition;

/// <summary>
/// Tests the item rewards of <see cref="WorldBossDefinition"/>.
/// </summary>
[TestFixture]
public class WorldBossItemRewardTest
{
    /// <summary>
    /// Only rewards whose maximum rank covers the player's rank are rolled.
    /// </summary>
    [Test]
    public void RollGivesOnlyRewardsWithinRank()
    {
        var kundun = GetKundun();

        var result = WorldBossRaidPlugIn.RollItemRewards(kundun, 2, () => 0).ToList();

        Assert.That(result.Select(r => r.ItemGroup), Is.EqualTo(new byte[] { 7, 8, 9, 10, 11 }));
        Assert.That(result.All(r => r.ItemNumber == CustomItemNumbers.ArmorNumber), Is.True);
    }

    /// <summary>
    /// A roll at or above the chance gives nothing; a low roll at rank 1 gives everything.
    /// </summary>
    [Test]
    public void RollRespectsChance()
    {
        var kundun = GetKundun();

        Assert.That(WorldBossRaidPlugIn.RollItemRewards(kundun, 1, () => 0.5), Is.Empty);
        Assert.That(WorldBossRaidPlugIn.RollItemRewards(kundun, 1, () => 0.01).Count(), Is.EqualTo(7));
    }

    /// <summary>
    /// Players without damage or bots (rank 0) get nothing.
    /// </summary>
    [Test]
    public void RankZeroGetsNothing()
    {
        Assert.That(WorldBossRaidPlugIn.RollItemRewards(GetKundun(), 0, () => 0), Is.Empty);
    }

    /// <summary>
    /// Only Kundun has item rewards by default.
    /// </summary>
    [Test]
    public void DefaultsOnlyKundunHasItemRewards()
    {
        var bosses = WorldBossRaidConfiguration.CreateDefault().Bosses;

        Assert.That(bosses.Where(b => b.ItemRewards.Count > 0).Select(b => b.BossName), Is.EqualTo(new[] { "Kundun" }));
    }

    /// <summary>
    /// A reward for a player with a full inventory is dropped at the player's feet, owned by the player.
    /// </summary>
    /// <returns>The async task.</returns>
    [Test]
    public async ValueTask FullInventoryDropsRewardWithOwner()
    {
        var (gameContext, plugIn) = WorldBossRaidPlugInTest.CreateRaidContext();
        try
        {
            WorldBossRaidPlugInTest.AddBossMonsterDefinition(gameContext, monsterNumber: 44, baseMaxHealth: 1000);
            var rewardDefinition = new BasicItemDefinition { Group = 7, Number = 80, Width = 1, Height = 1, Durability = 1 };
            var filler = new BasicItemDefinition { Group = 14, Number = 1, Width = 1, Height = 1, Durability = 1 };
            gameContext.Configuration.Items.Add(rewardDefinition);
            plugIn.ItemRewardRoll = () => 0;
            plugIn.Configuration = new WorldBossRaidConfiguration
            {
                PreStartMessageDelay = TimeSpan.FromSeconds(15),
                RaidDuration = TimeSpan.FromMinutes(5),
                MaxParticipatingBots = 0,
                Timetable = [],
                Bosses =
                [
                    new WorldBossDefinition
                    {
                        BossMonsterNumber = 44,
                        MapNumber = 0,
                        PosX = 135,
                        PosY = 125,
                        HealthMultiplier = 1.0f,
                        ItemRewards = [new WorldBossItemReward { ItemGroup = 7, ItemNumber = 80, Chance = 1, MaximumRank = 1 }],
                    },
                ],
            };

            var hero = await WorldBossRaidPlugInTest.CreateEnteredPlayerAsync(gameContext, "Hero", level: 10, isBot: false).ConfigureAwait(false);
            var added = true;
            while (added)
            {
                var item = new Item { Definition = filler, Durability = 1 };
                added = await hero.Inventory!.AddItemAsync(item).ConfigureAwait(false);
            }

            plugIn.ForceStart();
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            var state = plugIn.GetState(gameContext);
            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            await state.BossMonster!.ApplyDamageAsync(hero, 1000).ConfigureAwait(false);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);

            var drops = hero.CurrentMap!.GetDropsInRange(hero.Position, 10).OfType<DroppedItem>().ToList();
            Assert.That(drops, Has.Count.EqualTo(1));
            Assert.That(drops[0].Item.Definition, Is.SameAs(rewardDefinition));
            Assert.That(drops[0].IsPlayerAnOwner(hero), Is.True);
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static WorldBossDefinition GetKundun()
        => WorldBossRaidConfiguration.CreateDefault().Bosses.Single(b => b.BossName == "Kundun");
}
