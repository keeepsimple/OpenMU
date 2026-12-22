// <copyright file="LivePlayerController.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;
using System.Threading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Web.AdminPanel.Auth;
using MUnique.OpenMU.Web.AdminPanel.Operations;

/// <summary>Lists the online players and gives items to them.</summary>
/// <param name="reads">The server read operations.</param>
/// <param name="live">The live game operations.</param>
[ApiController]
[Route("api/players")]
public sealed class LivePlayerController(ServerReadOperations reads, LiveGameOperations live) : ControllerBase
{
    /// <summary>Lists the online players.</summary>
    /// <param name="offset">The number of players to skip.</param>
    /// <param name="limit">The maximum number of players, 1 to 100.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A page of online players.</returns>
    [HttpGet]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Roles = nameof(AdminRole.Viewer))]
    public async ValueTask<IActionResult> GetAsync([FromQuery, Range(0, int.MaxValue)] int offset = 0, [FromQuery, Range(1, 100)] int limit = 100, CancellationToken cancellationToken = default)
        => this.Ok(await reads.PlayersAsync(null, null, null, offset, limit, cancellationToken).ConfigureAwait(false));

    /// <summary>Previews or gives an item to an online character.</summary>
    /// <param name="characterName">The exact character name.</param>
    /// <param name="request">The item and the confirmation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The preview or the applied change.</returns>
    [HttpPost("{characterName}/items")]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.AuthenticationScheme, Policy = AdminPolicies.AuthenticatedOperator)]
    public async ValueTask<IActionResult> GiveItemAsync(string characterName, ItemGrantRequest request, CancellationToken cancellationToken)
    {
        if (request.Item is null)
        {
            return this.InvalidInput("The item is required.");
        }

        try
        {
            return this.Ok(await live.GiveItemAsync(characterName, request.Item, request.Apply, request.ConfirmationToken, cancellationToken).ConfigureAwait(false));
        }
        catch (ArgumentException exception)
        {
            // Only the validation of this operation throws it; its message is meant to be read.
            var message = exception.ParamName is { } name ? exception.Message.Replace($" (Parameter '{name}')", string.Empty, StringComparison.Ordinal) : exception.Message;
            return this.InvalidInput(message);
        }
    }

    private BadRequestObjectResult InvalidInput(string message)
        => this.BadRequest(new { error = message, kind = nameof(AdminOperationErrorKind.InvalidInput) });
}
