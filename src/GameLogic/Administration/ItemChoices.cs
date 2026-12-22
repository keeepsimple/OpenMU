// <copyright file="ItemChoices.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Administration;

/// <summary>The options which <see cref="GameMasterItemFactory.IsValid"/> accepts for an item definition.</summary>
/// <param name="MaximumLevel">The highest valid item level.</param>
/// <param name="HasSkill">Whether the item can have its skill.</param>
/// <param name="HasLuck">Whether the item can have luck.</param>
/// <param name="OptionLevels">The valid additional option levels; empty when the item has none or has fixed options.</param>
/// <param name="FixedOptions">The fixed options, whose values are bits which can be combined.</param>
/// <param name="ExcellentOptions">The excellent options, whose values are bits which can be combined.</param>
/// <param name="AncientSets">The ancient sets, which the item can belong to.</param>
public sealed record ItemChoices(
    byte MaximumLevel,
    bool HasSkill,
    bool HasLuck,
    IReadOnlyList<byte> OptionLevels,
    IReadOnlyList<ItemChoice> FixedOptions,
    IReadOnlyList<ItemChoice> ExcellentOptions,
    IReadOnlyList<ItemChoice> AncientSets);
