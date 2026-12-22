// <copyright file="AddCustomItemsAllClassesUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.CustomItems;
using MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Items;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// This update adds the custom armor sets and wings (capes) of the Dark Wizard, Fairy Elf, Magic Gladiator,
/// Dark Lord, Summoner and Rage Fighter.
/// </summary>
[PlugIn]
[Display(Name = nameof(PlugInResources.AddCustomItemsAllClassesUpdatePlugIn_Name), Description = nameof(PlugInResources.AddCustomItemsAllClassesUpdatePlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("B1BBADB0-7790-4C9E-ACFE-297F8B7C1764")]
public class AddCustomItemsAllClassesUpdatePlugIn : UpdatePlugInBase
{
    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override string Name => PlugInResources.AddCustomItemsAllClassesUpdatePlugIn_Name;

    /// <inheritdoc />
    public override string Description => PlugInResources.AddCustomItemsAllClassesUpdatePlugIn_Description;

    /// <inheritdoc />
    public override bool IsMandatory => false;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 22, 18, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    public override IEnumerable<UpdateDependency> DependsOn => [typeof(AddCustomItemsDkUpdatePlugIn).GUID];

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        new CustomItems(context, gameConfiguration).InitializeBatch(2);

        if (WorldBossRaidConfigurationAccess.Get(gameConfiguration) is { } stored
            && stored.Configuration.Bosses.FirstOrDefault(b => b.BossMonsterNumber == WorldBossRaidConfiguration.KundunMonsterNumber) is { } boss)
        {
            if (boss.ItemRewards.Count == 0)
            {
                // Batch 2 ran before the defaults update: give the full default set, so the defaults update doesn't skip the non-empty list.
                boss.ItemRewards = WorldBossRaidConfigurationAccess.OfExistingItems(gameConfiguration, WorldBossRaidConfiguration.CreateKundunItemRewards());
                WorldBossRaidConfigurationAccess.Set(stored.PlugInConfiguration, stored.Configuration);
                return ValueTask.CompletedTask;
            }

            var batch2 = CustomItemNumbers.AllCustomItems
                .Where(key => !(key.Group is >= 7 and <= 11 && key.Number == CustomItemNumbers.ArmorNumber)
                    && key != (12, CustomItemNumbers.WingNumber)
                    && key != (13, CustomItemNumbers.PetNumber)
                    && !CustomItemNumbers.EarringNumbers.Contains(key))
                .ToList();
            if (!boss.ItemRewards.Any(r => batch2.Contains((r.ItemGroup, r.ItemNumber))))
            {
                boss.ItemRewards = [.. boss.ItemRewards, .. WorldBossRaidConfigurationAccess.OfExistingItems(gameConfiguration, WorldBossRaidConfiguration.CreateItemRewards(batch2))];
                WorldBossRaidConfigurationAccess.Set(stored.PlugInConfiguration, stored.Configuration);
            }
        }

        return ValueTask.CompletedTask;
    }
}
