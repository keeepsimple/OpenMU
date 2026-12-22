// <copyright file="AuditController.cs" company="MUnique">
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

/// <summary>Administrator-only audit log read route for the GM tool.</summary>
/// <param name="operations">The shared audit read operations.</param>
[ApiController]
[Route("api/audit")]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Roles = nameof(AdminRole.Administrator))]
public sealed class AuditController(AuditReadOperations operations) : ControllerBase
{
    /// <summary>Reads a bounded page of audit entries, newest first.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="offset">The number of entries to skip.</param>
    /// <param name="limit">The maximum number of entries.</param>
    /// <returns>The audit page.</returns>
    [HttpGet]
    public ValueTask<JsonObject> ListAsync(
        CancellationToken cancellationToken,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 50)
        => operations.ListAsync(offset, limit, cancellationToken);
}
