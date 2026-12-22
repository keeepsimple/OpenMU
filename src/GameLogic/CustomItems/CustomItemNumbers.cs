// <copyright file="CustomItemNumbers.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.CustomItems;

using MUnique.OpenMU.DataModel.Configuration.Items;

/// <summary>
/// The numbers of the custom items, which don't exist in the original game.
/// The ranges are reserved for custom items, free in both the client item.bmd and the server data.
/// </summary>
public static class CustomItemNumbers
{
    /// <summary>
    /// The number of the custom Dragon Knight armor pieces (item groups 7 to 11).
    /// Reserved range for custom armor pieces: 77 to 90.
    /// </summary>
    public const short ArmorNumber = 80;

    /// <summary>
    /// The number of the custom Dark Wizard armor pieces.
    /// </summary>
    public const short DarkWizardArmorNumber = 81;

    /// <summary>
    /// The number of the custom Fairy Elf armor pieces.
    /// </summary>
    public const short ElfArmorNumber = 82;

    /// <summary>
    /// The number of the custom Magic Gladiator armor pieces (there's no helm).
    /// </summary>
    public const short MagicGladiatorArmorNumber = 83;

    /// <summary>
    /// The number of the custom Dark Lord armor pieces.
    /// </summary>
    public const short DarkLordArmorNumber = 84;

    /// <summary>
    /// The number of the custom Summoner armor pieces.
    /// </summary>
    public const short SummonerArmorNumber = 85;

    /// <summary>
    /// The number of the custom Rage Fighter armor pieces (there are no gloves).
    /// </summary>
    public const short RageFighterArmorNumber = 86;

    /// <summary>
    /// The number of the custom Dragon Knight wing (item group 12).
    /// Reserved range for custom wings: 243 to 250.
    /// </summary>
    public const short WingNumber = 247;

    /// <summary>
    /// The number of the custom Dark Wizard wing.
    /// </summary>
    public const short DarkWizardWingNumber = 243;

    /// <summary>
    /// The number of the custom Fairy Elf wing.
    /// </summary>
    public const short ElfWingNumber = 244;

    /// <summary>
    /// The number of the custom Magic Gladiator wing.
    /// </summary>
    public const short MagicGladiatorWingNumber = 245;

    /// <summary>
    /// The number of the custom Dark Lord cape.
    /// </summary>
    public const short DarkLordWingNumber = 246;

    /// <summary>
    /// The number of the custom Summoner wing.
    /// </summary>
    public const short SummonerWingNumber = 248;

    /// <summary>
    /// The number of the custom Rage Fighter cape.
    /// </summary>
    public const short RageFighterWingNumber = 249;

    /// <summary>
    /// The number of the custom pet (item group 13).
    /// Reserved range for custom pets: 191 to 209.
    /// </summary>
    public const short PetNumber = 200;

    /// <summary>
    /// The number of the Earring of Vitality (item group 13).
    /// Reserved range for custom earrings: 191 to 193, which is part of the range of the custom pets.
    /// </summary>
    public const short EarringOfVitalityNumber = 191;

    /// <summary>
    /// The number of the Earring of Fury.
    /// </summary>
    public const short EarringOfFuryNumber = 192;

    /// <summary>
    /// The number of the Celestial Earring.
    /// </summary>
    public const short CelestialEarringNumber = 193;

    /// <summary>
    /// Gets the keys (group, number) of all custom armor pieces of all classes.
    /// </summary>
    public static IReadOnlyList<(byte Group, short Number)> ArmorItems { get; } = CreateArmorItems();

    /// <summary>
    /// Gets the keys (group, number) of all custom wings and capes.
    /// </summary>
    public static IReadOnlyList<(byte Group, short Number)> WingItems { get; } =
        new short[] { WingNumber, DarkWizardWingNumber, ElfWingNumber, MagicGladiatorWingNumber, DarkLordWingNumber, SummonerWingNumber, RageFighterWingNumber }
            .Select(number => ((byte)12, number))
            .ToList();

    /// <summary>
    /// Gets the keys (group, number) of all custom earrings.
    /// </summary>
    public static IReadOnlyList<(byte Group, short Number)> EarringNumbers { get; } =
        new short[] { EarringOfVitalityNumber, EarringOfFuryNumber, CelestialEarringNumber }
            .Select(number => ((byte)13, number))
            .ToList();

    /// <summary>
    /// Gets the keys (group, number) of all custom items: armor pieces, wings, the pet and the earrings.
    /// </summary>
    public static IReadOnlyList<(byte Group, short Number)> AllCustomItems { get; } = [.. ArmorItems, .. WingItems, (13, PetNumber), .. EarringNumbers];

    /// <summary>
    /// Determines whether the item is a custom item.
    /// </summary>
    /// <param name="definition">The item definition.</param>
    /// <returns><c>true</c>, if the item is in the reserved range of custom armor pieces, wings or pets.</returns>
    public static bool IsCustom(ItemDefinition? definition)
    {
        return definition is { } item
            && (item is { Group: >= 7 and <= 11, Number: >= 77 and <= 90 } || IsCustomWing(item) || IsCustomPet(item));
    }

    /// <summary>
    /// Determines whether the item is in the reserved range of custom wings.
    /// </summary>
    /// <param name="definition">The item definition.</param>
    /// <returns><c>true</c>, if the item is a custom wing.</returns>
    public static bool IsCustomWing(ItemDefinition? definition) => definition is { Group: 12, Number: >= 243 and <= 250 };

    /// <summary>
    /// Determines whether the item is in the reserved range of custom pets.
    /// </summary>
    /// <param name="definition">The item definition.</param>
    /// <returns><c>true</c>, if the item is a custom pet.</returns>
    public static bool IsCustomPet(ItemDefinition? definition) => definition is { Group: 13, Number: >= 191 and <= 209 };

    /// <summary>
    /// Determines whether the item is one of the custom earrings.
    /// </summary>
    /// <param name="group">The item group.</param>
    /// <param name="number">The item number.</param>
    /// <returns><c>true</c>, if the item is a custom earring.</returns>
    public static bool IsCustomEarring(byte group, short number) => EarringNumbers.Contains((group, number));

    private static List<(byte Group, short Number)> CreateArmorItems()
    {
        short[] numbers = [ArmorNumber, DarkWizardArmorNumber, ElfArmorNumber, MagicGladiatorArmorNumber, DarkLordArmorNumber, SummonerArmorNumber, RageFighterArmorNumber];
        return numbers
            .SelectMany(number => Enumerable.Range(7, 5).Select(group => ((byte)group, number)))
            .Where(key => key != (7, MagicGladiatorArmorNumber) && key != (10, RageFighterArmorNumber))
            .ToList();
    }
}
