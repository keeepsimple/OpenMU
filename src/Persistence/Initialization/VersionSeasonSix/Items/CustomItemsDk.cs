// <copyright file="CustomItemsDk.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Items;

using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.CustomItems;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence.Initialization.CharacterClasses;

/// <summary>
/// Initializer for the custom Dragon Knight items (armor set, 4th wing and pet).
/// It's safe to call it multiple times, as it skips items which already exist.
/// </summary>
internal class CustomItemsDk : InitializerBase
{
    private const byte DragonKnightNumber = 29;
    private const byte WingOfStormNumber = 36;
    private const float Scale = 1.2f;

    /// <summary>
    /// Initializes a new instance of the <see cref="CustomItemsDk"/> class.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    public CustomItemsDk(IContext context, GameConfiguration gameConfiguration)
        : base(context, gameConfiguration)
    {
    }

    /// <inheritdoc />
    public override void Initialize()
    {
        this.CreateArmor(7, LocalizedString.FromResource(() => ItemNames.CelestialDragonHelm));
        this.CreateArmor(8, LocalizedString.FromResource(() => ItemNames.CelestialDragonArmor));
        this.CreateArmor(9, LocalizedString.FromResource(() => ItemNames.CelestialDragonPants));
        this.CreateArmor(10, LocalizedString.FromResource(() => ItemNames.CelestialDragonGloves));
        this.CreateArmor(11, LocalizedString.FromResource(() => ItemNames.CelestialDragonBoots));
        this.CreateWing();
        this.CreatePet();
    }

    private void CreateArmor(byte group, LocalizedString name)
    {
        if (this.Exists(group, CustomItemNumbers.ArmorNumber)
            || this.Find(group, DragonKnightNumber) is not { } source)
        {
            return;
        }

        var armor = this.Clone(source, CustomItemNumbers.ArmorNumber, name);
        ScaleBaseValue(armor, Stats.DefenseBase, round: true);
    }

    private void CreateWing()
    {
        if (this.Exists(12, CustomItemNumbers.WingNumber)
            || this.Find(12, WingOfStormNumber) is not { } source)
        {
            return;
        }

        // Like the Wing of Storm, the client only lets the 3rd class wear it.
        var wing = this.Clone(source, CustomItemNumbers.WingNumber, LocalizedString.FromResource(() => ItemNames.WingOfCelestialDragon), CharacterClasses.BladeMaster);
        ScaleBaseValue(wing, Stats.DefenseBase, round: true);

        // Multiplicative values: the bonus (above 1) grows, the received damage (below 1) shrinks; rounded to the percent: 1.39 -> 1.47, 0.61 -> 0.53.
        var increase = PowerUpOf(wing, Stats.AttackDamageIncrease);
        increase.BaseValue = MathF.Round(1f + ((increase.BaseValue - 1f) * Scale), 2);
        var decrement = PowerUpOf(wing, Stats.DamageReceiveDecrement);
        decrement.BaseValue = MathF.Round(1f - ((1f - decrement.BaseValue) * Scale), 2);
    }

    private void CreatePet()
    {
        if (this.Exists(13, CustomItemNumbers.PetNumber))
        {
            return;
        }

        // The pet is a combination of the Demon and the Spirit of Guardian.
        new Pets(this.Context, this.GameConfiguration).CreatePet(
            (byte)CustomItemNumbers.PetNumber,
            0,
            1,
            1,
            LocalizedString.FromResource(() => ItemNames.CelestialSpirit),
            1,
            false,
            true,
            (Stats.MinimumPhysBaseDmg, 1.46f, AggregateType.Multiplicate),
            (Stats.MaximumPhysBaseDmg, 1.46f, AggregateType.Multiplicate),
            (Stats.MinimumWizBaseDmg, 1.46f, AggregateType.Multiplicate),
            (Stats.MaximumWizBaseDmg, 1.46f, AggregateType.Multiplicate),
            (Stats.MinimumCurseBaseDmg, 1.46f, AggregateType.Multiplicate),
            (Stats.MaximumCurseBaseDmg, 1.46f, AggregateType.Multiplicate),
            (Stats.AttackSpeedAny, 12f, AggregateType.AddRaw),
            (Stats.DamageReceiveDecrement, 0.655f, AggregateType.Multiplicate),
            (Stats.MaximumHealth, 58f, AggregateType.AddRaw));

        // Databases which get the pet through the update don't run ItemStatProfiles.Apply afterwards.
        if (this.Find(13, CustomItemNumbers.PetNumber) is { } pet)
        {
            pet.StatProfile ??= this.Find(13, 64)?.StatProfile;
        }
    }

    private static void ScaleBaseValue(ItemDefinition item, AttributeDefinition attribute, bool round)
    {
        var powerUp = PowerUpOf(item, attribute);
        powerUp.BaseValue = round ? MathF.Round(powerUp.BaseValue * Scale) : powerUp.BaseValue * Scale;
    }

    private static ItemBasePowerUpDefinition PowerUpOf(ItemDefinition item, AttributeDefinition attribute)
        => item.BasePowerUpAttributes.Single(p => p.TargetAttribute?.Id == attribute.Id);

    private ItemDefinition? Find(byte group, short number)
        => this.GameConfiguration.Items.FirstOrDefault(i => i.Group == group && i.Number == number);

    private bool Exists(byte group, short number) => this.Find(group, number) is not null;

    /// <summary>
    /// Creates a copy of the source item for knights, which doesn't drop from monsters.
    /// The owned objects (power-ups, requirements) are created anew, so that they're not shared with the source.
    /// </summary>
    private ItemDefinition Clone(ItemDefinition source, short number, LocalizedString name, CharacterClasses qualifiedClasses = CharacterClasses.AllKnights)
    {
        var item = this.Context.CreateNew<ItemDefinition>();
        item.AssignValuesOf(source, this.GameConfiguration);
        item.Group = source.Group;
        item.Number = number;
        item.SetGuid(item.Group, number);
        item.Name = name;
        item.DropsFromMonsters = false;
        this.GameConfiguration.Items.Add(item);

        item.DropItems.Clear();
        item.BasePowerUpAttributes.Clear();
        foreach (var sourcePowerUp in source.BasePowerUpAttributes)
        {
            var powerUp = this.Context.CreateNew<ItemBasePowerUpDefinition>();
            powerUp.TargetAttribute = sourcePowerUp.TargetAttribute;
            powerUp.BaseValue = sourcePowerUp.BaseValue;
            powerUp.AggregateType = sourcePowerUp.AggregateType;
            powerUp.BonusPerLevelTable = sourcePowerUp.BonusPerLevelTable;
            item.BasePowerUpAttributes.Add(powerUp);
        }

        item.Requirements.Clear();
        foreach (var sourceRequirement in source.Requirements)
        {
            var requirement = this.Context.CreateNew<AttributeRequirement>();
            requirement.Attribute = sourceRequirement.Attribute;
            requirement.MinimumValue = sourceRequirement.MinimumValue;
            requirement.MinimumItemLevel = sourceRequirement.MinimumItemLevel;
            item.Requirements.Add(requirement);
        }

        item.QualifiedCharacters.Clear();
        foreach (var characterClass in this.GameConfiguration.DetermineCharacterClasses(qualifiedClasses))
        {
            item.QualifiedCharacters.Add(characterClass);
        }

        return item;
    }
}
