// <copyright file="PlayerTeleportRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

/// <summary>Teleports a live character to a configured map position.</summary>
public sealed class PlayerTeleportRequest
{
    /// <summary>Gets or sets the target map number.</summary>
    public ushort MapNumber { get; set; }

    /// <summary>Gets or sets the horizontal coordinate.</summary>
    public byte X { get; set; }

    /// <summary>Gets or sets the vertical coordinate.</summary>
    public byte Y { get; set; }

    /// <summary>Gets or sets a value indicating whether to apply a confirmed preview.</summary>
    public bool Apply { get; set; }

    /// <summary>Gets or sets the preview confirmation token.</summary>
    public string? ConfirmationToken { get; set; }
}
