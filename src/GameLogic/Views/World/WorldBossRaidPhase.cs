// <copyright file="WorldBossRaidPhase.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Views.World;

/// <summary>
/// The phase of a world boss raid as shown to the player.
/// </summary>
public enum WorldBossRaidPhase : byte
{
    /// <summary>
    /// No raid is running; the HUD should be hidden.
    /// </summary>
    Inactive = 0,

    /// <summary>
    /// The raid is announced and the boss is about to spawn.
    /// </summary>
    Countdown = 1,

    /// <summary>
    /// The boss is spawned and can be attacked.
    /// </summary>
    Active = 2,
}
