// <copyright file="ItemChoice.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Administration;

/// <summary>One selectable value of an item choice, e.g. an excellent option.</summary>
/// <param name="Value">The value which goes into the <see cref="MUnique.OpenMU.Interfaces.ItemSpecification"/>.</param>
/// <param name="Name">The display name.</param>
public sealed record ItemChoice(byte Value, string Name);
