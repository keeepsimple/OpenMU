// <copyright file="CatalogReadOperations.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations;

using System.Text.Json.Nodes;
using System.Threading;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.Persistence;

/// <summary>Reads bounded dropdown catalogs of the game configuration for the GM tool.</summary>
/// <param name="configurations">The configuration data source.</param>
public sealed class CatalogReadOperations(IDataSource<GameConfiguration> configurations)
{
    /// <summary>Lists the configured maps ordered by their client number.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The map catalog.</returns>
    [AdminOperation(MUnique.OpenMU.Persistence.AdminAuth.AdminRole.Viewer)]
    [NotExposedToAgents("GM tool REST API only; agents read configuration objects through config_query.")]
    public async ValueTask<JsonObject> MapsAsync(CancellationToken cancellationToken)
    {
        var configuration = await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        var items = configuration.Maps
            .OrderBy(m => m.Number)
            .Take(AdminReadResult.MaximumRows)
            .Select(m => new
            {
                id = m.GetId(),
                number = m.Number,
                name = m.Name.ValueInNeutralLanguage,
                isActive = m.IsActive,
                expMultiplier = m.ExpMultiplier,
            });
        return AdminReadResult.From(new { items });
    }

    /// <summary>Lists the configured character classes ordered by client number.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The class catalog.</returns>
    [AdminOperation(MUnique.OpenMU.Persistence.AdminAuth.AdminRole.Viewer)]
    [NotExposedToAgents("GM tool REST API only; agents read configuration objects through config_query.")]
    public async ValueTask<JsonObject> ClassesAsync(CancellationToken cancellationToken)
    {
        var configuration = await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        var items = configuration.CharacterClasses
            .OrderBy(c => c.Number)
            .Take(AdminReadResult.MaximumRows)
            .Select(c => new
            {
                id = c.GetId(),
                number = c.Number,
                name = c.Name.ValueInNeutralLanguage,
                isActive = c.IsActive,
                isMasterClass = c.IsMasterClass,
                canGetCreated = c.CanGetCreated,
                nextGenerationClassNumber = c.NextGenerationClass?.Number,
            });
        return AdminReadResult.From(new { items });
    }

    /// <summary>Lists item definitions with their dimensions, limits and selectable options for the item builder.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The item catalog.</returns>
    [AdminOperation(MUnique.OpenMU.Persistence.AdminAuth.AdminRole.Viewer)]
    [NotExposedToAgents("GM tool REST API only; agents read configuration objects through config_query.")]
    public async ValueTask<JsonObject> ItemsAsync(CancellationToken cancellationToken)
    {
        var configuration = await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        var items = configuration.Items
            .OrderBy(i => i.Group)
            .ThenBy(i => i.Number)
            .Take(AdminReadResult.MaximumRows * 5)
            .Select(i => new
            {
                id = i.GetId(),
                group = i.Group,
                number = i.Number,
                name = i.Name.ValueInNeutralLanguage,
                width = i.Width,
                height = i.Height,
                maximumItemLevel = i.MaximumItemLevel,
                maximumSockets = i.MaximumSockets,
                hasSkill = i.Skill is not null,
                possibleOptions = i.PossibleItemOptions
                    .SelectMany(definition => definition.PossibleOptions)
                    .Select(o => new
                    {
                        number = o.Number,
                        optionType = o.OptionType?.Name.ValueInNeutralLanguage ?? string.Empty,
                        description = o.PowerUpDefinition?.TargetAttribute?.Designation ?? o.PowerUpDefinition?.ToString() ?? string.Empty,
                        isFixedOption = o.IsFixedOption(),
                        maxLevel = o.IsFixedOption() ? 0 : Math.Max(1, o.LevelDependentOptions.Count == 0 ? 0 : o.LevelDependentOptions.Max(l => l.Level)),
                    }),
                ancientSets = i.PossibleItemSetGroups
                    .SelectMany(g => g.Items)
                    .Where(setItem => setItem.ItemDefinition == i)
                    .Select(setItem => setItem.AncientSetDiscriminator)
                    .Where(discriminator => discriminator != 0)
                    .Distinct()
                    .OrderBy(discriminator => discriminator),
            });
        return AdminReadResult.From(new { items });
    }
}
