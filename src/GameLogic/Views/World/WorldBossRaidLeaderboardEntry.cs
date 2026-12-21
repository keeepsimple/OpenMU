// <copyright file="WorldBossRaidLeaderboardEntry.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Views.World;

/// <summary>
/// One entry of the world boss raid damage leaderboard.
/// </summary>
/// <param name="Name">The name of the participant.</param>
/// <param name="Damage">The total damage dealt to the boss.</param>
/// <param name="IsBot">A value indicating whether the participant is a server-side bot.</param>
/// <param name="IsSelf">A value indicating whether the participant is the receiving player.</param>
public sealed record WorldBossRaidLeaderboardEntry(string Name, uint Damage, bool IsBot, bool IsSelf);
