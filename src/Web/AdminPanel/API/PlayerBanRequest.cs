// <copyright file="PlayerBanRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;

/// <summary>Bans a live character and disconnects it.</summary>
public sealed class PlayerBanRequest
{
    /// <summary>Gets or sets the mandatory audit reason.</summary>
    [Required]
    [StringLength(1000)]
    public string Reason { get; set; } = string.Empty;
}
