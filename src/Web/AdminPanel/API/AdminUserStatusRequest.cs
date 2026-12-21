// <copyright file="AdminUserStatusRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

/// <summary>Locks or unlocks an admin panel user.</summary>
public sealed class AdminUserStatusRequest
{
    /// <summary>Gets or sets a value indicating whether the user is disabled.</summary>
    public bool IsDisabled { get; set; }
}
