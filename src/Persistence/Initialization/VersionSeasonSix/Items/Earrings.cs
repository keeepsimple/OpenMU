// <copyright file="Earrings.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Items;

using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.CustomItems;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence.Initialization.Items;

/// <summary>
/// Initializer for the earring slot type and the custom earrings.
/// It's safe to call it multiple times, as it skips the slot type and the items which already exist.
/// </summary>
internal class Earrings : InitializerBase
{
    /// <summary>
    /// The level which a character needs to wear an earring.
    /// </summary>
    private const int RequiredLevel = 150;

    private const byte Durability = 50;

    private static readonly AttributeDefinition[] DamageAttributes =
    [
        Stats.MinimumPhysBaseDmg,
        Stats.MaximumPhysBaseDmg,
        Stats.MinimumWizBaseDmg,
        Stats.MaximumWizBaseDmg,
        Stats.MinimumCurseBaseDmg,
        Stats.MaximumCurseBaseDmg,
    ];

    /// <summary>
    /// Initializes a new instance of the <see cref="Earrings"/> class.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    public Earrings(IContext context, GameConfiguration gameConfiguration)
        : base(context, gameConfiguration)
    {
    }

    /// <inheritdoc />
    public override void Initialize()
    {
        var slotType = this.GetOrCreateSlotType();

        this.Create(CustomItemNumbers.EarringOfVitalityNumber, slotType, LocalizedString.FromResource(() => ItemNames.EarringOfVitality), (Stats.MaximumHealth, 300f, AggregateType.AddRaw), (Stats.MaximumMana, 100f, AggregateType.AddRaw));
        this.Create(CustomItemNumbers.EarringOfFuryNumber, slotType, LocalizedString.FromResource(() => ItemNames.EarringOfFury), Damage(1.05f));
        this.Create(CustomItemNumbers.CelestialEarringNumber, slotType, LocalizedString.FromResource(() => ItemNames.CelestialEarring), [(Stats.MaximumHealth, 200f, AggregateType.AddRaw), .. Damage(1.03f), (Stats.DefenseFinal, 1.05f, AggregateType.Multiplicate)]);
    }

    private static (AttributeDefinition, float, AggregateType)[] Damage(float multiplier)
        => DamageAttributes.Select(attribute => (attribute, multiplier, AggregateType.Multiplicate)).ToArray();

    private ItemSlotType GetOrCreateSlotType()
    {
        if (this.GameConfiguration.ItemSlotTypes.FirstOrDefault(t => t.ItemSlots.Contains(InventoryConstants.EarringLeftSlot)) is { } existing)
        {
            return existing;
        }

        var slotType = this.Context.CreateNew<ItemSlotType>();
        slotType.SetGuid(InventoryConstants.EarringLeftSlot);
        slotType.Description = LocalizedString.FromResource(() => ItemSlotNames.Earring);
        slotType.ItemSlots.Add(InventoryConstants.EarringLeftSlot);
        slotType.ItemSlots.Add(InventoryConstants.EarringRightSlot);
        this.GameConfiguration.ItemSlotTypes.Add(slotType);
        return slotType;
    }

    private void Create(short number, ItemSlotType slotType, LocalizedString name, params (AttributeDefinition Attribute, float Value, AggregateType AggregateType)[] powerUps)
    {
        if (this.GameConfiguration.Items.Any(i => i.Group == 13 && i.Number == number))
        {
            return;
        }

        var item = this.Context.CreateNew<ItemDefinition>();
        item.Group = 13;
        item.Number = number;
        item.SetGuid(item.Group, number);
        item.Name = name;
        item.ItemSlot = slotType;
        item.DropsFromMonsters = false;
        item.DropLevel = RequiredLevel;
        item.MaximumItemLevel = 0;
        item.Width = 1;
        item.Height = 1;
        item.Durability = Durability;
        this.CreateItemRequirementIfNeeded(item, Stats.Level, RequiredLevel);

        foreach (var (attribute, value, aggregateType) in powerUps)
        {
            item.BasePowerUpAttributes.Add(this.CreateItemBasePowerUpDefinition(attribute, value, aggregateType));
        }

        foreach (var characterClass in this.GameConfiguration.CharacterClasses)
        {
            item.QualifiedCharacters.Add(characterClass);
        }

        // Databases which get the earrings through the update don't run ItemStatProfiles.Apply afterwards.
        var profileName = ItemStatProfiles.GetProfileName(item);
        item.StatProfile = this.GameConfiguration.ItemStatProfiles.FirstOrDefault(p => p.Name == profileName);
        this.GameConfiguration.Items.Add(item);
    }
}
