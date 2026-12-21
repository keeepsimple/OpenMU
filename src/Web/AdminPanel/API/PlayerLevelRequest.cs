// <copyright file="PlayerLevelRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

/// <summary>Sets the regular or master level of a live character.</summary>
public sealed class PlayerLevelRequest
{
    /// <summary>Gets or sets the requested level.</summary>
    public int Level { get; set; }

    /// <summary>Gets or sets a value indicating whether to set the master level.</summary>
    public bool Master { get; set; }

    /// <summary>Gets or sets a value indicating whether to apply a confirmed preview.</summary>
    public bool Apply { get; set; }

    /// <summary>Gets or sets the preview confirmation token.</summary>
    public string? ConfirmationToken { get; set; }
}
