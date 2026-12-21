// <copyright file="CatalogController.cs" company="MUnique">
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

/// <summary>Provides bounded map, class and item catalogs for the GM tool selectors and item builder.</summary>
/// <param name="operations">The shared catalog read operations.</param>
[ApiController]
[Route("api/catalog")]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Roles = nameof(AdminRole.Viewer))]
public sealed class CatalogController(CatalogReadOperations operations) : ControllerBase
{
    /// <summary>Lists configured maps.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The map catalog.</returns>
    [HttpGet("maps")]
    public ValueTask<JsonObject> MapsAsync(CancellationToken cancellationToken)
        => operations.MapsAsync(cancellationToken);

    /// <summary>Lists configured character classes.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The class catalog.</returns>
    [HttpGet("classes")]
    public ValueTask<JsonObject> ClassesAsync(CancellationToken cancellationToken)
        => operations.ClassesAsync(cancellationToken);

    /// <summary>Lists item definitions with selectable options.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The item catalog.</returns>
    [HttpGet("items")]
    public ValueTask<JsonObject> ItemsAsync(CancellationToken cancellationToken)
        => operations.ItemsAsync(cancellationToken);
}
