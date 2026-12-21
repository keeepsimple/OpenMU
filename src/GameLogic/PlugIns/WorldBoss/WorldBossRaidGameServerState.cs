// <copyright file="WorldBossRaidGameServerState.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;

using System.Threading;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;

/// <summary>
/// Holds the state of the world boss raid of one game server.
/// </summary>
public class WorldBossRaidGameServerState : PeriodicTaskGameServerState
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WorldBossRaidGameServerState"/> class.
    /// </summary>
    /// <param name="context">The game context.</param>
    public WorldBossRaidGameServerState(IGameContext context)
        : base(context)
    {
    }

    /// <summary>
    /// Gets or sets the definition of the current (or last prepared) boss.
    /// </summary>
    public WorldBossDefinition? CurrentBoss { get; set; }

    /// <summary>
    /// Gets or sets the spawned boss monster.
    /// </summary>
    public Monster? BossMonster { get; set; }

    /// <summary>
    /// Gets or sets the map on which the boss spawned.
    /// </summary>
    public GameMap? BossMap { get; set; }

    /// <summary>
    /// Gets the damage tracker of the current raid.
    /// </summary>
    public WorldBossRaidDamageTracker DamageTracker { get; } = new();

    /// <summary>
    /// Gets or sets the next index in the rotating boss list.
    /// </summary>
    public int NextBossIndex { get; set; }

    /// <summary>
    /// Gets or sets the UTC time when the boss spawned.
    /// </summary>
    public DateTime StartedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the name of the player which dealt the killing blow.
    /// </summary>
    public string KillerName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the boss was defeated.
    /// </summary>
    public bool BossDefeated { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether spawning the boss failed, so the run ends without a fight.
    /// </summary>
    public bool SpawnFailed { get; set; }

    /// <summary>
    /// Gets or sets the handler which is subscribed to <see cref="NPC.AttackableNpcBase.Died"/> of the boss.
    /// </summary>
    public EventHandler<DeathInformation>? BossDiedHandler { get; set; }

    /// <summary>
    /// Gets or sets the UTC time of the next periodic state broadcast.
    /// </summary>
    public DateTime NextBroadcastUtc { get; set; }

    /// <summary>
    /// Gets or sets the number of bots which got assigned to the current raid.
    /// </summary>
    public int AssignedBotCount { get; set; }

    /// <summary>
    /// Gets a semaphore which prevents overlapping executions of the periodic task.
    /// </summary>
    public SemaphoreSlim ExecutionLock { get; } = new(1, 1);

    /// <inheritdoc />
    public override string Description => this.CurrentBoss?.BossName ?? string.Empty;

    /// <summary>
    /// Resets the per-run fields before a new raid is prepared.
    /// </summary>
    public void ResetForNewRaid()
    {
        this.BossMonster = null;
        this.BossMap = null;
        this.BossDiedHandler = null;
        this.DamageTracker.Reset();
        this.StartedAtUtc = DateTime.MinValue;
        this.KillerName = string.Empty;
        this.BossDefeated = false;
        this.SpawnFailed = false;
        this.NextBroadcastUtc = DateTime.MinValue;
        this.AssignedBotCount = 0;
    }
}
