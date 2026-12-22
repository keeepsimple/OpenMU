// <copyright file="CustomItemsDkTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.CustomItems;
using MUnique.OpenMU.Persistence.Initialization.Updates;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Items;
using MUnique.OpenMU.Persistence.InMemory;

/// <summary>
/// Tests the data of the custom Dragon Knight items.
/// </summary>
[TestFixture]
internal class CustomItemsDkTest
{
    private static readonly byte[] ArmorGroups = [7, 8, 9, 10, 11];

    /// <summary>
    /// Tests that all seven custom items exist and don't drop from monsters.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task CreatesSevenCustomItemsAsync()
    {
        var (context, configuration) = await CreateConfigurationAsync().ConfigureAwait(false);
        using var _ = context;

        foreach (var group in ArmorGroups)
        {
            Assert.That(Find(configuration, group, CustomItemNumbers.ArmorNumber), Is.Not.Null, $"group {group}");
        }

        Assert.That(Find(configuration, 12, CustomItemNumbers.WingNumber), Is.Not.Null);
        Assert.That(Find(configuration, 13, CustomItemNumbers.PetNumber), Is.Not.Null);
        Assert.That(configuration.Items.Where(CustomItemNumbers.IsCustom).ToList(), Has.Count.EqualTo(7));
        Assert.That(configuration.Items.Where(CustomItemNumbers.IsCustom), Has.All.Matches<ItemDefinition>(i => !i.DropsFromMonsters && i.Name.ValueInNeutralLanguage.Contains("Celestial", StringComparison.Ordinal)));
    }

    /// <summary>
    /// Tests that the armor is 20 % stronger than the one of the Dragon Knight.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ArmorIsTwentyPercentStrongerThanDragonKnightAsync()
    {
        var (context, configuration) = await CreateConfigurationAsync().ConfigureAwait(false);
        using var _ = context;

        foreach (var group in ArmorGroups)
        {
            var source = Find(configuration, group, 29)!;
            var custom = Find(configuration, group, CustomItemNumbers.ArmorNumber)!;
            Assert.That(BaseValue(custom, Stats.DefenseBase), Is.EqualTo(MathF.Round(BaseValue(source, Stats.DefenseBase) * 1.2f)), $"group {group}");
            Assert.That(
                custom.Requirements.Select(r => (r.Attribute, r.MinimumValue)),
                Is.EquivalentTo(source.Requirements.Select(r => (r.Attribute, r.MinimumValue))));
            AssertKnightsOnly(custom);
        }
    }

    /// <summary>
    /// Tests that the wing is 20 % stronger than the Wing of Storm.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task WingIsTwentyPercentStrongerThanWingOfStormAsync()
    {
        var (context, configuration) = await CreateConfigurationAsync().ConfigureAwait(false);
        using var _ = context;
        var source = Find(configuration, 12, 36)!;
        var wing = Find(configuration, 12, CustomItemNumbers.WingNumber)!;

        Assert.That(BaseValue(wing, Stats.DefenseBase), Is.EqualTo(72f));
        Assert.That(BaseValue(wing, Stats.AttackDamageIncrease), Is.EqualTo(1.47f).Within(0.0001f));
        Assert.That(BaseValue(wing, Stats.DamageReceiveDecrement), Is.EqualTo(0.53f).Within(0.0001f));
        Assert.That(wing.MaximumItemLevel, Is.EqualTo(15));
        Assert.That(wing.PossibleItemOptions, Is.EquivalentTo(source.PossibleItemOptions));
        Assert.That(wing.QualifiedCharacters.Select(c => c.Name.ValueInNeutralLanguage).ToList(), Is.EqualTo(new[] { "Blade Master" }));
    }

    /// <summary>
    /// Tests that the pet combines the bonuses of Demon and Spirit of Guardian.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task PetCombinesDemonAndSpiritBonusesAsync()
    {
        var (context, configuration) = await CreateConfigurationAsync().ConfigureAwait(false);
        using var _ = context;
        var pet = Find(configuration, 13, CustomItemNumbers.PetNumber)!;

        AttributeDefinition[] damage = [Stats.MinimumPhysBaseDmg, Stats.MaximumPhysBaseDmg, Stats.MinimumWizBaseDmg, Stats.MaximumWizBaseDmg, Stats.MinimumCurseBaseDmg, Stats.MaximumCurseBaseDmg];
        foreach (var attribute in damage)
        {
            Assert.That(BaseValue(pet, attribute), Is.EqualTo(1.46f).Within(0.0001f));
            Assert.That(PowerUp(pet, attribute).AggregateType, Is.EqualTo(AggregateType.Multiplicate));
        }

        Assert.That(BaseValue(pet, Stats.AttackSpeedAny), Is.EqualTo(12f));
        Assert.That(BaseValue(pet, Stats.DamageReceiveDecrement), Is.EqualTo(0.655f).Within(0.0001f));
        Assert.That(PowerUp(pet, Stats.DamageReceiveDecrement).AggregateType, Is.EqualTo(AggregateType.Multiplicate));
        Assert.That(BaseValue(pet, Stats.MaximumHealth), Is.EqualTo(58f));
        Assert.That(pet.QualifiedCharacters, Has.Count.EqualTo(configuration.CharacterClasses.Count));
    }

    /// <summary>
    /// Tests that initializing (or updating) twice doesn't create duplicates.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ApplyTwiceCreatesNoDuplicatesAsync()
    {
        var (context, configuration) = await CreateConfigurationAsync().ConfigureAwait(false);
        using var _ = context;

        new CustomItemsDk(context, configuration).Initialize();
        await new AddCustomItemsDkUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false);

        Assert.That(configuration.Items.Where(CustomItemNumbers.IsCustom).GroupBy(i => (i.Group, i.Number)), Has.All.Matches<IGrouping<(byte, short), ItemDefinition>>(g => g.Count() == 1));
        Assert.That(configuration.Items.Count(CustomItemNumbers.IsCustom), Is.EqualTo(7));
    }

    /// <summary>
    /// Tests that the update adds the items to a database which was created without them.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task UpdateAddsItemsToExistingDatabaseAsync()
    {
        var (context, configuration) = await CreateConfigurationAsync().ConfigureAwait(false);
        using var _ = context;
        configuration.Items.Where(CustomItemNumbers.IsCustom).ToList().ForEach(i => configuration.Items.Remove(i));

        await new AddCustomItemsDkUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false);

        Assert.That(configuration.Items.Count(CustomItemNumbers.IsCustom), Is.EqualTo(7));
    }

    /// <summary>
    /// Tests that items added through the update path carry the stat profile of their source (pet: the Demon's).
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task UpdatedItemsHaveStatProfilesAsync()
    {
        var (context, configuration) = await CreateConfigurationAsync().ConfigureAwait(false);
        using var _ = context;
        configuration.Items.Where(CustomItemNumbers.IsCustom).ToList().ForEach(i => configuration.Items.Remove(i));

        await new AddCustomItemsDkUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false);

        var demonProfile = Find(configuration, 13, 64)!.StatProfile;
        Assert.That(demonProfile, Is.Not.Null);
        Assert.That(Find(configuration, 13, CustomItemNumbers.PetNumber)!.StatProfile, Is.SameAs(demonProfile));
        Assert.That(Find(configuration, 12, CustomItemNumbers.WingNumber)!.StatProfile, Is.SameAs(Find(configuration, 12, 36)!.StatProfile).And.Not.Null);
        foreach (var group in ArmorGroups)
        {
            Assert.That(Find(configuration, group, CustomItemNumbers.ArmorNumber)!.StatProfile, Is.SameAs(Find(configuration, group, 29)!.StatProfile).And.Not.Null, $"group {group}");
        }
    }

    /// <summary>
    /// Tests that the custom items don't share owned objects with their source items.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task CustomItemsShareNoOwnedObjectsWithSourcesAsync()
    {
        var (context, configuration) = await CreateConfigurationAsync().ConfigureAwait(false);
        using var _ = context;
        var pairs = ArmorGroups.Select(g => (Find(configuration, g, 29)!, Find(configuration, g, CustomItemNumbers.ArmorNumber)!))
            .Append((Find(configuration, 12, 36)!, Find(configuration, 12, CustomItemNumbers.WingNumber)!));

        foreach (var (source, custom) in pairs)
        {
            Assert.That(custom.GetId(), Is.Not.EqualTo(source.GetId()));
            Assert.That(custom.BasePowerUpAttributes.Select(p => p.GetId()).Intersect(source.BasePowerUpAttributes.Select(p => p.GetId())), Is.Empty);
            Assert.That(custom.Requirements.Select(p => p.GetId()).Intersect(source.Requirements.Select(p => p.GetId())), Is.Empty);
            Assert.That(custom.BasePowerUpAttributes.Any(p => source.BasePowerUpAttributes.Contains(p)), Is.False);

            var before = source.BasePowerUpAttributes.Select(p => p.BaseValue).ToList();
            custom.BasePowerUpAttributes.ToList().ForEach(p => p.BaseValue += 1000);
            Assert.That(source.BasePowerUpAttributes.Select(p => p.BaseValue), Is.EqualTo(before));
        }
    }

    /// <summary>
    /// Tests that only the custom items are recognized as custom.
    /// </summary>
    [Test]
    public void CustomItemNumbersRecognisesOnlyCustom()
    {
        foreach (var group in ArmorGroups)
        {
            foreach (var number in new short[] { 77, 80, 90 })
            {
                Assert.That(CustomItemNumbers.IsCustom(new ItemDefinition { Group = group, Number = number }), Is.True, $"{group}/{number}");
            }

            foreach (var number in new short[] { 29, 76, 91, 100 })
            {
                Assert.That(CustomItemNumbers.IsCustom(new ItemDefinition { Group = group, Number = number }), Is.False, $"{group}/{number}");
            }
        }

        Assert.That(CustomItemNumbers.ArmorNumber, Is.EqualTo(80));
        Assert.That(CustomItemNumbers.WingNumber, Is.EqualTo(247));
        Assert.That(CustomItemNumbers.PetNumber, Is.EqualTo(200));
        foreach (var number in new short[] { 243, 247, 250 })
        {
            Assert.That(CustomItemNumbers.IsCustom(new ItemDefinition { Group = 12, Number = number }), Is.True);
            Assert.That(CustomItemNumbers.IsCustomWing(new ItemDefinition { Group = 12, Number = number }), Is.True);
            Assert.That(CustomItemNumbers.IsCustomPet(new ItemDefinition { Group = 12, Number = number }), Is.False);
        }

        foreach (var number in new short[] { 191, 200, 209 })
        {
            Assert.That(CustomItemNumbers.IsCustom(new ItemDefinition { Group = 13, Number = number }), Is.True);
            Assert.That(CustomItemNumbers.IsCustomPet(new ItemDefinition { Group = 13, Number = number }), Is.True);
            Assert.That(CustomItemNumbers.IsCustomWing(new ItemDefinition { Group = 13, Number = number }), Is.False);
        }

        Assert.That(CustomItemNumbers.IsCustom(new ItemDefinition { Group = 12, Number = 200 }), Is.False);
        Assert.That(CustomItemNumbers.IsCustom(new ItemDefinition { Group = 12, Number = 36 }), Is.False);
        Assert.That(CustomItemNumbers.IsCustom(new ItemDefinition { Group = 12, Number = 251 }), Is.False);
        Assert.That(CustomItemNumbers.IsCustom(new ItemDefinition { Group = 13, Number = 190 }), Is.False);
        Assert.That(CustomItemNumbers.IsCustom(new ItemDefinition { Group = 13, Number = 210 }), Is.False);
        Assert.That(CustomItemNumbers.IsCustom(new ItemDefinition { Group = 13, Number = 64 }), Is.False);
        Assert.That(CustomItemNumbers.IsCustom(null), Is.False);
    }

    private static ItemDefinition? Find(GameConfiguration configuration, byte group, short number)
        => configuration.Items.FirstOrDefault(i => i.Group == group && i.Number == number);

    private static ItemBasePowerUpDefinition PowerUp(ItemDefinition item, AttributeDefinition attribute)
        => item.BasePowerUpAttributes.Single(p => p.TargetAttribute?.Id == attribute.Id);

    private static float BaseValue(ItemDefinition item, AttributeDefinition attribute) => PowerUp(item, attribute).BaseValue;

    private static void AssertKnightsOnly(ItemDefinition item)
    {
        Assert.That(item.QualifiedCharacters, Is.Not.Empty);
        Assert.That(item.QualifiedCharacters, Has.All.Matches<CharacterClass>(c => c.Name.ValueInNeutralLanguage is "Dark Knight" or "Blade Knight" or "Blade Master"));
    }

    private static async Task<(IContext Context, GameConfiguration Configuration)> CreateConfigurationAsync()
    {
        var provider = new InMemoryPersistenceContextProvider();
        await new VersionSeasonSix.DataInitialization(provider, new NullLoggerFactory()).CreateInitialDataAsync(1, true).ConfigureAwait(false);
        var context = provider.CreateNewContext();
        return (context, (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).First());
    }
}
