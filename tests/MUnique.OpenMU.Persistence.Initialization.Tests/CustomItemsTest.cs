// <copyright file="CustomItemsTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.CustomItems;
using MUnique.OpenMU.Persistence.Initialization.Items;
using MUnique.OpenMU.Persistence.Initialization.Updates;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Items;
using MUnique.OpenMU.Persistence.InMemory;

/// <summary>
/// Tests the data of the custom items of all classes.
/// </summary>
[TestFixture]
internal class CustomItemsTest
{
    private static readonly byte[] ArmorGroups = [7, 8, 9, 10, 11];

    // (source armor number, custom armor number) per class; the Magic Gladiator has no helm, the Rage Fighter no gloves.
    private static readonly (short Source, short Custom)[] ArmorSets = [(29, 80), (30, 81), (31, 82), (32, 83), (33, 84), (43, 85), (73, 86)];

    private static readonly (short Source, short Custom)[] Wings = [(36, 247), (37, 243), (38, 244), (39, 245), (40, 246), (43, 248), (50, 249)];

    private static readonly (byte Group, short Number, string Name)[] ExpectedNames =
    [
        (7, 81, "Celestial Arcane Helm"), (9, 81, "Celestial Arcane Pants"), (10, 81, "Celestial Arcane Gloves"), (11, 81, "Celestial Arcane Boots"), (12, 243, "Wing of Celestial Arcane"),
        (7, 82, "Celestial Sylph Helm"), (8, 82, "Celestial Sylph Armor"), (11, 82, "Celestial Sylph Boots"), (12, 244, "Wing of Celestial Sylph"),
        (8, 83, "Celestial Magma Armor"), (10, 83, "Celestial Magma Gloves"), (12, 245, "Wing of Celestial Magma"),
        (8, 84, "Celestial Sovereign Armor"), (11, 84, "Celestial Sovereign Boots"),
        (7, 85, "Celestial Aura Helm"), (10, 85, "Celestial Aura Gloves"), (12, 248, "Wing of Celestial Aura"),
        (7, 86, "Celestial Phoenix Helm"), (9, 86, "Celestial Phoenix Pants"), (11, 86, "Celestial Phoenix Boots"), (12, 249, "Cape of Celestial Phoenix"),
    ];

    /// <summary>
    /// Tests that all 44 custom items exist with the names of the specification and don't drop from monsters.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task CreatesAllCustomItemsAsync()
    {
        var (context, configuration) = await CreateConfigurationAsync().ConfigureAwait(false);
        using var _ = context;

        var custom = configuration.Items.Where(CustomItemNumbers.IsCustom).ToList();
        Assert.That(custom, Has.Count.EqualTo(44));
        Assert.That(custom.Select(i => (i.Group, i.Number)), Is.EquivalentTo(CustomItemNumbers.AllCustomItems));
        Assert.That(CustomItemNumbers.AllCustomItems, Has.Count.EqualTo(44));
        Assert.That(custom, Has.All.Matches<ItemDefinition>(i => !i.DropsFromMonsters));
        Assert.That(custom.Where(i => !CustomItemNumbers.IsCustomEarring(i.Group, i.Number)), Has.All.Matches<ItemDefinition>(i => i.Name.ValueInNeutralLanguage.Contains("Celestial", StringComparison.Ordinal)));
        Assert.That(Find(configuration, 7, 83), Is.Null, "Magic Gladiator has no helm");
        Assert.That(Find(configuration, 10, 86), Is.Null, "Rage Fighter has no gloves");
        Assert.That(Find(configuration, 8, 81)!.Name.ValueInNeutralLanguage, Is.EqualTo("Celestial Arcane Armor"));
        Assert.That(Find(configuration, 7, 84)!.Name.ValueInNeutralLanguage, Is.EqualTo("Celestial Sovereign Mask"));
        Assert.That(Find(configuration, 12, 246)!.Name.ValueInNeutralLanguage, Is.EqualTo("Cape of Celestial Sovereign"));

        foreach (var (group, number, name) in ExpectedNames)
        {
            Assert.That(Find(configuration, group, number)?.Name.ValueInNeutralLanguage, Is.EqualTo(name), $"{group}/{number}");
        }
    }

    /// <summary>
    /// Tests that the custom armor is 20 % stronger than the source armor, for the pieces of every class.
    /// </summary>
    /// <param name="group">The item group.</param>
    /// <param name="source">The number of the source item.</param>
    /// <param name="custom">The number of the custom item.</param>
    /// <returns>The task.</returns>
    [TestCaseSource(nameof(ArmorPairs))]
    public async Task CustomArmorIsTwentyPercentStrongerAsync(byte group, short source, short custom)
    {
        var (context, configuration) = await CreateConfigurationAsync().ConfigureAwait(false);
        using var _ = context;
        var sourceItem = Find(configuration, group, source)!;
        var customItem = Find(configuration, group, custom)!;

        Assert.That(BaseValue(customItem, Stats.DefenseBase), Is.EqualTo(MathF.Round(BaseValue(sourceItem, Stats.DefenseBase) * 1.2f)));
        Assert.That(
            customItem.Requirements.Select(r => (r.Attribute, r.MinimumValue)),
            Is.EquivalentTo(sourceItem.Requirements.Select(r => (r.Attribute, r.MinimumValue))));
        Assert.That(customItem.QualifiedCharacters, Is.EquivalentTo(sourceItem.QualifiedCharacters));
        Assert.That(customItem.QualifiedCharacters, Is.Not.Empty);
    }

    /// <summary>
    /// Tests that every custom wing is 20 % stronger than its source wing or cape, with the same classes and options.
    /// </summary>
    /// <param name="source">The number of the source wing.</param>
    /// <param name="custom">The number of the custom wing.</param>
    /// <returns>The task.</returns>
    [TestCaseSource(nameof(WingPairs))]
    public async Task CustomWingsAreTwentyPercentStrongerAsync(short source, short custom)
    {
        var (context, configuration) = await CreateConfigurationAsync().ConfigureAwait(false);
        using var _ = context;
        var sourceItem = Find(configuration, 12, source)!;
        var wing = Find(configuration, 12, custom)!;

        Assert.That(wing.BasePowerUpAttributes.Select(p => p.TargetAttribute?.Id), Is.EquivalentTo(sourceItem.BasePowerUpAttributes.Select(p => p.TargetAttribute?.Id)));
        foreach (var sourcePowerUp in sourceItem.BasePowerUpAttributes)
        {
            var attribute = sourcePowerUp.TargetAttribute!;
            var expected = attribute.Id == Stats.DefenseBase.Id ? MathF.Round(sourcePowerUp.BaseValue * 1.2f)
                : attribute.Id == Stats.AttackDamageIncrease.Id ? MathF.Round(1f + ((sourcePowerUp.BaseValue - 1f) * 1.2f), 2)
                : attribute.Id == Stats.DamageReceiveDecrement.Id ? MathF.Round(1f - ((1f - sourcePowerUp.BaseValue) * 1.2f), 2)
                : sourcePowerUp.BaseValue;
            Assert.That(BaseValue(wing, attribute), Is.EqualTo(expected).Within(0.0001f), attribute.Designation);
        }

        Assert.That(BaseValue(wing, Stats.DefenseBase), Is.GreaterThan(BaseValue(sourceItem, Stats.DefenseBase)));
        Assert.That(wing.MaximumItemLevel, Is.EqualTo(sourceItem.MaximumItemLevel));
        Assert.That(wing.PossibleItemOptions, Is.EquivalentTo(sourceItem.PossibleItemOptions));
        Assert.That(wing.QualifiedCharacters, Is.EquivalentTo(sourceItem.QualifiedCharacters));
        Assert.That(wing.QualifiedCharacters, Is.Not.Empty);
    }

    /// <summary>
    /// Tests that all custom wings get the profile of their source, on a new database and after the updates.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task AllCustomWingsHaveThirdWingProfileAsync()
    {
        var (context, configuration) = await CreateConfigurationAsync().ConfigureAwait(false);
        using var _ = context;
        AssertWingProfiles(configuration);

        configuration.Items.Where(CustomItemNumbers.IsCustom).ToList().ForEach(i => configuration.Items.Remove(i));
        await new AddCustomItemsDkUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false);
        await new AddCustomItemsAllClassesUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false);
        AssertWingProfiles(configuration);
    }

    /// <summary>
    /// Tests that the batch 2 update adds only the 34 new items to a configuration with batch 1, and can be applied twice.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task Batch2UpdateAddsOnlyNewItemsAndIsIdempotentAsync()
    {
        var (context, configuration) = await CreateConfigurationAsync().ConfigureAwait(false);
        using var _ = context;
        var batch1 = configuration.Items.Where(CustomItemNumbers.IsCustom).Where(i => i.Name.ValueInNeutralLanguage.Contains("Dragon", StringComparison.Ordinal) || i.Number is CustomItemNumbers.PetNumber).ToList();
        configuration.Items.Where(CustomItemNumbers.IsCustom).Except(batch1).ToList().ForEach(i => configuration.Items.Remove(i));
        Assert.That(configuration.Items.Count(CustomItemNumbers.IsCustom), Is.EqualTo(7));
        var batch1Ids = batch1.Select(i => i.GetId()).ToList();

        await new AddCustomItemsAllClassesUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false);
        await new AddCustomItemsAllClassesUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false);

        Assert.That(configuration.Items.Count(CustomItemNumbers.IsCustom), Is.EqualTo(41));
        Assert.That(configuration.Items.Where(CustomItemNumbers.IsCustom).GroupBy(i => (i.Group, i.Number)), Has.All.Matches<IGrouping<(byte, short), ItemDefinition>>(g => g.Count() == 1));
        Assert.That(configuration.Items.Where(CustomItemNumbers.IsCustom).Select(i => i.GetId()).Intersect(batch1Ids), Is.EquivalentTo(batch1Ids));
        Assert.That(new AddCustomItemsAllClassesUpdatePlugIn().DependsOn.Select(d => d.Key), Is.EquivalentTo(new[] { typeof(AddCustomItemsDkUpdatePlugIn).GUID }));
        Assert.That(new AddCustomItemsAllClassesUpdatePlugIn().IsMandatory, Is.False);
        Assert.That(new AddCustomItemsAllClassesUpdatePlugIn().CreatedAt, Is.EqualTo(new DateTime(2026, 12, 22, 18, 0, 0, DateTimeKind.Utc)));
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

        new CustomItems(context, configuration).Initialize();
        await new AddCustomItemsDkUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false);

        await new AddCustomItemsAllClassesUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false);

        Assert.That(configuration.Items.Where(CustomItemNumbers.IsCustom).GroupBy(i => (i.Group, i.Number)), Has.All.Matches<IGrouping<(byte, short), ItemDefinition>>(g => g.Count() == 1));
        Assert.That(configuration.Items.Count(CustomItemNumbers.IsCustom), Is.EqualTo(44));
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
    /// Tests that the lists of custom item keys are consistent with the recognition of custom items.
    /// </summary>
    [Test]
    public void CustomItemKeysAreConsistent()
    {
        var all = CustomItemNumbers.AllCustomItems;
        Assert.That(all, Has.Count.EqualTo(44));
        Assert.That(all, Is.Unique);
        Assert.That(all, Is.SupersetOf(CustomItemNumbers.ArmorItems).And.SupersetOf(CustomItemNumbers.WingItems));
        Assert.That(CustomItemNumbers.ArmorItems, Has.Count.EqualTo(33));
        Assert.That(CustomItemNumbers.WingItems, Is.EquivalentTo(Wings.Select(w => ((byte)12, w.Custom))));
        Assert.That(all, Does.Contain(((byte)13, CustomItemNumbers.PetNumber)));
        Assert.That(all, Does.Not.Contain(((byte)7, (short)83)).And.Not.Contain(((byte)10, (short)86)));
        Assert.That(all.Select(k => CustomItemNumbers.IsCustom(new ItemDefinition { Group = k.Group, Number = k.Number })), Has.All.True);
        Assert.That(CustomItemNumbers.ArmorItems.Select(k => k.Number).Distinct(), Is.EquivalentTo(ArmorSets.Select(s => s.Custom)));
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

    private static IEnumerable<TestCaseData> ArmorPairs()
        => ArmorSets.SelectMany(set => ArmorGroups
            .Where(group => !(group == 7 && set.Custom == 83) && !(group == 10 && set.Custom == 86))
            .Select(group => new TestCaseData(group, set.Source, set.Custom).SetName($"CustomArmorIsTwentyPercentStronger({group},{set.Source},{set.Custom})")));

    private static IEnumerable<TestCaseData> WingPairs()
        => Wings.Select(w => new TestCaseData(w.Source, w.Custom).SetName($"CustomWingsAreTwentyPercentStronger({w.Source},{w.Custom})"));

    private static void AssertWingProfiles(GameConfiguration configuration)
    {
        foreach (var (source, custom) in Wings)
        {
            var profile = Find(configuration, 12, custom)!.StatProfile;
            Assert.That(profile, Is.Not.Null, $"12/{custom}");
            Assert.That(profile, Is.SameAs(Find(configuration, 12, source)!.StatProfile), $"12/{custom}");
            Assert.That(profile!.Name, Is.EqualTo(BuiltInItemStatProfiles.ThirdTierWing), $"12/{custom}");
        }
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
