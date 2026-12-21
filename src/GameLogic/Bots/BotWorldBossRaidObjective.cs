// <copyright file="BotWorldBossRaidObjective.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Bots;

using MUnique.OpenMU.Pathfinding;

/// <summary>
/// An immutable objective which tells a bot to join the world boss raid and fight the boss.
/// The navigator acts on it in its own evaluation loop and clears it when it expires or the raid ends.
/// </summary>
/// <param name="MapNumber">The number of the map where the boss is.</param>
/// <param name="BossMonsterNumber">The monster number of the boss.</param>
/// <param name="BossPosition">The position of the boss.</param>
/// <param name="BossName">The display name of the boss.</param>
/// <param name="AssignedAtUtc">The UTC time when the objective was assigned.</param>
/// <param name="ExpiresAtUtc">The UTC time when the objective expires, at the latest when the raid ends.</param>
public sealed record BotWorldBossRaidObjective(
    ushort MapNumber,
    ushort BossMonsterNumber,
    Point BossPosition,
    string BossName,
    DateTime AssignedAtUtc,
    DateTime ExpiresAtUtc)
{
    /// <summary>
    /// Determines whether the objective is expired.
    /// </summary>
    /// <param name="utcNow">The current UTC time.</param>
    /// <returns><c>true</c> when the objective is expired; otherwise, <c>false</c>.</returns>
    public bool IsExpired(DateTime utcNow) => utcNow >= this.ExpiresAtUtc;
}
