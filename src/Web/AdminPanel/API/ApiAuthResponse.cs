// <copyright file="ApiAuthResponse.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

/// <summary>The result of a REST login or second-factor request.</summary>
public sealed class ApiAuthResponse
{
    /// <summary>Gets or sets the status: <c>Succeeded</c>, <c>TwoFactorRequired</c>, <c>Failed</c> or <c>LockedOut</c>.</summary>
    public string Status { get; set; } = "Failed";

    /// <summary>Gets or sets the short-lived challenge token when a second factor is required.</summary>
    public string? TwoFactorToken { get; set; }

    /// <summary>Gets or sets the authenticated identity after a successful login.</summary>
    public ApiAuthUser? User { get; set; }
}
