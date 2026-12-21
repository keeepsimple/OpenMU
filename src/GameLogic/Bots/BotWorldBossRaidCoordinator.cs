// <copyright file="BotWorldBossRaidCoordinator.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Bots;

using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Coordinates the AI bot participation in the world boss raid: selects eligible online bots,
/// assigns them an immutable <see cref="BotWorldBossRaidObjective"/> and clears it again when the raid ends.
/// </summary>
public static class BotWorldBossRaidCoordinator
{
    /// <summary>
    /// Assigns the raid objective to up to <see cref="WorldBossRaidConfiguration.MaxParticipatingBots"/>
    /// eligible bots of the specified game context.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <param name="boss">The boss definition of the raid.</param>
    /// <param name="configuration">The raid configuration.</param>
    /// <param name="expiresAtUtc">The UTC time when the objective expires.</param>
    /// <returns>The bots which got assigned.</returns>
    public static IReadOnlyList<BotPlayer> AssignRaidBots(
        IGameContext gameContext,
        WorldBossDefinition boss,
        WorldBossRaidConfiguration configuration,
        DateTime expiresAtUtc)
        => AssignRaidBots(BotFeaturePlugIn.GetBots(gameContext), boss, configuration, expiresAtUtc);

    /// <summary>
    /// Assigns the raid objective to up to <see cref="WorldBossRaidConfiguration.MaxParticipatingBots"/>
    /// eligible bots of the specified candidates.
    /// </summary>
    /// <param name="bots">The candidate bots.</param>
    /// <param name="boss">The boss definition of the raid.</param>
    /// <param name="configuration">The raid configuration.</param>
    /// <param name="expiresAtUtc">The UTC time when the objective expires.</param>
    /// <returns>The bots which got assigned.</returns>
    public static IReadOnlyList<BotPlayer> AssignRaidBots(
        IEnumerable<BotPlayer> bots,
        WorldBossDefinition boss,
        WorldBossRaidConfiguration configuration,
        DateTime expiresAtUtc)
    {
        var selected = SelectEligibleBots(bots, boss, configuration);
        var now = DateTime.UtcNow;
        var position = new Point(boss.PosX, boss.PosY);
        foreach (var bot in selected)
        {
            bot.WorldBossRaidObjective = new BotWorldBossRaidObjective(
                boss.MapNumber,
                boss.BossMonsterNumber,
                position,
                boss.BossName,
                now,
                expiresAtUtc);
        }

        return selected;
    }

    /// <summary>
    /// Selects up to <see cref="WorldBossRaidConfiguration.MaxParticipatingBots"/> eligible bots.
    /// </summary>
    /// <param name="bots">The candidate bots.</param>
    /// <param name="boss">The boss definition of the raid.</param>
    /// <param name="configuration">The raid configuration.</param>
    /// <returns>The selected bots.</returns>
    public static IReadOnlyList<BotPlayer> SelectEligibleBots(
        IEnumerable<BotPlayer> bots,
        WorldBossDefinition boss,
        WorldBossRaidConfiguration configuration)
    {
        var maxBots = configuration.GetEffectiveMaxParticipatingBots();
        if (maxBots <= 0 || bots is null)
        {
            return [];
        }

        var eligible = bots.Where(bot => IsEligible(bot, boss, out _)).ToList();
        for (var i = eligible.Count - 1; i > 0; i--)
        {
            var j = Rand.NextInt(0, i + 1);
            (eligible[i], eligible[j]) = (eligible[j], eligible[i]);
        }

        return eligible.Take(maxBots).ToList();
    }

    /// <summary>
    /// Determines whether the specified bot may take part in the world boss raid.
    /// </summary>
    /// <param name="bot">The bot.</param>
    /// <param name="boss">The boss definition of the raid.</param>
    /// <param name="reason">The reason when the bot is not eligible.</param>
    /// <returns><c>true</c> when the bot is eligible; otherwise, <c>false</c>.</returns>
    public static bool IsEligible(BotPlayer? bot, WorldBossDefinition? boss, out string reason)
    {
        if (bot is null || boss is null)
        {
            reason = "bot or boss definition is missing";
            return false;
        }

        if (bot.CurrentMiniGame is not null)
        {
            reason = "it is inside a mini game";
            return false;
        }

        if (bot.SelectedCharacter?.IsStoreOpened == true || bot.MarketShift is not null)
        {
            reason = "it has an open personal store";
            return false;
        }

        var level = (int)(bot.Attributes?[Stats.Level] ?? 0);
        if (level < boss.MinimumLevel)
        {
            reason = $"level {level} is below the minimum of {boss.MinimumLevel}";
            return false;
        }

        var botConfiguration = BotFeaturePlugIn.GetConfiguration(bot.GameContext);
        if (botConfiguration is not null)
        {
            var mapDefinition = bot.GameContext.Configuration.Maps.FirstOrDefault(map => map.Number == boss.MapNumber);
            if (botConfiguration.IsMapForbidden(mapDefinition)
                || (mapDefinition is null && botConfiguration.MapsForbiddenForBots?.Any(map => map.Number == boss.MapNumber) == true))
            {
                reason = "the boss map is forbidden for bots";
                return false;
            }
        }

        reason = string.Empty;
        return true;
    }

    /// <summary>
    /// Clears the raid objective of all bots of the specified game context.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    public static void ClearRaidBots(IGameContext gameContext)
        => ClearRaidBots(BotFeaturePlugIn.GetBots(gameContext));

    /// <summary>
    /// Clears the raid objective of the specified bots.
    /// </summary>
    /// <param name="bots">The bots.</param>
    public static void ClearRaidBots(IEnumerable<BotPlayer>? bots)
    {
        if (bots is null)
        {
            return;
        }

        foreach (var bot in bots)
        {
            if (bot.WorldBossRaidObjective is not null)
            {
                bot.WorldBossRaidObjective = null;
            }
        }
    }
}
