// <copyright file="IWorldBossRaidViewPlugIn.cs" company="MUnique">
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

/// <summary>
/// One entry of the world boss raid damage leaderboard.
/// </summary>
/// <param name="Name">The name of the participant.</param>
/// <param name="Damage">The total damage dealt to the boss.</param>
/// <param name="IsBot">A value indicating whether the participant is a server-side bot.</param>
/// <param name="IsSelf">A value indicating whether the participant is the receiving player.</param>
public sealed record WorldBossRaidLeaderboardEntry(string Name, uint Damage, bool IsBot, bool IsSelf);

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

/// <summary>
/// Interface of a view which shows the world boss raid HUD and its result summary.
/// </summary>
public interface IWorldBossRaidViewPlugIn : IViewPlugIn
{
    /// <summary>
    /// Updates the world boss raid HUD with the given state.
    /// </summary>
    /// <param name="state">The current state of the raid.</param>
    ValueTask UpdateRaidStateAsync(WorldBossRaidStateUpdate state);

    /// <summary>
    /// Shows the result summary of a finished world boss raid.
    /// </summary>
    /// <param name="result">The result of the raid.</param>
    ValueTask ShowRaidResultAsync(WorldBossRaidResultInfo result);
}
