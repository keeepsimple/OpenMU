// <copyright file="WorldBossRaidStateUpdate.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Views.World;

/// <summary>
/// The state of the currently running world boss raid, sent periodically to the clients.
/// </summary>
/// <param name="Phase">The current phase.</param>
/// <param name="BossMonsterNumber">The monster number of the world boss.</param>
/// <param name="MapNumber">The map number of the raid.</param>
/// <param name="PosX">The X coordinate of the boss.</param>
/// <param name="PosY">The Y coordinate of the boss.</param>
/// <param name="CurrentHealth">The current shared health of the boss.</param>
/// <param name="MaxHealth">The maximum shared health of the boss.</param>
/// <param name="RemainingSeconds">The remaining time of the current phase in seconds.</param>
/// <param name="ParticipantCount">The number of participants which already dealt damage.</param>
/// <param name="OwnRank">The rank of the receiving player, or 0 when it did not deal damage yet.</param>
/// <param name="OwnDamage">The damage dealt by the receiving player.</param>
/// <param name="BossName">The display name of the boss.</param>
/// <param name="TopEntries">The top leaderboard entries (at most 5).</param>
public sealed record WorldBossRaidStateUpdate(
    WorldBossRaidPhase Phase,
    ushort BossMonsterNumber,
    ushort MapNumber,
    byte PosX,
    byte PosY,
    uint CurrentHealth,
    uint MaxHealth,
    ushort RemainingSeconds,
    ushort ParticipantCount,
    ushort OwnRank,
    uint OwnDamage,
    string BossName,
    IReadOnlyList<WorldBossRaidLeaderboardEntry> TopEntries);
