// <copyright file="ApiTwoFactorRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;

/// <summary>Completes a REST login challenge with an authenticator or recovery code.</summary>
public sealed class ApiTwoFactorRequest
{
    /// <summary>Gets or sets the challenge token returned by the password step.</summary>
    [Required]
    public string TwoFactorToken { get; set; } = string.Empty;

    /// <summary>Gets or sets the authenticator or recovery code.</summary>
    [Required]
    [StringLength(64)]
    public string Code { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the code is a recovery code.</summary>
    public bool IsRecoveryCode { get; set; }
}
