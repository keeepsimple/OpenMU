// <copyright file="WorldBossRaidDefaultsUpdateTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.CustomItems;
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

        var result = plugInConfiguration.GetConfiguration<WorldBossRaidConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;
        Assert.That(result.Timetable, Is.EqualTo(WorldBossRaidConfiguration.CreateDefault().Timetable));
        Assert.That(result.Bosses.ToDictionary(b => b.BossMonsterNumber, b => b.SpawnWeight), Is.EqualTo(new Dictionary<ushort, int> { [44] = 40, [49] = 25, [59] = 20, [459] = 10, [275] = 5 }));
        Assert.That(result.Bosses.Single(b => b.BossMonsterNumber == 275).ItemRewards, Has.Count.EqualTo(43));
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

        var result = plugInConfiguration.GetConfiguration<WorldBossRaidConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;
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

    /// <summary>
    /// Tests that batch 2 rewards (without the earrings, which have their own update) are appended to Kundun when he only has batch 1 rewards.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task Batch2RewardsAreAppendedAsync()
    {
        var (context, configuration, plugInConfiguration) = await CreateAsync().ConfigureAwait(false);
        using var _ = context;
        var old = WorldBossRaidConfiguration.CreateDefault();
        var batch1 = old.Bosses.Single(b => b.BossMonsterNumber == 275).ItemRewards.Where(r => r.ItemNumber is CustomItemNumbers.ArmorNumber or CustomItemNumbers.WingNumber or CustomItemNumbers.PetNumber).ToList();
        old.Bosses.Single(b => b.BossMonsterNumber == 275).ItemRewards = batch1;
        Store(plugInConfiguration, old);

        await new AddCustomItemsAllClassesUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false);

        var rewards = plugInConfiguration.GetConfiguration<WorldBossRaidConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!.Bosses.Single(b => b.BossMonsterNumber == 275).ItemRewards;
        Assert.That(batch1, Has.Count.EqualTo(7));
        Assert.That(rewards.Select(r => (r.ItemGroup, r.ItemNumber)), Is.EquivalentTo(KundunItems.Where(k => !CustomItemNumbers.EarringNumbers.Contains(k))));
        Assert.That(rewards.Single(r => r is { ItemGroup: 8, ItemNumber: CustomItemNumbers.DarkWizardArmorNumber }), Has.Property(nameof(WorldBossItemReward.Chance)).EqualTo(0.06));
        Assert.That(rewards.Single(r => r is { ItemGroup: 12, ItemNumber: CustomItemNumbers.DarkWizardWingNumber }), Has.Property(nameof(WorldBossItemReward.MaximumRank)).EqualTo(1));
    }

    /// <summary>
    /// Tests that Kundun's rewards are not touched if he already has a batch 2 reward.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ExistingBatch2RewardKeepsRewardsAsync()
    {
        var (context, configuration, plugInConfiguration) = await CreateAsync().ConfigureAwait(false);
        using var _ = context;
        var old = WorldBossRaidConfiguration.CreateDefault();
        old.Bosses.Single(b => b.BossMonsterNumber == 275).ItemRewards =
        [
            new WorldBossItemReward { ItemGroup = 8, ItemNumber = CustomItemNumbers.DarkWizardArmorNumber, Chance = 0.5, MaximumRank = 1 },
        ];
        Store(plugInConfiguration, old);

        await new AddCustomItemsAllClassesUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false);

        var rewards = plugInConfiguration.GetConfiguration<WorldBossRaidConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!.Bosses.Single(b => b.BossMonsterNumber == 275).ItemRewards;
        Assert.That(rewards, Has.Count.EqualTo(1));
        Assert.That(rewards[0].Chance, Is.EqualTo(0.5));
    }

    /// <summary>
    /// Tests that a missing configuration doesn't crash the batch 2 update.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task Batch2WithoutConfigurationDoesNotCrashAsync()
    {
        var (context, configuration, plugInConfiguration) = await CreateAsync().ConfigureAwait(false);
        using var _ = context;
        var update = new AddCustomItemsAllClassesUpdatePlugIn();

        plugInConfiguration.CustomConfiguration = null;
        Assert.DoesNotThrowAsync(async () => await update.ApplyUpdateAsync(context, configuration).ConfigureAwait(false));
        Assert.That(plugInConfiguration.CustomConfiguration, Is.Null);

        configuration.PlugInConfigurations.Remove(plugInConfiguration);
        Assert.DoesNotThrowAsync(async () => await update.ApplyUpdateAsync(context, configuration).ConfigureAwait(false));
    }

    /// <summary>
    /// Tests that applying batch 2 before the defaults update still ends with all rewards when Kundun had none.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task Batch2ThenDefaultsGivesAllRewardsAsync()
    {
        var (context, configuration, plugInConfiguration) = await CreateAsync().ConfigureAwait(false);
        using var _ = context;
        Store(plugInConfiguration, CreateOldDefault());

        await new AddCustomItemsAllClassesUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false);
        await new UpdateWorldBossRaidDefaultsUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false);

        var rewards = plugInConfiguration.GetConfiguration<WorldBossRaidConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!.Bosses.Single(b => b.BossMonsterNumber == WorldBossRaidConfiguration.KundunMonsterNumber).ItemRewards;
        Assert.That(rewards.Select(r => (r.ItemGroup, r.ItemNumber)), Is.EquivalentTo(KundunItems));
    }

    /// <summary>
    /// Tests that rewards are only added for items which exist in the configuration.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task RewardsOnlyForExistingItemsAsync()
    {
        var (context, configuration, plugInConfiguration) = await CreateAsync().ConfigureAwait(false);
        using var _ = context;
        var batch2 = CustomItemNumbers.AllCustomItems
            .Where(key => !(key.Group is >= 7 and <= 11 && key.Number == CustomItemNumbers.ArmorNumber)
                && key != (12, CustomItemNumbers.WingNumber)
                && key != (13, CustomItemNumbers.PetNumber))
            .ToList();
        foreach (var item in configuration.Items.Where(i => batch2.Contains((i.Group, i.Number))).ToList())
        {
            configuration.Items.Remove(item);
        }

        Store(plugInConfiguration, CreateOldDefault());

        await new UpdateWorldBossRaidDefaultsUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false);

        var rewards = plugInConfiguration.GetConfiguration<WorldBossRaidConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!.Bosses.Single(b => b.BossMonsterNumber == WorldBossRaidConfiguration.KundunMonsterNumber).ItemRewards;
        Assert.That(rewards, Has.Count.EqualTo(7));
    }

    /// <summary>
    /// Tests that a configuration stored without reference metadata can be read.
    /// </summary>
    [Test]
    public async Task ConfigurationWithoutReferenceMetadataIsReadAsync()
    {
        var (context, configuration, plugInConfiguration) = await CreateAsync().ConfigureAwait(false);
        using var _ = context;
        var config = CreateOldDefault();
        config.Bosses.Single(b => b.BossMonsterNumber == 44).SpawnWeight = 77;
        plugInConfiguration.SetConfiguration(config, null);

        var result = WorldBossRaidConfigurationAccess.Get(configuration)!.Value.Configuration;

        Assert.That(result.Bosses.Single(b => b.BossMonsterNumber == 44).SpawnWeight, Is.EqualTo(77));
        Assert.That(result.Timetable, Is.EqualTo(config.Timetable));
        Assert.That(result.Bosses, Has.Count.EqualTo(5));
    }

    /// <summary>
    /// Tests that the earrings update adds the earring rewards of the specification to the stored configuration, exactly once.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task EarringsUpdateAddsRewardsOnceAsync()
    {
        var (context, configuration, plugInConfiguration) = await CreateAsync().ConfigureAwait(false);
        using var _ = context;
        var old = WorldBossRaidConfiguration.CreateDefault();
        foreach (var boss in old.Bosses)
        {
            boss.ItemRewards = boss.ItemRewards.Where(r => !CustomItemNumbers.EarringNumbers.Contains((r.ItemGroup, r.ItemNumber))).ToList();
        }

        var oldCounts = old.Bosses.ToDictionary(b => b.BossMonsterNumber, b => b.ItemRewards.Count);
        Store(plugInConfiguration, old);
        var update = new AddEarringsUpdatePlugIn();

        await update.ApplyUpdateAsync(context, configuration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(context, configuration).ConfigureAwait(false);

        var bosses = WorldBossRaidConfigurationAccess.Get(configuration)!.Value.Configuration.Bosses;
        short[] Earrings(ushort monster) => bosses.Single(b => b.BossMonsterNumber == monster).ItemRewards
            .Where(r => CustomItemNumbers.EarringNumbers.Contains((r.ItemGroup, r.ItemNumber))).Select(r => r.ItemNumber).ToArray();
        Assert.That(Earrings(44), Is.EqualTo(new short[] { 191 }));
        Assert.That(Earrings(49), Is.EqualTo(new short[] { 191 }));
        Assert.That(Earrings(59), Is.EqualTo(new short[] { 191 }));
        Assert.That(Earrings(459), Is.EqualTo(new short[] { 192 }));
        Assert.That(Earrings(275), Is.EqualTo(new short[] { 192, 193 }));
        Assert.That(bosses.Single(b => b.BossMonsterNumber == 275).ItemRewards, Has.Count.EqualTo(oldCounts[275] + 2));
        Assert.That(bosses.Single(b => b.BossMonsterNumber == 275).ItemRewards.Single(r => r.ItemNumber == 193).Chance, Is.EqualTo(0.005));
    }

    /// <summary>
    /// Tests that a missing raid configuration doesn't crash the earrings update.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task EarringsUpdateWithoutConfigurationDoesNotCrashAsync()
    {
        var (context, configuration, plugInConfiguration) = await CreateAsync().ConfigureAwait(false);
        using var _ = context;
        plugInConfiguration.CustomConfiguration = null;

        Assert.DoesNotThrowAsync(async () => await new AddEarringsUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false));
    }

    private static IEnumerable<(byte Group, short Number)> KundunItems
        => CustomItemNumbers.AllCustomItems.Where(k => k != (13, CustomItemNumbers.EarringOfVitalityNumber));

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
        => WorldBossRaidConfigurationAccess.Set(plugInConfiguration, configuration);

    private static async Task<(IContext Context, GameConfiguration Configuration, PlugInConfiguration PlugInConfiguration)> CreateAsync()
    {
        var provider = new InMemoryPersistenceContextProvider();
        await new VersionSeasonSix.DataInitialization(provider, new NullLoggerFactory()).CreateInitialDataAsync(1, true).ConfigureAwait(false);
        var context = provider.CreateNewContext();
        var configuration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).First();
        return (context, configuration, configuration.PlugInConfigurations.Single(c => c.TypeId == typeof(WorldBossRaidPlugIn).GUID));
    }
}
