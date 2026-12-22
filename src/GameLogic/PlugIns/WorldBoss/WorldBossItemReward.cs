// <copyright file="WorldBossItemReward.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;

/// <summary>
/// Describes an item which a top-ranked player may receive after a world boss raid.
/// </summary>
public class WorldBossItemReward
{
    /// <summary>
    /// Gets or sets the group of the item definition.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossItemReward_ItemGroup_Name), Order = 100)]
    public byte ItemGroup { get; set; }

    /// <summary>
    /// Gets or sets the number of the item definition.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossItemReward_ItemNumber_Name), Order = 101)]
    public short ItemNumber { get; set; }

    /// <summary>
    /// Gets or sets the level of the rewarded item.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossItemReward_ItemLevel_Name), Order = 102)]
    public byte ItemLevel { get; set; }

    /// <summary>
    /// Gets or sets the chance (0 to 1) that an eligible player receives the item.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossItemReward_Chance_Name), Order = 103)]
    public double Chance { get; set; }

    /// <summary>
    /// Gets or sets the highest (1-based, inclusive) damage rank which is eligible for the item.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossItemReward_MaximumRank_Name), Order = 104)]
    public int MaximumRank { get; set; }
}
