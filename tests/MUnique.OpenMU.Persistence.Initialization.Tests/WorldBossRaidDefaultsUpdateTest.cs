// <copyright file="WorldBossRaidDefaultsUpdateTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;
using MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;
using MUnique.OpenMU.Persistence.Initialization.Updates;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests <see cref="UpdateWorldBossRaidDefaultsUpdatePlugIn"/>.
/// </summary>
[TestFixture]
internal class WorldBossRaidDefaultsUpdateTest
{
    /// <summary>
    /// Tests that the old defaults are replaced by the new ones.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task OldDefaultsAreUpdatedAsync()
    {
        var (context, configuration, plugInConfiguration) = await CreateAsync().ConfigureAwait(false);
        using var _ = context;
        Store(plugInConfiguration, CreateOldDefault());

        await new UpdateWorldBossRaidDefaultsUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false);

        var result = plugInConfiguration.GetConfiguration<WorldBossRaidConfiguration>(null)!;
        Assert.That(result.Timetable, Is.EqualTo(WorldBossRaidConfiguration.CreateDefault().Timetable));
        Assert.That(result.Bosses.ToDictionary(b => b.BossMonsterNumber, b => b.SpawnWeight), Is.EqualTo(new Dictionary<ushort, int> { [44] = 40, [49] = 25, [59] = 20, [459] = 10, [275] = 5 }));
        Assert.That(result.Bosses.Single(b => b.BossMonsterNumber == 275).ItemRewards, Has.Count.EqualTo(7));
    }

    /// <summary>
    /// Tests that customized values are not touched.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task CustomizedValuesAreKeptAsync()
    {
        var (context, configuration, plugInConfiguration) = await CreateAsync().ConfigureAwait(false);
        using var _ = context;
        var custom = CreateOldDefault();
        custom.Timetable = [new TimeOnly(12, 0)];
        custom.Bosses.Single(b => b.BossMonsterNumber == 44).SpawnWeight = 77;
        var kundun = custom.Bosses.Single(b => b.BossMonsterNumber == 275);
        kundun.SpawnWeight = 3;
        kundun.ItemRewards = [new WorldBossItemReward { ItemGroup = 14, ItemNumber = 13, Chance = 1, MaximumRank = 1 }];
        Store(plugInConfiguration, custom);

        await new UpdateWorldBossRaidDefaultsUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false);

        var result = plugInConfiguration.GetConfiguration<WorldBossRaidConfiguration>(null)!;
        Assert.That(result.Timetable, Is.EqualTo(new[] { new TimeOnly(12, 0) }));
        Assert.That(result.Bosses.Single(b => b.BossMonsterNumber == 44).SpawnWeight, Is.EqualTo(77));
        Assert.That(result.Bosses.Single(b => b.BossMonsterNumber == 49).SpawnWeight, Is.EqualTo(25), "untouched weight of 100 is still updated");
        Assert.That(result.Bosses.Single(b => b.BossMonsterNumber == 275).SpawnWeight, Is.EqualTo(3));
        Assert.That(result.Bosses.Single(b => b.BossMonsterNumber == 275).ItemRewards.Select(r => r.ItemGroup), Is.EqualTo(new byte[] { 14 }));
    }

    /// <summary>
    /// Tests that a missing plugin configuration or custom configuration doesn't crash the update.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task MissingConfigurationIsIgnoredAsync()
    {
        var (context, configuration, plugInConfiguration) = await CreateAsync().ConfigureAwait(false);
        using var _ = context;
        var update = new UpdateWorldBossRaidDefaultsUpdatePlugIn();

        plugInConfiguration.CustomConfiguration = null;
        Assert.DoesNotThrowAsync(async () => await update.ApplyUpdateAsync(context, configuration).ConfigureAwait(false));
        Assert.That(plugInConfiguration.CustomConfiguration, Is.Null);

        configuration.PlugInConfigurations.Remove(plugInConfiguration);
        Assert.DoesNotThrowAsync(async () => await update.ApplyUpdateAsync(context, configuration).ConfigureAwait(false));
    }

    private static WorldBossRaidConfiguration CreateOldDefault()
    {
        var old = WorldBossRaidConfiguration.CreateDefault();
        old.Timetable = PeriodicTaskConfiguration.GenerateTimeSequence(TimeSpan.FromHours(4), new TimeOnly(0, 0)).ToList();
        foreach (var boss in old.Bosses)
        {
            boss.SpawnWeight = 100;
        }

        old.Bosses.Single(b => b.BossMonsterNumber == 275).ItemRewards = [];
        return old;
    }

    private static void Store(PlugInConfiguration plugInConfiguration, WorldBossRaidConfiguration configuration)
        => plugInConfiguration.SetConfiguration(configuration, null);

    private static async Task<(IContext Context, GameConfiguration Configuration, PlugInConfiguration PlugInConfiguration)> CreateAsync()
    {
        var provider = new InMemoryPersistenceContextProvider();
        await new VersionSeasonSix.DataInitialization(provider, new NullLoggerFactory()).CreateInitialDataAsync(1, true).ConfigureAwait(false);
        var context = provider.CreateNewContext();
        var configuration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).First();
        return (context, configuration, configuration.PlugInConfigurations.Single(c => c.TypeId == typeof(WorldBossRaidPlugIn).GUID));
    }
}
