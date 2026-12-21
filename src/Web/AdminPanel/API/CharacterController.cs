// <copyright file="CharacterController.cs" company="MUnique">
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

/// <summary>Reads saved character snapshots and edits offline characters and items.</summary>
/// <param name="operations">The shared read operations.</param>
[ApiController]
[Route("api/characters")]
public sealed class CharacterController(AccountReadOperations operations) : ControllerBase
{
    /// <summary>Reads one character's saved state, which may lag a live session.</summary>
    /// <param name="name">The exact character name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The safe snapshot, or 404 when the character does not exist.</returns>
    [HttpGet("{name}")]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Roles = nameof(AdminRole.Viewer))]
    public async ValueTask<IActionResult> GetAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            return this.Ok(await operations.GetCharacterAsync(name, cancellationToken).ConfigureAwait(false));
        }
        catch (AdminResourceNotFoundException error)
        {
            return this.NotFound(new { error = error.Message });
        }
    }

    /// <summary>Previews or updates an offline character's stats, money, class or position.</summary>
    /// <param name="name">The exact character name.</param>
    /// <param name="body">The fields to change, plus optional <c>apply</c> and <c>confirmationToken</c>.</param>
    /// <param name="operations">The shared character write operations.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The preview or applied result.</returns>
    [HttpPatch("{name}")]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Policy = AdminPolicies.AuthenticatedOperator)]
    public ValueTask<JsonObject> UpdateAsync(
        string name,
        [FromBody] JsonObject body,
        [FromServices] CharacterWriteOperations operations,
        CancellationToken cancellationToken)
    {
        var apply = ParseBoolean(body, "apply");
        var token = ParseString(body, "confirmationToken");
        string patch;
        if (body["patch"] is JsonValue patchValue && patchValue.TryGetValue<string>(out var rawPatch))
        {
            patch = rawPatch;
        }
        else
        {
            var copy = body.DeepClone().AsObject();
            copy.Remove("apply");
            copy.Remove("confirmationToken");
            patch = copy.ToJsonString();
        }

        return operations.UpdateAsync(name, patch, apply, token, cancellationToken);
    }

    /// <summary>Previews or adds a fully specified item to an offline character's bag or vault.</summary>
    /// <param name="name">The exact character name.</param>
    /// <param name="request">The item specification, vault selection and confirmation fields.</param>
    /// <param name="operations">The shared character write operations.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The preview or applied result.</returns>
    [HttpPost("{name}/items")]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Policy = AdminPolicies.AuthenticatedOperator)]
    public ValueTask<JsonObject> AddItemAsync(
        string name,
        [FromBody] CharacterItemRequest request,
        [FromServices] CharacterWriteOperations operations,
        CancellationToken cancellationToken)
        => operations.AddSpecifiedItemAsync(name, request.ToItemSpecification(), request.Vault, request.Apply, request.ConfirmationToken, cancellationToken);

    private static bool ParseBoolean(JsonObject body, string name)
    {
        if (!body.TryGetPropertyValue(name, out var node) || node is null)
        {
            return false;
        }

        if (node is JsonValue value && value.TryGetValue<bool>(out var result))
        {
            return result;
        }

        throw new AdminOperationException($"'{name}' must be a boolean.", AdminOperationErrorKind.InvalidInput);
    }

    private static string? ParseString(JsonObject body, string name)
    {
        if (!body.TryGetPropertyValue(name, out var node) || node is null)
        {
            return null;
        }

        if (node is JsonValue value && value.TryGetValue<string>(out var result))
        {
            return result;
        }

        throw new AdminOperationException($"'{name}' must be a string.", AdminOperationErrorKind.InvalidInput);
    }
}
