// <copyright file="WorldBossRaidConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;

using MUnique.OpenMU.GameLogic.CustomItems;
using MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;

/// <summary>
/// The admin-panel editable configuration of the <see cref="WorldBossRaidPlugIn"/>.
/// </summary>
public class WorldBossRaidConfiguration : PeriodicTaskConfiguration
{
    /// <summary>
    /// The monster number of Kundun, the boss which drops the custom items.
    /// </summary>
    public const ushort KundunMonsterNumber = 275;

    /// <summary>
    /// Gets or sets the duration of the active raid. This is an alias for
    /// <see cref="PeriodicTaskConfiguration.TaskDuration"/>, which drives the periodic task schedule.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossRaidConfiguration_RaidDuration_Name), Order = 100)]
    public TimeSpan RaidDuration
    {
        get => this.TaskDuration;
        set => this.TaskDuration = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether the custom raid HUD and result packets are sent to the clients.
    /// Standard text notifications are always sent.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossRaidConfiguration_BroadcastRaidHudPackets_Name), Order = 101)]
    public bool BroadcastRaidHudPackets { get; set; } = true;

    /// <summary>
    /// Gets or sets the interval in seconds at which the raid state is broadcast to the clients.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossRaidConfiguration_BroadcastIntervalSeconds_Name), Order = 102)]
    public int BroadcastIntervalSeconds { get; set; } = 1;

    /// <summary>
    /// Gets or sets the maximum number of AI bots which participate in a raid.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossRaidConfiguration_MaxParticipatingBots_Name), Order = 103)]
    public int MaxParticipatingBots { get; set; } = 10;

    /// <summary>
    /// Gets or sets the base zen reward for participating players before the rank multiplier is applied.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossRaidConfiguration_BaseRewardZen_Name), Order = 104)]
    public uint BaseRewardZen { get; set; } = 1_000_000;

    /// <summary>
    /// Gets or sets the base experience reward for participating players before the rank multiplier is applied.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossRaidConfiguration_BaseRewardExperience_Name), Order = 105)]
    public uint BaseRewardExperience { get; set; } = 5_000_000;

    /// <summary>
    /// Gets or sets the rank bonus multipliers, starting with rank 1. Ranks without an entry receive the base reward.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossRaidConfiguration_TopRankBonusMultipliers_Name), Order = 106)]
    public IList<float> TopRankBonusMultipliers { get; set; } = [2.0f, 1.5f, 1.25f];

    /// <summary>
    /// Gets or sets the rotating list of world bosses.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.WorldBossRaidConfiguration_Bosses_Name), Order = 107)]
    public IList<WorldBossDefinition> Bosses { get; set; } =
    [
        new()
        {
            BossMonsterNumber = 44,
            BossName = "Red Dragon",
            MapNumber = 0,
            PosX = 135,
            PosY = 125,
            HealthMultiplier = 8.0f,
            MinimumLevel = 1,
            SpawnWeight = 40,
            ItemRewards = CreateEarringRewards(44),
        },
        new()
        {
            BossMonsterNumber = 49,
            BossName = "Hydra",
            MapNumber = 7,
            PosX = 20,
            PosY = 25,
            HealthMultiplier = 10.0f,
            MinimumLevel = 50,
            SpawnWeight = 25,
            ItemRewards = CreateEarringRewards(49),
        },
        new()
        {
            BossMonsterNumber = 59,
            BossName = "Zaikan",
            MapNumber = 8,
            PosX = 50,
            PosY = 50,
            HealthMultiplier = 12.0f,
            MinimumLevel = 100,
            SpawnWeight = 20,
            ItemRewards = CreateEarringRewards(59),
        },
        new()
        {
            BossMonsterNumber = 459,
            BossName = "Selupan",
            MapNumber = 57,
            PosX = 80,
            PosY = 80,
            HealthMultiplier = 10.0f,
            MinimumLevel = 200,
            SpawnWeight = 10,
            ItemRewards = CreateEarringRewards(459),
        },
        new()
        {
            BossMonsterNumber = KundunMonsterNumber,
            BossName = "Kundun",
            MapNumber = 36,
            PosX = 50,
            PosY = 50,
            HealthMultiplier = 10.0f,
            MinimumLevel = 200,
            SpawnWeight = 5,
            ItemRewards = CreateKundunItemRewards(),
        },
    ];

    /// <summary>
    /// Creates the default item rewards of Kundun: every custom item except the Earring of Vitality, which is only given to classes which can wear it.
    /// </summary>
    /// <returns>The item rewards.</returns>
    public static List<WorldBossItemReward> CreateKundunItemRewards()
        => CreateItemRewards(CustomItemNumbers.AllCustomItems.Where(key => key != (13, CustomItemNumbers.EarringOfVitalityNumber)));

    /// <summary>
    /// Creates the default earring rewards of the boss with the given monster number.
    /// Red Dragon, Hydra and Zaikan give the Earring of Vitality, Selupan the Earring of Fury,
    /// Kundun the Earring of Fury and the (rare) Celestial Earring.
    /// </summary>
    /// <param name="bossMonsterNumber">The monster number of the boss.</param>
    /// <returns>The earring rewards.</returns>
    public static List<WorldBossItemReward> CreateEarringRewards(ushort bossMonsterNumber)
        => CreateItemRewards(bossMonsterNumber switch
        {
            44 or 49 or 59 => [(13, CustomItemNumbers.EarringOfVitalityNumber)],
            459 => [(13, CustomItemNumbers.EarringOfFuryNumber)],
            KundunMonsterNumber => [(13, CustomItemNumbers.EarringOfFuryNumber), (13, CustomItemNumbers.CelestialEarringNumber)],
            _ => Array.Empty<(byte Group, short Number)>(),
        });

    /// <summary>
    /// Creates the default item rewards for the given custom items.
    /// </summary>
    /// <param name="items">The item keys.</param>
    /// <returns>The item rewards.</returns>
    public static List<WorldBossItemReward> CreateItemRewards(IEnumerable<(byte Group, short Number)> items)
        => items.Select(key => new WorldBossItemReward
        {
            ItemGroup = key.Group,
            ItemNumber = key.Number,
            Chance = CustomItemNumbers.ArmorItems.Contains(key) ? 0.06 : key == (13, CustomItemNumbers.CelestialEarringNumber) ? 0.005 : 0.02,
            MaximumRank = CustomItemNumbers.ArmorItems.Contains(key) ? 3 : 1,
        }).ToList();

    /// <summary>
    /// Creates the default configuration of the world boss raid plugin.
    /// </summary>
    /// <returns>The default configuration.</returns>
    public static WorldBossRaidConfiguration CreateDefault()
    {
        return new WorldBossRaidConfiguration
        {
            PreStartMessageDelay = TimeSpan.FromSeconds(10),
            TaskDuration = TimeSpan.FromMinutes(5),
            StartMessage = "World Boss Raid has started!",
            EndMessage = "World Boss Raid has ended.",
            Timetable = PeriodicTaskConfiguration.GenerateTimeSequence(TimeSpan.FromHours(1), new TimeOnly(0, 0)).ToList(),
        };
    }

    /// <summary>
    /// Gets the effective broadcast interval, clamped to at least one second.
    /// </summary>
    /// <returns>The interval in seconds.</returns>
    public int GetEffectiveBroadcastIntervalSeconds()
        => Math.Max(1, this.BroadcastIntervalSeconds);

    /// <summary>
    /// Gets the effective maximum number of participating bots, clamped to zero or more.
    /// </summary>
    /// <returns>The maximum number of bots.</returns>
    public int GetEffectiveMaxParticipatingBots()
        => Math.Max(0, this.MaxParticipatingBots);
}
