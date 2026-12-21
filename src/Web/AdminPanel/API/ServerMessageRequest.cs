// <copyright file="ServerMessageRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using MUnique.OpenMU.Interfaces;

/// <summary>Sends a global message to one or all game servers.</summary>
public sealed class ServerMessageRequest
{
    /// <summary>Gets or sets the optional target game server identifier; <c>null</c> targets all game servers.</summary>
    public int? ServerId { get; set; }

    /// <summary>Gets or sets the message text.</summary>
    [Required]
    [StringLength(512)]
    public string Message { get; set; } = string.Empty;

    /// <summary>Gets or sets the notification type.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public MessageType MessageType { get; set; } = MessageType.GoldenCenter;
}
