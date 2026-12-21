// <copyright file="AdminUserPasswordRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;

/// <summary>Resets the password of an admin panel user.</summary>
public sealed class AdminUserPasswordRequest
{
    /// <summary>Gets or sets the new password.</summary>
    [Required]
    [DataType(DataType.Password)]
    [StringLength(100, MinimumLength = 12)]
    public string Password { get; set; } = string.Empty;
}
