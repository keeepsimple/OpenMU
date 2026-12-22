// <copyright file="ItemGrantRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using MUnique.OpenMU.Interfaces;

/// <summary>The body of a request to give an item to an online character.</summary>
/// <param name="Item">The item to give.</param>
/// <param name="Apply">Whether to apply a previewed item. Without it, the request is a preview.</param>
/// <param name="ConfirmationToken">The single-use token of the preview.</param>
public sealed record ItemGrantRequest(ItemSpecification? Item, bool Apply = false, string? ConfirmationToken = null);
