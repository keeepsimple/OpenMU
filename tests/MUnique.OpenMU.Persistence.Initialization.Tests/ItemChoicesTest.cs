// <copyright file="ItemChoicesTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.Administration;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence.InMemory;

/// <summary>
/// Tests that the item choices are what <see cref="GameMasterItemFactory.IsValid"/> accepts.
/// </summary>
[TestFixture]
internal class ItemChoicesTest
{
    private IContext _context = null!;
    private GameConfiguration _configuration = null!;

    /// <summary>
    /// Creates the full Season 6 configuration once, because it takes a while.
    /// </summary>
    /// <returns>The task.</returns>
    [OneTimeSetUp]
    public async Task SetUpAsync()
    {
        var provider = new InMemoryPersistenceContextProvider();
        await new VersionSeasonSix.DataInitialization(provider, new NullLoggerFactory()).CreateInitialDataAsync(1, true).ConfigureAwait(false);
        this._context = provider.CreateNewContext();
        this._configuration = (await this._context.GetAsync<GameConfiguration>().ConfigureAwait(false)).First();
    }

    /// <summary>
    /// Disposes the context.
    /// </summary>
    [OneTimeTearDown]
    public void TearDown() => this._context.Dispose();

    /// <summary>
    /// Tests, for every item, that the validation accepts exactly the offered choices.
    /// </summary>
    [Test]
    public void ChoicesMatchValidation()
    {
        var mismatches = new List<string>();
        foreach (var item in this._configuration.Items)
        {
            var choices = GameMasterItemFactory.GetChoices(item);
            var name = $"{item.Group}/{item.Number} {item.Name.ValueInNeutralLanguage}";
            var fixedMask = choices.FixedOptions.Aggregate(0, (mask, o) => mask | o.Value);
            var excellentMask = choices.ExcellentOptions.Aggregate(0, (mask, o) => mask | o.Value);
            var sets = choices.AncientSets.Select(s => s.Value).ToHashSet();
            var baseSpecification = new ItemSpecification((byte)item.Group, item.Number);

            void Check(string what, ItemSpecification specification, bool expected)
            {
                if (GameMasterItemFactory.IsValid(item, specification) != expected)
                {
                    mismatches.Add($"{name}: {what} expected valid={expected}");
                }
            }

            for (var value = 0; value <= byte.MaxValue; value++)
            {
                var b = (byte)value;
                var optionExpected = value == 0
                    || choices.OptionLevels.Contains(b)
                    || (fixedMask != 0 && (value & ~fixedMask) == 0);
                Check($"OptionLevel {value}", baseSpecification with { OptionLevel = b }, optionExpected);
                Check($"ExcellentOptions {value}", baseSpecification with { ExcellentOptions = b }, (value & ~excellentMask) == 0);
                Check($"AncientSet {value}", baseSpecification with { AncientSet = b }, value == 0 || sets.Contains(b));
            }

            Check("Skill", baseSpecification with { Skill = true }, choices.HasSkill);
            Check("Luck", baseSpecification with { Luck = true }, choices.HasLuck);
            Check("MaximumLevel", baseSpecification with { Level = choices.MaximumLevel }, true);
            if (choices.MaximumLevel < byte.MaxValue)
            {
                Check("MaximumLevel + 1", baseSpecification with { Level = (byte)(choices.MaximumLevel + 1) }, false);
            }

            if (choices.FixedOptions.Count > 0 && choices.OptionLevels.Count > 0)
            {
                mismatches.Add($"{name}: has fixed options and option levels");
            }

            if (!choices.OptionLevels.SequenceEqual(choices.OptionLevels.Distinct().Order()))
            {
                mismatches.Add($"{name}: option levels are not unique and ascending");
            }
        }

        Assert.That(mismatches, Is.Empty, string.Join(Environment.NewLine, mismatches.Take(30)));
    }

    /// <summary>
    /// Tests that the Dinorant offers fixed options instead of option levels.
    /// </summary>
    [Test]
    public void DinorantHasFixedOptions()
    {
        var choices = GameMasterItemFactory.GetChoices(this.Find(13, 3));

        Assert.That(choices.FixedOptions, Is.Not.Empty);
        Assert.That(choices.OptionLevels, Is.Empty);
    }

    /// <summary>
    /// Tests that an earring has nothing to choose.
    /// </summary>
    [Test]
    public void EarringHasNoOptions()
    {
        var choices = GameMasterItemFactory.GetChoices(this.Find(13, 191));

        Assert.That(choices.MaximumLevel, Is.Zero);
        Assert.That(choices.OptionLevels, Is.Empty);
        Assert.That(choices.FixedOptions, Is.Empty);
        Assert.That(choices.ExcellentOptions, Is.Empty);
        Assert.That(choices.AncientSets, Is.Empty);
        Assert.That(choices.HasSkill, Is.False);
        Assert.That(choices.HasLuck, Is.False);
    }

    private ItemDefinition Find(byte group, short number)
        => this._configuration.Items.Single(i => i.Group == group && i.Number == number);
}
