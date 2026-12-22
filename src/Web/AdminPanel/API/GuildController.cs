// <copyright file="GuildController.cs" company="MUnique">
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

/// <summary>Read-only guild lookup routes for the GM tool.</summary>
/// <param name="operations">The shared guild read operations.</param>
[ApiController]
[Route("api/guilds")]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Roles = nameof(AdminRole.Viewer))]
public sealed class GuildController(GuildReadOperations operations) : ControllerBase
{
    /// <summary>Searches guilds by name.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="text">The case-insensitive search text.</param>
    /// <param name="offset">The number of matches to skip.</param>
    /// <param name="limit">The maximum number of matches.</param>
    /// <returns>A bounded page of guild summaries.</returns>
    [HttpGet]
    public ValueTask<JsonObject> SearchAsync(
        CancellationToken cancellationToken,
        [FromQuery] string? text = null,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 25)
        => operations.SearchAsync(text ?? string.Empty, offset, limit, cancellationToken);

    /// <summary>Reads one guild and its members by exact name.</summary>
    /// <param name="name">The exact guild name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The guild details, or 404 when it does not exist.</returns>
    [HttpGet("{name}")]
    public async ValueTask<IActionResult> GetAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            return this.Ok(await operations.GetAsync(name, cancellationToken).ConfigureAwait(false));
        }
        catch (AdminResourceNotFoundException error)
        {
            return this.NotFound(new { error = error.Message });
        }
    }
}
