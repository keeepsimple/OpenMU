// <copyright file="AddCustomItemsDkUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Items;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// This update adds the custom Dragon Knight items: the Celestial Dragon armor set,
/// the Wing of Celestial Dragon and the Celestial Spirit pet.
/// </summary>
[PlugIn]
[Display(Name = nameof(PlugInResources.AddCustomItemsDkUpdatePlugIn_Name), Description = nameof(PlugInResources.AddCustomItemsDkUpdatePlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("5B0E2B6C-3C0F-4E6D-9C0B-7A4F1D2E8A31")]
public class AddCustomItemsDkUpdatePlugIn : UpdatePlugInBase
{
    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override string Name => PlugInResources.AddCustomItemsDkUpdatePlugIn_Name;

    /// <inheritdoc />
    public override string Description => PlugInResources.AddCustomItemsDkUpdatePlugIn_Description;

    /// <inheritdoc />
    public override bool IsMandatory => false;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        new CustomItems(context, gameConfiguration).InitializeBatch(1);
        return ValueTask.CompletedTask;
    }
}
