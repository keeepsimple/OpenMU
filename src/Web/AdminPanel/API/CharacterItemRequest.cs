// <copyright file="CharacterItemRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using MUnique.OpenMU.Interfaces;

/// <summary>Creates and sends a fully specified item to an offline character's bag or vault.</summary>
public sealed class CharacterItemRequest
{
    /// <summary>Gets or sets the item group.</summary>
    public byte Group { get; set; }

    /// <summary>Gets or sets the item number within the group.</summary>
    public short Number { get; set; }

    /// <summary>Gets or sets the item level.</summary>
    public byte Level { get; set; }

    /// <summary>Gets or sets a value indicating whether the item has its skill.</summary>
    public bool Skill { get; set; }

    /// <summary>Gets or sets a value indicating whether the item has luck.</summary>
    public bool Luck { get; set; }

    /// <summary>Gets or sets the additional option level or fixed-option mask.</summary>
    public byte OptionLevel { get; set; }

    /// <summary>Gets or sets the excellent option bit mask.</summary>
    public byte ExcellentOptions { get; set; }

    /// <summary>Gets or sets the ancient set discriminator.</summary>
    public byte AncientSet { get; set; }

    /// <summary>Gets or sets the ancient bonus level.</summary>
    public byte AncientBonusLevel { get; set; } = 1;

    /// <summary>Gets or sets the socket count, or <c>null</c> for the definition's maximum.</summary>
    public byte? SocketCount { get; set; }

    /// <summary>Gets or sets a value indicating whether to use the account vault instead of the bag.</summary>
    public bool Vault { get; set; }

    /// <summary>Gets or sets a value indicating whether to apply a confirmed preview.</summary>
    public bool Apply { get; set; }

    /// <summary>Gets or sets the preview confirmation token.</summary>
    public string? ConfirmationToken { get; set; }

    /// <summary>Converts the request to an item specification.</summary>
    /// <returns>The item specification.</returns>
    public ItemSpecification ToItemSpecification()
        => new(this.Group, this.Number, this.Level, this.Skill, this.Luck, this.OptionLevel, this.ExcellentOptions, this.AncientSet, this.AncientBonusLevel, this.SocketCount);
}
