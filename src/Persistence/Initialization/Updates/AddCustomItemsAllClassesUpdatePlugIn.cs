// <copyright file="AddCustomItemsAllClassesUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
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
        return ValueTask.CompletedTask;
    }
}
