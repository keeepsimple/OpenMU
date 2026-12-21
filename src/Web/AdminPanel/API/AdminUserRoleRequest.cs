// <copyright file="AdminUserRoleRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;

/// <summary>Changes the role and optional cash shop permission of an admin panel user.</summary>
public sealed class AdminUserRoleRequest
{
    /// <summary>Gets or sets the role: <c>Viewer</c>, <c>Operator</c> or <c>Administrator</c>.</summary>
    [Required]
    public string Role { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the GM role also receives the cash shop role.</summary>
    public bool AllowCashShop { get; set; }
}
