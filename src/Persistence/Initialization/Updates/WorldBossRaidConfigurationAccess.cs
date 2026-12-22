// <copyright file="WorldBossRaidConfigurationAccess.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Reads and writes the stored configuration of the <see cref="WorldBossRaidPlugIn"/> in updates.
/// The default configuration of a new database is stored with reference metadata, so a reference handler is required to read it.
/// </summary>
internal static class WorldBossRaidConfigurationAccess
{
    private static readonly ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler ReferenceHandler = new();

    /// <summary>
    /// Gets the stored plugin configuration and its deserialized raid configuration.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <returns>The stored configurations, or <c>null</c> if there's none.</returns>
    public static (PlugInConfiguration PlugInConfiguration, WorldBossRaidConfiguration Configuration)? Get(GameConfiguration gameConfiguration)
    {
        if (gameConfiguration.PlugInConfigurations.FirstOrDefault(c => c.TypeId == typeof(WorldBossRaidPlugIn).GUID) is { } plugInConfiguration
            && plugInConfiguration.GetConfiguration<WorldBossRaidConfiguration>(ReferenceHandler) is { } configuration)
        {
            return (plugInConfiguration, configuration);
        }

        return null;
    }

    /// <summary>
    /// Stores the raid configuration.
    /// </summary>
    /// <param name="plugInConfiguration">The plugin configuration.</param>
    /// <param name="configuration">The raid configuration.</param>
    public static void Set(PlugInConfiguration plugInConfiguration, WorldBossRaidConfiguration configuration)
        => plugInConfiguration.SetConfiguration(configuration, ReferenceHandler);

    /// <summary>
    /// Filters the rewards to those whose item definition exists in the game configuration.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="rewards">The rewards.</param>
    /// <returns>The rewards of existing items.</returns>
    public static List<WorldBossItemReward> OfExistingItems(GameConfiguration gameConfiguration, IEnumerable<WorldBossItemReward> rewards)
        => rewards.Where(r => gameConfiguration.Items.Any(i => i.Group == r.ItemGroup && i.Number == r.ItemNumber)).ToList();
}
