// <copyright file="UpdateWorldBossRaidDefaultsUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;
using MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// This update brings the new defaults of the world boss raid (hourly timetable, rarer high bosses,
/// custom item rewards of Kundun) to databases which still have the old defaults.
/// Values which were customized by the admin are left untouched.
/// </summary>
[PlugIn]
[Display(Name = nameof(PlugInResources.UpdateWorldBossRaidDefaultsUpdatePlugIn_Name), Description = nameof(PlugInResources.UpdateWorldBossRaidDefaultsUpdatePlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("EC250F2A-EFE1-4532-A86C-4B51F74E0FF0")]
public class UpdateWorldBossRaidDefaultsUpdatePlugIn : UpdatePlugInBase
{
    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override string Name => PlugInResources.UpdateWorldBossRaidDefaultsUpdatePlugIn_Name;

    /// <inheritdoc />
    public override string Description => PlugInResources.UpdateWorldBossRaidDefaultsUpdatePlugIn_Description;

    /// <inheritdoc />
    public override bool IsMandatory => false;

    /// <inheritdoc />
    public override IEnumerable<UpdateDependency> DependsOn => [typeof(AddCustomItemsDkUpdatePlugIn).GUID];

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 22, 13, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (gameConfiguration.PlugInConfigurations.FirstOrDefault(c => c.TypeId == typeof(WorldBossRaidPlugIn).GUID) is not { } plugInConfiguration
            || plugInConfiguration.GetConfiguration<WorldBossRaidConfiguration>(null) is not { } configuration)
        {
            return ValueTask.CompletedTask;
        }

        var defaults = WorldBossRaidConfiguration.CreateDefault();
        var oldTimetable = PeriodicTaskConfiguration.GenerateTimeSequence(TimeSpan.FromHours(4), new TimeOnly(0, 0));
        if (configuration.Timetable.SequenceEqual(oldTimetable))
        {
            configuration.Timetable = defaults.Timetable;
        }

        foreach (var boss in configuration.Bosses)
        {
            var defaultBoss = defaults.Bosses.FirstOrDefault(b => b.BossMonsterNumber == boss.BossMonsterNumber);
            if (defaultBoss is null)
            {
                continue;
            }

            if (boss.SpawnWeight == 100)
            {
                boss.SpawnWeight = defaultBoss.SpawnWeight;
            }

            if (boss.ItemRewards.Count == 0)
            {
                boss.ItemRewards = defaultBoss.ItemRewards;
            }
        }

        plugInConfiguration.SetConfiguration(configuration, null);
        return ValueTask.CompletedTask;
    }
}
