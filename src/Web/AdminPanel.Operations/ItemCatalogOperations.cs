// <copyright file="ItemCatalogOperations.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations;

using System.Text.Json.Nodes;
using System.Threading;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.Administration;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.AdminAuth;

/// <summary>Lists the items with the choices which a game master can give them.</summary>
/// <param name="configurations">The configuration data source.</param>
/// <param name="persistence">The persistence context provider.</param>
public sealed class ItemCatalogOperations(IDataSource<GameConfiguration> configurations, IPersistenceContextProvider persistence)
{
    /// <summary>The maximum number of items in one response.</summary>
    internal const int PageSize = 50;

    private const int MaximumReadAttempts = 3;

    /// <summary>Searches the items by name in any language, or by their <c>group/number</c>.</summary>
    /// <param name="search">The search text; empty returns the first items.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Up to 50 items, ordered by group and number, with the count of all matches.</returns>
    [AdminOperation(AdminRole.Viewer)]
    [NotExposedToAgents("Agents read items with config_query and give them with the live game tools.")]
    public async ValueTask<JsonObject> SearchAsync(string? search, CancellationToken cancellationToken)
    {
        var text = search?.Trim();
        using var read = new ConfigurationReadScope();
        await read.LoadAsync(persistence, configurations, cancellationToken).ConfigureAwait(false);
        for (var attempt = 1; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return Search(read.Configuration, text);
            }
            catch (InvalidOperationException) when (attempt < MaximumReadAttempts)
            {
                // The collection changed while it was enumerated, so the whole projection starts again.
            }
        }
    }

    private static JsonObject Search(GameConfiguration configuration, string? text)
    {
        var matches = configuration.Items.Where(i => Matches(i, text))
            .OrderBy(i => i.Group).ThenBy(i => i.Number)
            .ToList();
        var items = matches.Take(PageSize).Select(Project).ToList();
        return AdminReadResult.From(new { items, total = matches.Count, offset = 0, limit = PageSize });
    }

    private static bool Matches(ItemDefinition item, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        return $"{item.Group}/{item.Number}" == text
            || item.Name.GetTranslations().Any(t => t.Value.Contains(text, StringComparison.OrdinalIgnoreCase))
            || item.Name.ValueInNeutralLanguage.Contains(text, StringComparison.OrdinalIgnoreCase);
    }

    private static object Project(ItemDefinition item)
    {
        var choices = GameMasterItemFactory.GetChoices(item);
        return new
        {
            group = item.Group,
            number = item.Number,
            name = item.Name.ValueInNeutralLanguage,
            width = item.Width,
            height = item.Height,
            maximumLevel = choices.MaximumLevel,
            hasSkill = choices.HasSkill,
            hasLuck = choices.HasLuck,
            optionLevels = choices.OptionLevels,
            fixedOptions = choices.FixedOptions,
            excellentOptions = choices.ExcellentOptions,
            ancientSets = choices.AncientSets,
        };
    }
}
