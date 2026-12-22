// <copyright file="ItemCatalogController.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.Threading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Web.AdminPanel.Auth;
using MUnique.OpenMU.Web.AdminPanel.Operations;

/// <summary>Lists the items with the options which a game master can choose for them.</summary>
/// <param name="operations">The item catalog operations.</param>
[ApiController]
[Route("api/items")]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Roles = nameof(AdminRole.Viewer))]
public sealed class ItemCatalogController(ItemCatalogOperations operations) : ControllerBase
{
    /// <summary>Searches the items.</summary>
    /// <param name="search">The name in any language, or <c>group/number</c>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Up to 50 items with their valid choices.</returns>
    [HttpGet]
    public async ValueTask<IActionResult> GetAsync([FromQuery] string? search, CancellationToken cancellationToken)
        => this.Ok(await operations.SearchAsync(search, cancellationToken).ConfigureAwait(false));
}
