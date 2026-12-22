// <copyright file="ServerController.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API
{
    using System.Text.Json;
    using System.Text.Json.Nodes;
    using System.Threading;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Mvc;
    using MUnique.OpenMU.GameLogic;
    using MUnique.OpenMU.GameServer;
    using MUnique.OpenMU.Interfaces;
    using MUnique.OpenMU.Persistence;
    using MUnique.OpenMU.Web.AdminPanel.Auth;
    using MUnique.OpenMU.Web.AdminPanel.Operations;

    /// <summary>
    /// Server API controller.
    /// </summary>
    /// <remarks>
    /// This is the public API of the server, meant to be used by external applications like a
    /// game launcher or a website. Unlike the rest of the admin panel, it accepts an API key in
    /// addition to the authentication cookie, because such an application can't go through an
    /// interactive login with a second factor.
    /// </remarks>
    [Route("api/")]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Policy = AdminPolicies.Viewer)]
    public class ServerController : Controller
    {
        private readonly IDictionary<int, IGameServer> _gameServers;
        private readonly ServerWriteOperations _operations;

        /// <summary>
        /// Initializes a new instance of the <see cref="ServerController"/> class.
        /// </summary>
        /// <param name="gameServers">The game servers.</param>
        /// <param name="operations">The audited server operations.</param>
        public ServerController(IDictionary<int, IGameServer> gameServers, ServerWriteOperations operations)
        {
            this._gameServers = gameServers;
            this._operations = operations;
        }

        /// <summary>
        /// Sends a global message to the specified server.
        /// </summary>
        /// <param name="id">The server id.</param>
        /// <param name="msg">The message.</param>
        /// <remarks>
        /// This is the only endpoint of the API which does something instead of reporting
        /// something, so it requires the operator role and not just the viewer role.
        /// </remarks>
        [HttpPost]
        [Route("send/{id=0}")]
        [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Policy = AdminPolicies.AuthenticatedOperator)]
        public async Task<IActionResult> SendGlobalMessageAsync(int id, [FromQuery(Name = "msg")] string msg)
        {
            await this._operations.SendMessageAsync(id, msg, MessageType.GoldenCenter, this.HttpContext.RequestAborted).ConfigureAwait(false);
            return this.Ok("Done");
        }

        /// <summary>Reads the GM tool dashboard overview.</summary>
        /// <param name="operations">The shared server read operations.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>Server states, version, uptime and database health.</returns>
        [HttpGet]
        [Route("servers/overview")]
        public ValueTask<JsonObject> GetOverviewAsync([FromServices] ServerReadOperations operations, CancellationToken cancellationToken)
            => operations.OverviewAsync(cancellationToken);

        /// <summary>Reads account, character and guild statistics and online player history.</summary>
        /// <param name="operations">The shared server read operations.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <param name="newAccountDays">The period in days for counting new accounts.</param>
        /// <returns>The dashboard statistics.</returns>
        [HttpGet]
        [Route("servers/statistics")]
        public async ValueTask<IActionResult> GetStatisticsAsync(
            [FromServices] ServerReadOperations operations,
            CancellationToken cancellationToken,
            [FromQuery] int newAccountDays = 7)
            => this.Ok(await operations.StatisticsAsync(newAccountDays, cancellationToken).ConfigureAwait(false));

        /// <summary>Sends a global message to one or all game servers.</summary>
        /// <param name="operations">The shared server write operations.</param>
        /// <param name="request">The target server, message and notification type.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The game servers which received the message.</returns>
        [HttpPost]
        [Route("servers/message")]
        [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Policy = AdminPolicies.AuthenticatedOperator)]
        public ValueTask<JsonObject> SendServerMessageAsync(
            [FromServices] ServerWriteOperations operations,
            [FromBody] ServerMessageRequest request,
            CancellationToken cancellationToken)
            => operations.SendMessageAsync(request.ServerId, request.Message, request.MessageType, cancellationToken);

        /// <summary>Starts a server listener selected by type and identifier.</summary>
        /// <param name="serverType">The server type name.</param>
        /// <param name="serverId">The server identifier.</param>
        /// <param name="operations">The shared server write operations.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The listener state after the request.</returns>
        [HttpPost]
        [Route("servers/{serverType}/{serverId:int}/start")]
        [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Policy = AdminPolicies.AuthenticatedOperator)]
        public ValueTask<JsonObject> StartServerAsync(
            string serverType,
            int serverId,
            [FromServices] ServerWriteOperations operations,
            CancellationToken cancellationToken)
            => operations.StartAsync(serverId, ParseServerType(serverType), cancellationToken);

        /// <summary>Stops a server listener selected by type and identifier.</summary>
        /// <param name="serverType">The server type name.</param>
        /// <param name="serverId">The server identifier.</param>
        /// <param name="operations">The shared server write operations.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The listener state after the request.</returns>
        [HttpPost]
        [Route("servers/{serverType}/{serverId:int}/stop")]
        [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Policy = AdminPolicies.AuthenticatedOperator)]
        public ValueTask<JsonObject> StopServerAsync(
            string serverType,
            int serverId,
            [FromServices] ServerWriteOperations operations,
            CancellationToken cancellationToken)
            => operations.StopAsync(serverId, ParseServerType(serverType), cancellationToken);

        /// <summary>
        /// Gets a flag, if the specified account is currently online.
        /// </summary>
        /// <param name="accountName">Name of the account.</param>
        /// <returns>True, when online.</returns>
        [HttpGet]
        [Route("is-online/{accountName=0}")]
        public async Task<bool> GetIsOnlineAsync(string accountName)
        {
            var isOnline = false;

            foreach (var server in this._gameServers.Values.OfType<GameServer>())
            {
                var players = await server.Context.GetPlayersAsync().ConfigureAwait(false);
                if (players.Any(p => p.Account?.LoginName == accountName))
                {
                    isOnline = true;
                    break;
                }
            }

            return isOnline;
        }

        /// <summary>
        /// Gets the server state.
        /// </summary>
        [HttpGet]
        [Route("status")]
        public async Task<IActionResult> ServerStateAsync()
        {
            var list = new List<string>();
            var sum = 0;
            foreach (var server in this._gameServers.Values.OfType<GameServer>())
            {
                var players = await server.Context.GetPlayersAsync().ConfigureAwait(false);
                list.AddRange(players.Select(player => player.GetName()));
                sum += server.Context.PlayerCount;
            }

            var item = new
            {
                state = "Online",
                players = sum,
                playersList = list,
            };

            return this.Ok(JsonSerializer.Serialize(item));
        }

        private static ServerType ParseServerType(string serverType)
            => Enum.TryParse<ServerType>(serverType, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
                ? parsed
                : throw new AdminOperationException("Unknown server type. Use server_overview to select it.", AdminOperationErrorKind.InvalidInput);
    }
}
