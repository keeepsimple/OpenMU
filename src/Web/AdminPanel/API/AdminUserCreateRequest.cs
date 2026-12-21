// <copyright file="AdminUserCreateRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;

/// <summary>Creates an admin panel user through the GM tool REST API.</summary>
public sealed class AdminUserCreateRequest
{
    /// <summary>Gets or sets the login name.</summary>
    [Required]
    [StringLength(100, MinimumLength = 3)]
    public string LoginName { get; set; } = string.Empty;

    /// <summary>Gets or sets the initial password.</summary>
    [Required]
    [DataType(DataType.Password)]
    [StringLength(100, MinimumLength = 12)]
    public string Password { get; set; } = string.Empty;

    /// <summary>Gets or sets the role: <c>Viewer</c>, <c>Operator</c> or <c>Administrator</c>.</summary>
    [Required]
    public string Role { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the GM role also receives the cash shop role.</summary>
    public bool AllowCashShop { get; set; }
}
