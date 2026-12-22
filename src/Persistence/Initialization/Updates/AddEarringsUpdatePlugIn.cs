// <copyright file="AddEarringsUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Items;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// This update adds the earring slot type and the three custom earrings.
/// </summary>
[PlugIn]
[Display(Name = nameof(PlugInResources.AddEarringsUpdatePlugIn_Name), Description = nameof(PlugInResources.AddEarringsUpdatePlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("DDCE000C-D5DF-4E2D-97E6-1D89BFDABAD7")]
public class AddEarringsUpdatePlugIn : UpdatePlugInBase
{
    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override string Name => PlugInResources.AddEarringsUpdatePlugIn_Name;

    /// <inheritdoc />
    public override string Description => PlugInResources.AddEarringsUpdatePlugIn_Description;

    /// <inheritdoc />
    public override bool IsMandatory => false;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 22, 20, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    public override IEnumerable<UpdateDependency> DependsOn => [typeof(AddCustomItemsAllClassesUpdatePlugIn).GUID];

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        new Earrings(context, gameConfiguration).Initialize();

        if (WorldBossRaidConfigurationAccess.Get(gameConfiguration) is { } stored)
        {
            var changed = false;
            foreach (var boss in stored.Configuration.Bosses)
            {
                var missing = WorldBossRaidConfigurationAccess.OfExistingItems(gameConfiguration, WorldBossRaidConfiguration.CreateEarringRewards(boss.BossMonsterNumber))
                    .Where(r => !boss.ItemRewards.Any(e => e.ItemGroup == r.ItemGroup && e.ItemNumber == r.ItemNumber))
                    .ToList();
                if (missing.Count > 0)
                {
                    boss.ItemRewards = [.. boss.ItemRewards, .. missing];
                    changed = true;
                }
            }

            if (changed)
            {
                WorldBossRaidConfigurationAccess.Set(stored.PlugInConfiguration, stored.Configuration);
            }
        }

        return ValueTask.CompletedTask;
    }
}
