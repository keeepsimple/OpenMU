// <copyright file="CustomItemNumbers.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.CustomItems;

using MUnique.OpenMU.DataModel.Configuration.Items;

/// <summary>
/// The numbers of the custom items, which don't exist in the original game.
/// </summary>
public static class CustomItemNumbers
{
    /// <summary>
    /// The number of the custom armor pieces (item groups 7 to 11).
    /// </summary>
    public const short ArmorNumber = 100;

    /// <summary>
    /// The number of the custom wing (item group 12).
    /// </summary>
    public const short WingNumber = 200;

    /// <summary>
    /// The number of the custom pet (item group 13).
    /// </summary>
    public const short PetNumber = 200;

    /// <summary>
    /// Determines whether the item is a custom item.
    /// </summary>
    /// <param name="definition">The item definition.</param>
    /// <returns><c>true</c>, if the item is a custom armor piece, wing or pet.</returns>
    public static bool IsCustom(ItemDefinition? definition)
    {
        return definition is { } item
            && (item is { Group: >= 7 and <= 11, Number: >= ArmorNumber } || IsCustomWing(item) || IsCustomPet(item));
    }

    /// <summary>
    /// Determines whether the item is the custom wing.
    /// </summary>
    /// <param name="definition">The item definition.</param>
    /// <returns><c>true</c>, if the item is a custom wing.</returns>
    public static bool IsCustomWing(ItemDefinition? definition) => definition is { Group: 12, Number: >= WingNumber };

    /// <summary>
    /// Determines whether the item is the custom pet.
    /// </summary>
    /// <param name="definition">The item definition.</param>
    /// <returns><c>true</c>, if the item is a custom pet.</returns>
    public static bool IsCustomPet(ItemDefinition? definition) => definition is { Group: 13, Number: >= PetNumber };
}
