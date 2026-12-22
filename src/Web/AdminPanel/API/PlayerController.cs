// <copyright file="PlayerController.cs" company="MUnique">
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

/// <summary>Routes audited player operations through the owning game server and lists online players.</summary>
/// <param name="operations">The shared player operations.</param>
[ApiController]
[Route("api/players")]
public sealed class PlayerController(PlayerWriteOperations operations) : ControllerBase
{
    /// <summary>Lists online players with optional server, map and guild filters.</summary>
    /// <param name="reads">The shared server read operations.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="serverId">The optional game server identifier.</param>
    /// <param name="mapNumber">The optional map number.</param>
    /// <param name="guildName">The optional exact guild name.</param>
    /// <param name="offset">The number of rows to skip.</param>
    /// <param name="limit">The maximum number of rows.</param>
    /// <returns>A bounded page of online players.</returns>
    [HttpGet("online")]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Roles = nameof(AdminRole.Viewer))]
    public ValueTask<JsonObject> GetOnlineAsync(
        [FromServices] ServerReadOperations reads,
        CancellationToken cancellationToken,
        [FromQuery] int? serverId = null,
        [FromQuery] ushort? mapNumber = null,
        [FromQuery] string? guildName = null,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 50)
        => reads.PlayersAsync(serverId, mapNumber, guildName, offset, limit, cancellationToken);

    /// <summary>Reads one character's live state through its owning game server.</summary>
    /// <param name="characterName">The exact character name.</param>
    /// <param name="live">The shared live game operations.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The safe live character projection.</returns>
    [HttpGet("{characterName}/live")]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Roles = nameof(AdminRole.Viewer))]
    public ValueTask<JsonObject> GetLiveAsync(
        string characterName,
        [FromServices] LiveGameOperations live,
        CancellationToken cancellationToken)
        => live.GetAsync(characterName, cancellationToken);

    /// <summary>Disconnects an account's live session.</summary>
    /// <param name="loginName">The exact account login name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether a session was disconnected.</returns>
    [HttpPost("{loginName}/disconnect")]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Policy = AdminPolicies.AuthenticatedOperator)]
    public ValueTask<JsonObject> DisconnectAsync(string loginName, CancellationToken cancellationToken)
        => operations.DisconnectAsync(loginName, cancellationToken);

    /// <summary>Bans and disconnects a live character through its owning game server.</summary>
    /// <param name="characterName">The exact live character name.</param>
    /// <param name="request">The audit reason.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the live character was banned.</returns>
    [HttpPost("{characterName}/ban")]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Policy = AdminPolicies.AuthenticatedOperator)]
    public ValueTask<JsonObject> BanAsync(string characterName, [FromBody] PlayerBanRequest request, CancellationToken cancellationToken)
        => operations.BanAsync(characterName, request.Reason, cancellationToken);

    /// <summary>Previews or teleports a live character to a configured map position.</summary>
    /// <param name="characterName">The exact live character name.</param>
    /// <param name="request">The destination and confirmation fields.</param>
    /// <param name="live">The shared live game operations.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The preview or applied result.</returns>
    [HttpPost("{characterName}/teleport")]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Policy = AdminPolicies.AuthenticatedOperator)]
    public ValueTask<JsonObject> TeleportAsync(
        string characterName,
        [FromBody] PlayerTeleportRequest request,
        [FromServices] LiveGameOperations live,
        CancellationToken cancellationToken)
        => live.TeleportAsync(characterName, request.MapNumber, request.X, request.Y, request.Apply, request.ConfirmationToken, cancellationToken);

    /// <summary>Previews or sets the regular or master level of a live character.</summary>
    /// <param name="characterName">The exact live character name.</param>
    /// <param name="request">The level and confirmation fields.</param>
    /// <param name="live">The shared live game operations.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The preview or applied result.</returns>
    [HttpPost("{characterName}/level")]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Policy = AdminPolicies.AuthenticatedOperator)]
    public ValueTask<JsonObject> SetLevelAsync(
        string characterName,
        [FromBody] PlayerLevelRequest request,
        [FromServices] LiveGameOperations live,
        CancellationToken cancellationToken)
        => live.SetLevelAsync(characterName, request.Level, request.Master, request.Apply, request.ConfirmationToken, cancellationToken);

    /// <summary>Previews or gives a fully specified item to a live character's inventory.</summary>
    /// <param name="characterName">The exact live character name.</param>
    /// <param name="request">The item specification and confirmation fields.</param>
    /// <param name="live">The shared live game operations.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The preview or applied result.</returns>
    [HttpPost("{characterName}/items")]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Policy = AdminPolicies.AuthenticatedOperator)]
    public ValueTask<JsonObject> GiveItemAsync(
        string characterName,
        [FromBody] PlayerGiveItemRequest request,
        [FromServices] LiveGameOperations live,
        CancellationToken cancellationToken)
        => live.GiveItemAsync(characterName, request.ToItemSpecification(), request.Apply, request.ConfirmationToken, cancellationToken);
}
