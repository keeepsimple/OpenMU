// <copyright file="ApiLoginRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;

/// <summary>A REST login request of the GM tool.</summary>
public sealed class ApiLoginRequest
{
    /// <summary>Gets or sets the admin user login name.</summary>
    [Required]
    [StringLength(100)]
    public string LoginName { get; set; } = string.Empty;

    /// <summary>Gets or sets the password.</summary>
    [Required]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the resulting cookie should be persistent.</summary>
    public bool RememberMe { get; set; }
}
