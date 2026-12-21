// <copyright file="WorldBossRaidResultInfo.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Views.World;

/// <summary>
/// The summary of a finished world boss raid, sent to the participating players.
/// </summary>
/// <param name="Outcome">Whether the boss was defeated or escaped.</param>
/// <param name="MapNumber">The map number of the raid.</param>
/// <param name="DurationSeconds">The duration of the raid in seconds.</param>
/// <param name="OwnRank">The rank of the receiving player, or 0 when it did not deal damage.</param>
/// <param name="OwnDamage">The damage dealt by the receiving player.</param>
/// <param name="RewardZen">The zen reward of the receiving player.</param>
/// <param name="RewardExperience">The experience reward of the receiving player.</param>
/// <param name="BossName">The display name of the boss.</param>
/// <param name="KillerName">The name of the player who dealt the killing blow.</param>
/// <param name="TopEntries">The top leaderboard entries (at most 5).</param>
public sealed record WorldBossRaidResultInfo(
    WorldBossRaidOutcome Outcome,
    ushort MapNumber,
    ushort DurationSeconds,
    ushort OwnRank,
    uint OwnDamage,
    uint RewardZen,
    uint RewardExperience,
    string BossName,
    string KillerName,
    IReadOnlyList<WorldBossRaidLeaderboardEntry> TopEntries);
