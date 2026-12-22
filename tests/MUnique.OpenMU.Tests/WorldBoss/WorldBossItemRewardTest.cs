// <copyright file="WorldBossItemRewardTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.CustomItems;
using MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;
using BasicCharacterClass = MUnique.OpenMU.Persistence.BasicModel.CharacterClass;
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

        var result = WorldBossRaidPlugIn.RollItemRewards(kundun, 2, () => 0, _ => true).ToList();

        Assert.That(result.Select(r => (r.ItemGroup, r.ItemNumber)), Is.EqualTo(CustomItemNumbers.ArmorItems));
    }

    /// <summary>
    /// A roll at or above the chance gives nothing; a low roll at rank 1 gives everything.
    /// </summary>
    [Test]
    public void RollRespectsChance()
    {
        var kundun = GetKundun();

        Assert.That(WorldBossRaidPlugIn.RollItemRewards(kundun, 1, () => 0.5, _ => true), Is.Empty);
        Assert.That(WorldBossRaidPlugIn.RollItemRewards(kundun, 1, () => 0.001, _ => true).Count(), Is.EqualTo(43));
    }

    /// <summary>
    /// Players without damage or bots (rank 0) get nothing.
    /// </summary>
    [Test]
    public void RankZeroGetsNothing()
    {
        Assert.That(WorldBossRaidPlugIn.RollItemRewards(GetKundun(), 0, () => 0, _ => true), Is.Empty);
    }

    /// <summary>
    /// Only Kundun has non-earring item rewards by default; the other bosses only give their earring.
    /// </summary>
    [Test]
    public void DefaultsOnlyKundunHasNonEarringRewards()
    {
        var bosses = WorldBossRaidConfiguration.CreateDefault().Bosses;

        Assert.That(bosses.Where(b => b.ItemRewards.Any(r => !CustomItemNumbers.EarringNumbers.Contains((r.ItemGroup, r.ItemNumber)))).Select(b => b.BossName), Is.EqualTo(new[] { "Kundun" }));
    }

    /// <summary>
    /// The earrings are given by the bosses of the specification, with a lower chance for the Celestial Earring.
    /// </summary>
    [Test]
    public void DefaultsGiveEarringsFromTheSpecifiedBosses()
    {
        var bosses = WorldBossRaidConfiguration.CreateDefault().Bosses;
        short[] Earrings(string name) => bosses.Single(b => b.BossName == name).ItemRewards
            .Where(r => CustomItemNumbers.EarringNumbers.Contains((r.ItemGroup, r.ItemNumber))).Select(r => r.ItemNumber).ToArray();

        Assert.That(Earrings("Red Dragon"), Is.EqualTo(new short[] { 191 }));
        Assert.That(Earrings("Hydra"), Is.EqualTo(new short[] { 191 }));
        Assert.That(Earrings("Zaikan"), Is.EqualTo(new short[] { 191 }));
        Assert.That(Earrings("Selupan"), Is.EqualTo(new short[] { 192 }));
        Assert.That(Earrings("Kundun"), Is.EqualTo(new short[] { 192, 193 }));

        var kundun = GetKundun().ItemRewards;
        var fury = kundun.Single(r => r.ItemNumber == 192);
        var celestial = kundun.Single(r => r.ItemNumber == 193);
        Assert.That(celestial.Chance, Is.LessThan(fury.Chance));
        Assert.That(bosses.SelectMany(b => b.ItemRewards).All(r => r.Chance > 0 && r.MaximumRank >= 1), Is.True);
    }

    /// <summary>
    /// Every earring reward can be rolled by a class which wears the earring (all classes).
    /// </summary>
    [Test]
    public void EarringsAreRolledForAnyWearingClass()
    {
        foreach (var boss in WorldBossRaidConfiguration.CreateDefault().Bosses.Where(b => b.ItemRewards.Count > 0))
        {
            var expected = boss.ItemRewards.Where(r => r.ItemGroup == 13 && r.ItemNumber >= 191).Select(r => r.ItemNumber);
            var result = WorldBossRaidPlugIn.RollItemRewards(boss, 1, () => 0, r => r.ItemGroup == 13 && r.ItemNumber >= 191).Select(r => r.ItemNumber);
            Assert.That(result, Is.EqualTo(expected), boss.BossName);
        }
    }

    /// <summary>
    /// Only rewards which the player can wear are given.
    /// </summary>
    [Test]
    public void RewardsOnlyWearableItems()
    {
        var wearable = new HashSet<(byte, short)>
        {
            (7, 81), (8, 81), (9, 81), (10, 81), (11, 81), (12, CustomItemNumbers.DarkWizardWingNumber), (13, CustomItemNumbers.PetNumber),
        };

        var result = WorldBossRaidPlugIn.RollItemRewards(GetKundun(), 1, () => 0, r => wearable.Contains((r.ItemGroup, r.ItemNumber))).ToList();

        Assert.That(result.Select(r => (r.ItemGroup, r.ItemNumber)), Is.EquivalentTo(wearable));
    }

    /// <summary>
    /// Unwearable rewards don't consume a roll, so they don't change the outcome of the wearable ones.
    /// </summary>
    [Test]
    public void UnwearableItemsDoNotConsumeRolls()
    {
        WorldBossItemReward Reward(short number) => new() { ItemGroup = 7, ItemNumber = number, Chance = 0.5, MaximumRank = 1 };
        var boss = new WorldBossDefinition { ItemRewards = [Reward(1), Reward(2), Reward(3)] };
        var withUnwearable = new WorldBossDefinition { ItemRewards = [Reward(1), Reward(90), Reward(91), Reward(2), Reward(92), Reward(3)] };

        List<WorldBossItemReward> Run(WorldBossDefinition b)
        {
            var rolls = new Queue<double>([0.1, 0.9, 0.1]);
            return WorldBossRaidPlugIn.RollItemRewards(b, 1, rolls.Dequeue, r => r.ItemNumber < 90).ToList();
        }

        Assert.That(Run(withUnwearable).Select(r => r.ItemNumber), Is.EqualTo(Run(boss).Select(r => r.ItemNumber)).And.EqualTo(new short[] { 1, 3 }));
    }

    /// <summary>
    /// Kundun rewards every custom item by default, except the Earring of Vitality.
    /// </summary>
    [Test]
    public void DefaultsCoverAllCustomItems()
    {
        var bosses = WorldBossRaidConfiguration.CreateDefault().Bosses;
        var rewards = GetKundun().ItemRewards;

        var all = bosses.SelectMany(b => b.ItemRewards).Select(r => (r.ItemGroup, r.ItemNumber)).ToList();

        Assert.That(rewards, Has.Count.EqualTo(43));
        Assert.That(rewards.Select(r => (r.ItemGroup, r.ItemNumber)), Is.EquivalentTo(CustomItemNumbers.AllCustomItems.Where(k => k != (13, CustomItemNumbers.EarringOfVitalityNumber))));
        Assert.That(all, Is.SupersetOf(CustomItemNumbers.AllCustomItems), "every custom item is reachable");
        Assert.That(rewards.Where(r => CustomItemNumbers.ArmorItems.Contains((r.ItemGroup, r.ItemNumber))).All(r => r.Chance == 0.06 && r.MaximumRank == 3), Is.True);
        Assert.That(rewards.Where(r => !CustomItemNumbers.ArmorItems.Contains((r.ItemGroup, r.ItemNumber)) && r.ItemNumber != CustomItemNumbers.CelestialEarringNumber).All(r => r.Chance == 0.02 && r.MaximumRank == 1), Is.True);
        Assert.That(rewards.Single(r => r.ItemNumber == CustomItemNumbers.CelestialEarringNumber).Chance, Is.EqualTo(0.005));
    }

    /// <summary>
    /// A Dark Wizard winning against Kundun only receives the custom items of the Dark Wizard.
    /// </summary>
    /// <returns>The async task.</returns>
    [Test]
    public async ValueTask DarkWizardGetsOnlyWearableCustomItems()
    {
        var (gameContext, plugIn) = WorldBossRaidPlugInTest.CreateRaidContext();
        try
        {
            WorldBossRaidPlugInTest.AddBossMonsterDefinition(gameContext, monsterNumber: 275, baseMaxHealth: 1000);
            var darkWizard = new BasicCharacterClass { Id = Guid.NewGuid(), Number = 0 };
            var darkKnight = new BasicCharacterClass { Id = Guid.NewGuid(), Number = 4 };
            foreach (var (group, number) in CustomItemNumbers.AllCustomItems.Where(k => !CustomItemNumbers.EarringNumbers.Contains(k)))
            {
                var wizardItem = number is CustomItemNumbers.DarkWizardArmorNumber or CustomItemNumbers.DarkWizardWingNumber or CustomItemNumbers.PetNumber;
                var definition = new BasicItemDefinition { Group = group, Number = number, Width = 1, Height = 1, Durability = 1 };
                definition.QualifiedCharacters.Add(wizardItem ? darkWizard : darkKnight);
                gameContext.Configuration.Items.Add(definition);
            }

            plugIn.ItemRewardRoll = () => 0;
            var kundun = GetKundun();
            kundun.MapNumber = 0;
            kundun.PosX = 135;
            kundun.PosY = 125;
            kundun.HealthMultiplier = 1.0f;
            plugIn.Configuration = new WorldBossRaidConfiguration
            {
                PreStartMessageDelay = TimeSpan.FromSeconds(15),
                RaidDuration = TimeSpan.FromMinutes(5),
                MaxParticipatingBots = 0,
                Timetable = [],
                Bosses = [kundun],
            };

            var hero = await WorldBossRaidPlugInTest.CreateEnteredPlayerAsync(gameContext, "Hero", level: 10, isBot: false).ConfigureAwait(false);
            hero.SelectedCharacter!.CharacterClass = darkWizard;

            plugIn.ForceStart();
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            var state = plugIn.GetState(gameContext);
            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            await state.BossMonster!.ApplyDamageAsync(hero, 1000u).ConfigureAwait(false);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);

            var received = hero.Inventory!.Items.Select(i => i.Definition!)
                .Concat(hero.CurrentMap!.GetDropsInRange(hero.Position, 10).OfType<DroppedItem>().Select(d => d.Item.Definition!))
                .Select(d => (d.Group, d.Number))
                .ToList();
            var expected = CustomItemNumbers.AllCustomItems
                .Where(k => k.Number is CustomItemNumbers.DarkWizardArmorNumber or CustomItemNumbers.DarkWizardWingNumber or CustomItemNumbers.PetNumber)
                .ToList();
            Assert.That(expected, Has.Count.EqualTo(7));
            Assert.That(received, Is.EquivalentTo(expected));
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// A reward for a player with a full inventory is dropped at the player's feet, owned by the player,
    /// as detached temporary item.
    /// </summary>
    /// <returns>The async task.</returns>
    [Test]
    public async ValueTask FullInventoryDropsRewardWithOwner()
    {
        await RunRaidAsync(fillInventory: true, killBoss: true, (hero, definition) =>
        {
            var drops = hero.CurrentMap!.GetDropsInRange(hero.Position, 10).OfType<DroppedItem>().ToList();
            Assert.That(drops, Has.Count.EqualTo(1));
            Assert.That(drops[0].Item, Is.TypeOf<TemporaryItem>());
            Assert.That(drops[0].Item.Definition, Is.SameAs(definition));
            Assert.That(drops[0].IsPlayerAnOwner(hero), Is.True);
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// A reward for a player with free space lands in the inventory.
    /// </summary>
    /// <returns>The async task.</returns>
    [Test]
    public async ValueTask FreeSpaceAddsRewardToInventory()
    {
        await RunRaidAsync(fillInventory: false, killBoss: true, (hero, definition) =>
        {
            Assert.That(hero.Inventory!.Items.Count(i => i.Definition == definition), Is.EqualTo(1));
            Assert.That(hero.CurrentMap!.GetDropsInRange(hero.Position, 10).OfType<DroppedItem>(), Is.Empty);
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// An escaped boss gives no item rewards.
    /// </summary>
    /// <returns>The async task.</returns>
    [Test]
    public async ValueTask EscapedBossGivesNoItem()
    {
        await RunRaidAsync(fillInventory: false, killBoss: false, (hero, definition) =>
        {
            Assert.That(hero.Inventory!.Items.Any(i => i.Definition == definition), Is.False);
            Assert.That(hero.CurrentMap!.GetDropsInRange(hero.Position, 10).OfType<DroppedItem>(), Is.Empty);
        }).ConfigureAwait(false);
    }

    private static async ValueTask RunRaidAsync(bool fillInventory, bool killBoss, Action<Player, ItemDefinition> assert)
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
            var heroClass = new BasicCharacterClass { Id = Guid.NewGuid(), Number = 4 };
            hero.SelectedCharacter!.CharacterClass = heroClass;
            rewardDefinition.QualifiedCharacters.Add(heroClass);
            while (fillInventory
                   && await hero.Inventory!.AddItemAsync(new Item { Definition = filler, Durability = 1 }).ConfigureAwait(false))
            {
            }

            plugIn.ForceStart();
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            var state = plugIn.GetState(gameContext);
            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            await state.BossMonster!.ApplyDamageAsync(hero, killBoss ? 1000u : 10u).ConfigureAwait(false);
            if (!killBoss)
            {
                state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            }

            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            assert(hero, rewardDefinition);
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static WorldBossDefinition GetKundun()
        => WorldBossRaidConfiguration.CreateDefault().Bosses.Single(b => b.BossName == "Kundun");
}
