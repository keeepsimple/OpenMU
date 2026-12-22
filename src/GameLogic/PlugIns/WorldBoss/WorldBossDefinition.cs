// <copyright file="WorldBossDefinition.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;

/// <summary>
/// Describes one entry of the rotating world boss schedule.
/// </summary>
public class WorldBossDefinition
{
    /// <summary>
    /// Gets or sets the monster number of the boss.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossDefinition_BossMonsterNumber_Name), Order = 100)]
    public ushort BossMonsterNumber { get; set; }

    /// <summary>
    /// Gets or sets the display name of the boss, shown in the raid HUD.
    /// When empty, the designation of the monster definition is used.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossDefinition_BossName_Name), Order = 101)]
    public string BossName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the number of the map where the boss spawns.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossDefinition_MapNumber_Name), Order = 102)]
    public ushort MapNumber { get; set; }

    /// <summary>
    /// Gets or sets the X coordinate where the boss spawns.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossDefinition_PosX_Name), Order = 103)]
    public byte PosX { get; set; }

    /// <summary>
    /// Gets or sets the Y coordinate where the boss spawns.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossDefinition_PosY_Name), Order = 104)]
    public byte PosY { get; set; }

    /// <summary>
    /// Gets or sets the multiplier applied to the maximum health of the boss, so that a whole server
    /// can fight it over several minutes.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossDefinition_HealthMultiplier_Name), Order = 105)]
    public float HealthMultiplier { get; set; } = 10.0f;

    /// <summary>
    /// Gets or sets the minimum character level a player needs to follow the boss with <c>/worldboss go</c>
    /// and a bot needs to be assigned to the raid.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossDefinition_MinimumLevel_Name), Order = 106)]
    public int MinimumLevel { get; set; }

    /// <summary>
    /// Gets or sets the relative chance that this boss is picked for a raid. Lower values make the boss rarer;
    /// zero or less disables it. When all bosses share the same weight, they simply rotate in order.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossDefinition_SpawnWeight_Name), Order = 107)]
    public int SpawnWeight { get; set; } = 100;

    /// <summary>
    /// Gets or sets the items which top-ranked players may receive after a raid against this boss.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossDefinition_ItemRewards_Name), Order = 108)]
    public IList<WorldBossItemReward> ItemRewards { get; set; } = [];
}
