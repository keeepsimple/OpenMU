// <copyright file="EarringsTest.cs" company="MUnique">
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
using MUnique.OpenMU.Persistence.InMemory;

/// <summary>
/// Tests the data of the earring slot type and the custom earrings.
/// </summary>
[TestFixture]
internal class EarringsTest
{
    private static readonly AttributeDefinition[] Damage =
    [
        Stats.MinimumPhysBaseDmg, Stats.MaximumPhysBaseDmg, Stats.MinimumWizBaseDmg, Stats.MaximumWizBaseDmg, Stats.MinimumCurseBaseDmg, Stats.MaximumCurseBaseDmg,
    ];

    /// <summary>
    /// Tests that a new database has the three earrings with the data of the specification.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task CreatesEarringsAsync()
    {
        var (context, configuration) = await CreateConfigurationAsync().ConfigureAwait(false);
        using var _ = context;

        Assert.That(CustomItemNumbers.EarringNumbers, Is.EqualTo(new[] { ((byte)13, (short)191), ((byte)13, (short)192), ((byte)13, (short)193) }));
        Assert.That(CustomItemNumbers.AllCustomItems, Is.SupersetOf(CustomItemNumbers.EarringNumbers));
        Assert.That(CustomItemNumbers.IsCustomEarring(13, 192), Is.True);
        Assert.That(CustomItemNumbers.IsCustomEarring(13, 200), Is.False);

        var vitality = Find(configuration, 191)!;
        var fury = Find(configuration, 192)!;
        var celestial = Find(configuration, 193)!;
        Assert.That(vitality.Name.ValueInNeutralLanguage, Is.EqualTo("Earring of Vitality"));
        Assert.That(fury.Name.ValueInNeutralLanguage, Is.EqualTo("Earring of Fury"));
        Assert.That(celestial.Name.ValueInNeutralLanguage, Is.EqualTo("Celestial Earring"));

        var slotType = configuration.ItemSlotTypes.Single(t => t.ItemSlots.Contains(236));
        Assert.That(slotType.ItemSlots, Is.EquivalentTo(new[] { 236, 237 }));
        Assert.That(slotType.Description.ValueInNeutralLanguage, Is.EqualTo("Earring"));

        foreach (var item in new[] { vitality, fury, celestial })
        {
            Assert.That(item.Width, Is.EqualTo(1), item.Name.ValueInNeutralLanguage);
            Assert.That(item.Height, Is.EqualTo(1), item.Name.ValueInNeutralLanguage);
            Assert.That(item.DropsFromMonsters, Is.False, item.Name.ValueInNeutralLanguage);
            Assert.That(item.ItemSlot, Is.SameAs(slotType), item.Name.ValueInNeutralLanguage);
            Assert.That(item.QualifiedCharacters, Is.EquivalentTo(configuration.CharacterClasses), item.Name.ValueInNeutralLanguage);
            Assert.That(item.Requirements.Select(r => (r.Attribute, r.MinimumValue)), Is.EqualTo(new[] { (Stats.Level.GetPersistent(configuration), 150) }), "level 150 and no stat requirements");
            Assert.That(item.StatProfile, Is.Not.Null);
        }

        Assert.That(Values(vitality), Is.EquivalentTo(new[] { (Stats.MaximumHealth.Id, 300f, AggregateType.AddRaw), (Stats.MaximumMana.Id, 100f, AggregateType.AddRaw) }));
        Assert.That(Values(fury), Is.EquivalentTo(Damage.Select(a => (a.Id, 1.05f, AggregateType.Multiplicate))));
        Assert.That(Values(celestial), Is.EquivalentTo(Damage.Select(a => (a.Id, 1.03f, AggregateType.Multiplicate))
            .Concat([(Stats.MaximumHealth.Id, 200f, AggregateType.AddRaw), (Stats.DefenseFinal.Id, 1.05f, AggregateType.Multiplicate)])));
    }

    /// <summary>
    /// Tests that the update adds the earrings to a database without them, and doesn't add them twice.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task EarringsUpdateIsIdempotentAsync()
    {
        var (context, configuration) = await CreateConfigurationAsync().ConfigureAwait(false);
        using var _ = context;
        configuration.Items.Where(i => CustomItemNumbers.IsCustomEarring(i.Group, i.Number)).ToList().ForEach(i => configuration.Items.Remove(i));
        configuration.ItemSlotTypes.Where(t => t.ItemSlots.Contains(236)).ToList().ForEach(t => configuration.ItemSlotTypes.Remove(t));

        await new AddEarringsUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false);
        await new AddEarringsUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false);

        Assert.That(configuration.ItemSlotTypes.Count(t => t.ItemSlots.Contains(236)), Is.EqualTo(1));
        Assert.That(configuration.Items.Count(i => CustomItemNumbers.IsCustomEarring(i.Group, i.Number)), Is.EqualTo(3));
        var item = Find(configuration, 193)!;
        Assert.That(item.ItemSlot, Is.SameAs(configuration.ItemSlotTypes.Single(t => t.ItemSlots.Contains(236))));
        Assert.That(item.StatProfile, Is.Not.Null);
        Assert.That(new AddEarringsUpdatePlugIn().DependsOn.Select(d => d.Key), Is.EquivalentTo(new[] { typeof(AddCustomItemsAllClassesUpdatePlugIn).GUID }));
        Assert.That(new AddEarringsUpdatePlugIn().IsMandatory, Is.False);
    }

    private static IEnumerable<(Guid, float, AggregateType)> Values(ItemDefinition item)
        => item.BasePowerUpAttributes.Select(p => (p.TargetAttribute!.Id, p.BaseValue, p.AggregateType));

    private static ItemDefinition? Find(GameConfiguration configuration, short number)
        => configuration.Items.FirstOrDefault(i => i.Group == 13 && i.Number == number);

    private static async Task<(IContext Context, GameConfiguration Configuration)> CreateConfigurationAsync()
    {
        var provider = new InMemoryPersistenceContextProvider();
        await new VersionSeasonSix.DataInitialization(provider, new NullLoggerFactory()).CreateInitialDataAsync(1, true).ConfigureAwait(false);
        var context = provider.CreateNewContext();
        return (context, (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).First());
    }
}
