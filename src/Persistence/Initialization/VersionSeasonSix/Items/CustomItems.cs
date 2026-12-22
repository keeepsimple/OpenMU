// <copyright file="CustomItems.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Items;

using System.Linq.Expressions;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.CustomItems;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// Initializer for the custom items of all classes: an armor set, a 4th wing (or cape) per class and the pet.
/// It's safe to call it multiple times, as it skips items which already exist.
/// </summary>
internal class CustomItems : InitializerBase
{
    private const float Scale = 1.2f;

    /// <summary>
    /// The sets of custom items per class, by the order of the armor groups 7 to 11 (helm, armor, pants, gloves, boots).
    /// Batch 1 is the Dragon Knight, batch 2 are the other classes.
    /// Magic Gladiator has no helm and Rage Fighter has no gloves, so these pieces have no name and aren't created.
    /// </summary>
    private static readonly SetDefinition[] Sets =
    [
        new(1, 29, CustomItemNumbers.ArmorNumber, 36, CustomItemNumbers.WingNumber, [() => ItemNames.CelestialDragonHelm, () => ItemNames.CelestialDragonArmor, () => ItemNames.CelestialDragonPants, () => ItemNames.CelestialDragonGloves, () => ItemNames.CelestialDragonBoots], () => ItemNames.WingOfCelestialDragon),
        new(2, 30, CustomItemNumbers.DarkWizardArmorNumber, 37, CustomItemNumbers.DarkWizardWingNumber, [() => ItemNames.CelestialArcaneHelm, () => ItemNames.CelestialArcaneArmor, () => ItemNames.CelestialArcanePants, () => ItemNames.CelestialArcaneGloves, () => ItemNames.CelestialArcaneBoots], () => ItemNames.WingOfCelestialArcane),
        new(2, 31, CustomItemNumbers.ElfArmorNumber, 38, CustomItemNumbers.ElfWingNumber, [() => ItemNames.CelestialSylphHelm, () => ItemNames.CelestialSylphArmor, () => ItemNames.CelestialSylphPants, () => ItemNames.CelestialSylphGloves, () => ItemNames.CelestialSylphBoots], () => ItemNames.WingOfCelestialSylph),
        new(2, 32, CustomItemNumbers.MagicGladiatorArmorNumber, 39, CustomItemNumbers.MagicGladiatorWingNumber, [null, () => ItemNames.CelestialMagmaArmor, () => ItemNames.CelestialMagmaPants, () => ItemNames.CelestialMagmaGloves, () => ItemNames.CelestialMagmaBoots], () => ItemNames.WingOfCelestialMagma),
        new(2, 33, CustomItemNumbers.DarkLordArmorNumber, 40, CustomItemNumbers.DarkLordWingNumber, [() => ItemNames.CelestialSovereignMask, () => ItemNames.CelestialSovereignArmor, () => ItemNames.CelestialSovereignPants, () => ItemNames.CelestialSovereignGloves, () => ItemNames.CelestialSovereignBoots], () => ItemNames.CapeOfCelestialSovereign),
        new(2, 43, CustomItemNumbers.SummonerArmorNumber, 43, CustomItemNumbers.SummonerWingNumber, [() => ItemNames.CelestialAuraHelm, () => ItemNames.CelestialAuraArmor, () => ItemNames.CelestialAuraPants, () => ItemNames.CelestialAuraGloves, () => ItemNames.CelestialAuraBoots], () => ItemNames.WingOfCelestialAura),
        new(2, 73, CustomItemNumbers.RageFighterArmorNumber, 50, CustomItemNumbers.RageFighterWingNumber, [() => ItemNames.CelestialPhoenixHelm, () => ItemNames.CelestialPhoenixArmor, () => ItemNames.CelestialPhoenixPants, null, () => ItemNames.CelestialPhoenixBoots], () => ItemNames.CapeOfCelestialPhoenix),
    ];

    /// <summary>
    /// Initializes a new instance of the <see cref="CustomItems"/> class.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    public CustomItems(IContext context, GameConfiguration gameConfiguration)
        : base(context, gameConfiguration)
    {
    }

    /// <inheritdoc />
    public override void Initialize()
    {
        this.InitializeBatch(1);
        this.InitializeBatch(2);
    }

    /// <summary>
    /// Creates the armor sets and wings of the given batch (1 = Dragon Knight, 2 = the other classes).
    /// The pet belongs to batch 1.
    /// </summary>
    /// <param name="batch">The batch.</param>
    public void InitializeBatch(int batch)
    {
        foreach (var set in Sets.Where(s => s.Batch == batch))
        {
            for (var i = 0; i < set.ArmorNames.Length; i++)
            {
                if (set.ArmorNames[i] is { } name)
                {
                    this.CreateArmor((byte)(7 + i), set, name);
                }
            }

            this.CreateWing(set);
        }

        if (batch == 1)
        {
            this.CreatePet();
        }
    }

    private static void ScaleBaseValue(ItemDefinition item, AttributeDefinition attribute, bool round)
    {
        if (PowerUpOf(item, attribute) is { } powerUp)
        {
            powerUp.BaseValue = round ? MathF.Round(powerUp.BaseValue * Scale) : powerUp.BaseValue * Scale;
        }
    }

    private static ItemBasePowerUpDefinition? PowerUpOf(ItemDefinition item, AttributeDefinition attribute)
        => item.BasePowerUpAttributes.SingleOrDefault(p => p.TargetAttribute?.Id == attribute.Id);

    private ItemDefinition? Find(byte group, short number)
        => this.GameConfiguration.Items.FirstOrDefault(i => i.Group == group && i.Number == number);

    private bool Exists(byte group, short number) => this.Find(group, number) is not null;

    /// <summary>
    /// Creates a copy of the source item, which doesn't drop from monsters and can be worn by the same classes.
    /// The owned objects (power-ups, requirements) are created anew, so that they're not shared with the source.
    /// </summary>
    private ItemDefinition Clone(ItemDefinition source, short number, LocalizedString name)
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
        foreach (var characterClass in source.QualifiedCharacters)
        {
            item.QualifiedCharacters.Add(characterClass);
        }

        return item;
    }

    private void CreateArmor(byte group, SetDefinition set, Expression<Func<string>> name)
    {
        if (this.Exists(group, set.Armor)
            || this.Find(group, set.SourceArmor) is not { } source)
        {
            return;
        }

        var armor = this.Clone(source, set.Armor, LocalizedString.FromResource(name));
        ScaleBaseValue(armor, Stats.DefenseBase, round: true);
    }

    private void CreateWing(SetDefinition set)
    {
        if (this.Exists(12, set.Wing)
            || this.Find(12, set.SourceWing) is not { } source)
        {
            return;
        }

        // Same classes as the source, e.g. only the 3rd class for the wings of the 3rd class.
        var wing = this.Clone(source, set.Wing, LocalizedString.FromResource(set.WingName));
        ScaleBaseValue(wing, Stats.DefenseBase, round: true);

        // Multiplicative values: the bonus (above 1) grows, the received damage (below 1) shrinks; rounded to the percent: 1.39 -> 1.47, 0.61 -> 0.53.
        // Only the power-ups which the source has are scaled.
        if (PowerUpOf(wing, Stats.AttackDamageIncrease) is { } increase)
        {
            increase.BaseValue = MathF.Round(1f + ((increase.BaseValue - 1f) * Scale), 2);
        }

        if (PowerUpOf(wing, Stats.DamageReceiveDecrement) is { } decrement)
        {
            decrement.BaseValue = MathF.Round(1f - ((1f - decrement.BaseValue) * Scale), 2);
        }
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

    private sealed record SetDefinition(int Batch, short SourceArmor, short Armor, short SourceWing, short Wing, Expression<Func<string>>?[] ArmorNames, Expression<Func<string>> WingName);
}
