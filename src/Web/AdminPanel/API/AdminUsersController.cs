// <copyright file="AdminUsersController.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.Text.Json.Nodes;
using System.Threading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Web.AdminPanel.Auth;
using MUnique.OpenMU.Web.AdminPanel.Operations;

/// <summary>Manages the admin panel users (Admin, GM and Support) for the GM tool.</summary>
/// <param name="operations">The shared admin user operations.</param>
[ApiController]
[Route("api/admin-users")]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Roles = nameof(AdminRole.Administrator))]
public sealed class AdminUsersController(AdminUserOperations operations) : ControllerBase
{
    /// <summary>Lists all admin panel users.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The user page.</returns>
    [HttpGet]
    public ValueTask<JsonObject> ListAsync(CancellationToken cancellationToken)
        => operations.ListAsync(cancellationToken);

    /// <summary>Creates a new admin panel user.</summary>
    /// <param name="request">The user data.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The created user.</returns>
    [HttpPost]
    public ValueTask<JsonObject> CreateAsync([FromBody] AdminUserCreateRequest request, CancellationToken cancellationToken)
        => operations.CreateAsync(request.LoginName, request.Password, request.Role, request.AllowCashShop, cancellationToken);

    /// <summary>Changes the role and cash shop permission of an admin panel user.</summary>
    /// <param name="id">The user identifier.</param>
    /// <param name="request">The new role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated user.</returns>
    [HttpPut("{id:guid}/role")]
    public ValueTask<JsonObject> UpdateRoleAsync(Guid id, [FromBody] AdminUserRoleRequest request, CancellationToken cancellationToken)
        => operations.UpdateRoleAsync(id, request.Role, request.AllowCashShop, cancellationToken);

    /// <summary>Locks or unlocks an admin panel user.</summary>
    /// <param name="id">The user identifier.</param>
    /// <param name="request">The status.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated user.</returns>
    [HttpPut("{id:guid}/status")]
    public ValueTask<JsonObject> SetStatusAsync(Guid id, [FromBody] AdminUserStatusRequest request, CancellationToken cancellationToken)
        => operations.SetStatusAsync(id, request.IsDisabled, cancellationToken);

    /// <summary>Resets the password of an admin panel user.</summary>
    /// <param name="id">The user identifier.</param>
    /// <param name="request">The new password.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated user.</returns>
    [HttpPut("{id:guid}/password")]
    public ValueTask<JsonObject> ResetPasswordAsync(Guid id, [FromBody] AdminUserPasswordRequest request, CancellationToken cancellationToken)
        => operations.ResetPasswordAsync(id, request.Password, cancellationToken);

    /// <summary>Deletes an admin panel user.</summary>
    /// <param name="id">The user identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A deletion confirmation.</returns>
    [HttpDelete("{id:guid}")]
    public ValueTask<JsonObject> DeleteAsync(Guid id, CancellationToken cancellationToken)
        => operations.DeleteAsync(id, cancellationToken);
}
