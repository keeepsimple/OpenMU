// <copyright file="WorldBossRaidDamageTracker.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using MUnique.OpenMU.GameLogic.Views.World;

/// <summary>
/// The reward of a player after a world boss raid, before it is applied to the player.
/// </summary>
/// <param name="Zen">The zen reward.</param>
/// <param name="Experience">The experience reward.</param>
public readonly record struct WorldBossRaidReward(uint Zen, uint Experience);

/// <summary>
/// Tracks the damage dealt to the current world boss in a thread-safe way, builds the leaderboard
/// and calculates fair rewards for human players only.
/// </summary>
public sealed class WorldBossRaidDamageTracker
{
    private readonly ConcurrentDictionary<Guid, DamageEntry> _entries = new();
    private readonly ConditionalWeakTable<Player, KeyHolder> _playerKeys = new();

    /// <summary>
    /// Gets the number of participants which already dealt damage.
    /// </summary>
    public int ParticipantCount => this._entries.Count(entry => entry.Value.TotalDamage > 0);

    /// <summary>
    /// Clears all tracked damage. Called when a new raid is prepared.
    /// </summary>
    public void Reset() => this._entries.Clear();

    /// <summary>
    /// Adds the damage dealt by the specified player.
    /// </summary>
    /// <param name="player">The attacking player, which may also be a bot.</param>
    /// <param name="damage">The dealt damage.</param>
    public void AddDamage(Player player, uint damage)
    {
        if (player is null || damage == 0)
        {
            return;
        }

        var key = this.GetPlayerKey(player);
        var name = player.Name;
        var isBot = player.Account?.IsBot == true;
        this.AddDamageCore(key, name, isBot, damage, player);
    }

    /// <summary>
    /// Adds damage by a known character identifier, e.g. for persisted or test participants.
    /// </summary>
    /// <param name="characterId">The character identifier.</param>
    /// <param name="name">The character name.</param>
    /// <param name="isBot">A value indicating whether the participant is a bot.</param>
    /// <param name="damage">The dealt damage.</param>
    public void AddDamage(Guid characterId, string name, bool isBot, uint damage)
    {
        if (damage == 0)
        {
            return;
        }

        this.AddDamageCore(characterId, name ?? string.Empty, isBot, damage, null);
    }

    /// <summary>
    /// Gets the top leaderboard entries ordered by damage descending.
    /// </summary>
    /// <param name="count">The maximum number of entries.</param>
    /// <param name="viewer">The receiving player, used to mark its own entry.</param>
    /// <param name="includeBots">Whether bots are included in the leaderboard.</param>
    /// <returns>The leaderboard entries.</returns>
    public IReadOnlyList<WorldBossRaidLeaderboardEntry> GetTopEntries(int count = 5, Player? viewer = null, bool includeBots = true)
    {
        if (count <= 0)
        {
            return [];
        }

        var ordered = this.GetOrderedEntries(includeBots);
        Guid? viewerKey = viewer is null ? null : this.GetPlayerKey(viewer);
        var result = new List<WorldBossRaidLeaderboardEntry>(Math.Min(count, ordered.Count));
        foreach (var (key, entry) in ordered.Take(count))
        {
            var isSelf = viewer is not null
                         && (entry.Player is not null ? ReferenceEquals(entry.Player, viewer) : viewerKey == key);
            result.Add(new WorldBossRaidLeaderboardEntry(entry.Name, entry.TotalDamage, entry.IsBot, isSelf));
        }

        return result;
    }

    /// <summary>
    /// Gets the total damage dealt by the specified player.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>The total damage, or 0 when it did not deal any damage.</returns>
    public uint GetDamage(Player player)
    {
        if (player is null)
        {
            return 0;
        }

        return this._entries.TryGetValue(this.GetPlayerKey(player), out var entry) ? entry.TotalDamage : 0;
    }

    /// <summary>
    /// Gets the total damage dealt by the specified participant.
    /// </summary>
    /// <param name="characterId">The character identifier.</param>
    /// <returns>The total damage, or 0 when it did not deal any damage.</returns>
    public uint GetDamage(Guid characterId)
        => this._entries.TryGetValue(characterId, out var entry) ? entry.TotalDamage : 0;

    /// <summary>
    /// Gets the 1-based rank of the specified player, or 0 when it did not deal any damage.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="includeBots">Whether bots are part of the ranking.</param>
    /// <returns>The rank, or 0 when the player has no damage.</returns>
    public int GetRank(Player player, bool includeBots = true)
    {
        if (player is null)
        {
            return 0;
        }

        return this.GetRank(this.GetPlayerKey(player), includeBots);
    }

    /// <summary>
    /// Gets the 1-based rank of the specified participant, or 0 when it did not deal any damage.
    /// </summary>
    /// <param name="characterId">The character identifier.</param>
    /// <param name="includeBots">Whether bots are part of the ranking.</param>
    /// <returns>The rank, or 0 when the participant has no damage.</returns>
    public int GetRank(Guid characterId, bool includeBots = true)
    {
        var ordered = this.GetOrderedEntries(includeBots);
        for (var i = 0; i < ordered.Count; i++)
        {
            if (ordered[i].Key == characterId)
            {
                return i + 1;
            }
        }

        return 0;
    }

    /// <summary>
    /// Gets the human-only 1-based rank of the specified player, which is used for rewards.
    /// Bots always get rank 0.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>The rank among human players, or 0 when the player has no damage or is a bot.</returns>
    public int GetHumanOnlyRank(Player player)
    {
        if (player is null || player.Account?.IsBot == true)
        {
            return 0;
        }

        return this.GetRank(player, includeBots: false);
    }

    /// <summary>
    /// Calculates the reward of the specified player. Bots never get a reward, and bots are not
    /// counted in the ranking which decides the human player's reward rank.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="configuration">The raid configuration.</param>
    /// <returns>The reward.</returns>
    public WorldBossRaidReward CalculateReward(Player player, WorldBossRaidConfiguration configuration)
    {
        if (player is null || configuration is null || player.Account?.IsBot == true)
        {
            return default;
        }

        var rank = this.GetRank(player, includeBots: false);
        return ComputeReward(rank, configuration.BaseRewardZen, configuration.BaseRewardExperience, configuration.TopRankBonusMultipliers);
    }

    /// <summary>
    /// Calculates the reward of the specified participant. Bots never get a reward, and bots are
    /// not counted in the ranking which decides the human player's reward rank.
    /// </summary>
    /// <param name="characterId">The character identifier.</param>
    /// <param name="configuration">The raid configuration.</param>
    /// <returns>The reward.</returns>
    public WorldBossRaidReward CalculateReward(Guid characterId, WorldBossRaidConfiguration configuration)
    {
        if (configuration is null || !this._entries.TryGetValue(characterId, out var entry) || entry.IsBot)
        {
            return default;
        }

        var rank = this.GetRank(characterId, includeBots: false);
        return ComputeReward(rank, configuration.BaseRewardZen, configuration.BaseRewardExperience, configuration.TopRankBonusMultipliers);
    }

    /// <summary>
    /// Computes a reward for the given rank and bonus multipliers.
    /// </summary>
    /// <param name="rank">The 1-based rank among human players; 0 means no reward.</param>
    /// <param name="baseZen">The base zen reward.</param>
    /// <param name="baseExperience">The base experience reward.</param>
    /// <param name="topRankBonusMultipliers">The rank bonus multipliers, starting with rank 1.</param>
    /// <returns>The computed reward.</returns>
    public static WorldBossRaidReward ComputeReward(int rank, uint baseZen, uint baseExperience, IReadOnlyList<float>? topRankBonusMultipliers)
    {
        if (rank <= 0)
        {
            return default;
        }

        var multiplier = 1.0f;
        if (topRankBonusMultipliers is { Count: > 0 } && rank <= topRankBonusMultipliers.Count)
        {
            multiplier = Math.Max(0.0f, topRankBonusMultipliers[rank - 1]);
        }

        var zenValue = Math.Round(baseZen * (double)multiplier);
        var experienceValue = Math.Round(baseExperience * (double)multiplier);
        var zen = zenValue >= uint.MaxValue ? uint.MaxValue : (uint)zenValue;
        var experience = experienceValue >= uint.MaxValue ? uint.MaxValue : (uint)experienceValue;
        return new WorldBossRaidReward(zen, experience);
    }

    private void AddDamageCore(Guid key, string name, bool isBot, uint damage, Player? player)
    {
        this._entries.AddOrUpdate(
            key,
            _ => new DamageEntry(key, name, isBot, damage, player),
            (_, existing) => existing with
            {
                Name = string.IsNullOrWhiteSpace(name) ? existing.Name : name,
                IsBot = isBot,
                TotalDamage = (uint)Math.Min(uint.MaxValue, (ulong)existing.TotalDamage + damage),
                Player = existing.Player ?? player,
            });
    }

    private List<(Guid Key, DamageEntry Entry)> GetOrderedEntries(bool includeBots)
    {
        return this._entries
            .Where(entry => entry.Value.TotalDamage > 0 && (includeBots || !entry.Value.IsBot))
            .OrderByDescending(entry => entry.Value.TotalDamage)
            .ThenBy(entry => entry.Value.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Key)
            .Select(entry => (entry.Key, entry.Value))
            .ToList();
    }

    private Guid GetPlayerKey(Player player)
    {
        var characterId = player.SelectedCharacter?.Id ?? Guid.Empty;
        if (characterId != Guid.Empty)
        {
            return characterId;
        }

        return this._playerKeys.GetValue(player, static _ => new KeyHolder(Guid.NewGuid())).Key;
    }

    private sealed record DamageEntry(Guid CharacterId, string Name, bool IsBot, uint TotalDamage, Player? Player);

    private sealed class KeyHolder
    {
        public KeyHolder(Guid key)
        {
            this.Key = key;
        }

        public Guid Key { get; }
    }
}
