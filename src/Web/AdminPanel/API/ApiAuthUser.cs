// <copyright file="ApiAuthUser.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

/// <summary>The GM tool identity returned by the authentication endpoints.</summary>
public sealed class ApiAuthUser
{
    /// <summary>Gets or sets the login name.</summary>
    public string LoginName { get; set; } = string.Empty;

    /// <summary>Gets or sets the assigned role names.</summary>
    public IReadOnlyList<string> Roles { get; set; } = Array.Empty<string>();

    /// <summary>Gets or sets the effective roles, including implied roles.</summary>
    public IReadOnlyList<string> EffectiveRoles { get; set; } = Array.Empty<string>();

    /// <summary>Gets or sets the display role: <c>Admin</c>, <c>GM</c> or <c>Support</c>.</summary>
    public string DisplayRole { get; set; } = "Support";
}
