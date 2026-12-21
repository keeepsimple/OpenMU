// <copyright file="WorldBossRaidOutcome.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Views.World;

/// <summary>
/// The outcome of a finished world boss raid.
/// </summary>
public enum WorldBossRaidOutcome : byte
{
    /// <summary>
    /// The world boss was defeated by the players.
    /// </summary>
    Defeated = 0,

    /// <summary>
    /// The time ran out before the world boss was defeated.
    /// </summary>
    Escaped = 1,
}
