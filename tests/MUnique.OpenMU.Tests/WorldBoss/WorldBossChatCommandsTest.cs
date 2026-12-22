// <copyright file="WorldBossChatCommandsTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameLogic.Views.World;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.PlugIns;
using BasicGameMapDefinition = MUnique.OpenMU.Persistence.BasicModel.GameMapDefinition;
using BasicMonsterAttribute = MUnique.OpenMU.Persistence.BasicModel.MonsterAttribute;
using BasicMonsterDefinition = MUnique.OpenMU.Persistence.BasicModel.MonsterDefinition;

/// <summary>
/// Unit tests for <see cref="WorldBossChatCommandPlugIn"/> (<c>/worldboss</c>, <c>/worldboss go</c>)
/// and <see cref="StartWorldBossChatCommandPlugIn"/> (<c>/startworldboss</c>).
/// </summary>
[TestFixture]
public class WorldBossChatCommandsTest
{
    /// <summary>
    /// Verifies the command keys and minimum character status requirements of both chat commands.
    /// </summary>
    [Test]
    public void CommandMetadataMatchesExpectedPermissions()
    {
        var playerCommand = new WorldBossChatCommandPlugIn();
        var gmCommand = new StartWorldBossChatCommandPlugIn();

        Assert.That(playerCommand.Key, Is.EqualTo("/worldboss"));
        Assert.That(playerCommand.MinCharacterStatusRequirement, Is.EqualTo(CharacterStatus.Normal));
        Assert.That(gmCommand.Key, Is.EqualTo("/startworldboss"));
        Assert.That(gmCommand.MinCharacterStatusRequirement, Is.EqualTo(CharacterStatus.GameMaster));
    }

    /// <summary>
    /// When the raid plugin is deactivated, <c>/worldboss</c>, <c>/worldboss go</c> and <c>/startworldboss</c>
    /// inform the player that the feature is unavailable.
    /// </summary>
    [Test]
    public async ValueTask CommandsReportUnavailableWhenPlugInIsInactiveAsync()
    {
        var gameContext = (GameContext)GameContextTestHelper.CreateGameContext(
            [new PlugInConfiguration { TypeId = typeof(WorldBossRaidPlugIn).GUID, IsActive = false }]);
        gameContext.StopPeriodicTasks();
        try
        {
            var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
            await player.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
            var messages = CaptureBlueMessages(player);

            var worldBossCommand = new WorldBossChatCommandPlugIn();
            var startCommand = new StartWorldBossChatCommandPlugIn();

            await worldBossCommand.HandleCommandAsync(player, "/worldboss").ConfigureAwait(false);
            await worldBossCommand.HandleCommandAsync(player, "/worldboss go").ConfigureAwait(false);
            await startCommand.HandleCommandAsync(player, "/startworldboss").ConfigureAwait(false);

            Assert.That(messages.Count, Is.EqualTo(3));
            Assert.That(messages[0], Does.Contain("not available"));
            Assert.That(messages[1], Does.Contain("not available"));
            Assert.That(messages[2], Does.Contain("not enabled"));
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// When idle, <c>/worldboss</c> reports either the next scheduled raid time or that no schedule exists;
    /// during an active raid, it reports the live boss status.
    /// </summary>
    [Test]
    public async ValueTask WorldBossStatusShowsScheduleWhenIdleAndLiveStatusWhenActiveAsync()
    {
        var gameContext = (GameContext)GameContextTestHelper.CreateGameContext(
            [new PlugInConfiguration { TypeId = typeof(WorldBossRaidPlugIn).GUID, IsActive = true }]);
        gameContext.StopPeriodicTasks();
        try
        {
            var bossDefinition = new BasicMonsterDefinition
            {
                Id = Guid.NewGuid(),
                Number = 49,
                ObjectKind = NpcObjectKind.Monster,
                IsActive = true,
            };
            bossDefinition.Attributes.Add(new BasicMonsterAttribute { AttributeDefinition = Stats.Level, Value = 60 });
            bossDefinition.Attributes.Add(new BasicMonsterAttribute { AttributeDefinition = Stats.MaximumHealth, Value = 1000 });
            gameContext.Configuration.Monsters.Add(bossDefinition);

            var plugIn = WorldBossRaidPlugIn.GetActivePlugIn(gameContext)!;
            plugIn.Configuration = new WorldBossRaidConfiguration
            {
                PreStartMessageDelay = TimeSpan.Zero,
                RaidDuration = TimeSpan.FromMinutes(5),
                MaxParticipatingBots = 0,
                Timetable = [],
                Bosses =
                [
                    new WorldBossDefinition { BossMonsterNumber = 49, BossName = "Hydra", MapNumber = 0, PosX = 25, PosY = 30, HealthMultiplier = 4.0f },
                ],
            };

            var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
            await player.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
            var messages = CaptureBlueMessages(player);
            var command = new WorldBossChatCommandPlugIn();

            // 1. Idle with empty timetable -> no raid scheduled.
            await command.HandleCommandAsync(player, "/worldboss").ConfigureAwait(false);
            Assert.That(messages.Last(), Does.Contain("No world boss raid is scheduled"));

            // 2. Idle with timetable -> shows next start timestamp.
            plugIn.Configuration.Timetable = [new TimeOnly(12, 0)];
            await command.HandleCommandAsync(player, "/worldboss").ConfigureAwait(false);
            Assert.That(messages.Last(), Does.Contain("The next world boss raid starts at"));

            // 3. Active raid via /startworldboss -> shows boss name, coordinates and HP percentage.
            var startCommand = new StartWorldBossChatCommandPlugIn();
            await startCommand.HandleCommandAsync(player, "/startworldboss").ConfigureAwait(false);
            Assert.That(messages.Last(), Does.Contain("force-start initiated"));

            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);
            var state = plugIn.GetState(gameContext);
            state.NextRunUtc = DateTime.UtcNow.AddSeconds(-1);
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);

            await command.HandleCommandAsync(player, "/worldboss").ConfigureAwait(false);
            Assert.That(messages.Last(), Does.Contain("Hydra"));
            Assert.That(messages.Last(), Does.Contain("(25,30)"));
            Assert.That(messages.Last(), Does.Contain("4000/4000 (100%)"));
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Verifies that <c>/worldboss go</c> rejects inactive raids and underleveled players, and warps
    /// level-eligible players to the raid map.
    /// </summary>
    [Test]
    public async ValueTask WorldBossGoEnforcesActiveRaidAndLevelRequirementBeforeWarpingAsync()
    {
        var gameContext = (GameContext)GameContextTestHelper.CreateGameContext(
            [new PlugInConfiguration { TypeId = typeof(WorldBossRaidPlugIn).GUID, IsActive = true }]);
        gameContext.StopPeriodicTasks();
        try
        {
            var raidMap = new BasicGameMapDefinition
            {
                Number = 8,
                IsActive = true,
                TerrainData = new byte[ushort.MaxValue + 3],
            };
            raidMap.ExitGates.Add(new MUnique.OpenMU.Persistence.BasicModel.ExitGate
            {
                Map = raidMap,
                IsSpawnGate = true,
                X1 = 60,
                X2 = 60,
                Y1 = 70,
                Y2 = 70,
            });
            gameContext.Configuration.Maps.Add(raidMap);
            gameContext.Configuration.WarpList.Add(new MUnique.OpenMU.Persistence.BasicModel.WarpInfo { Gate = raidMap.ExitGates.First(), Costs = 8000, IsWarpable = true });
            gameContext.Configuration.WarpList.Add(new MUnique.OpenMU.Persistence.BasicModel.WarpInfo { Gate = raidMap.ExitGates.First(), Costs = 8500, IsWarpable = true });

            var bossDefinition = new BasicMonsterDefinition
            {
                Id = Guid.NewGuid(),
                Number = 59,
                ObjectKind = NpcObjectKind.Monster,
                IsActive = true,
            };
            bossDefinition.Attributes.Add(new BasicMonsterAttribute { AttributeDefinition = Stats.Level, Value = 100 });
            bossDefinition.Attributes.Add(new BasicMonsterAttribute { AttributeDefinition = Stats.MaximumHealth, Value = 2000 });
            gameContext.Configuration.Monsters.Add(bossDefinition);

            var plugIn = WorldBossRaidPlugIn.GetActivePlugIn(gameContext)!;
            plugIn.Configuration = new WorldBossRaidConfiguration
            {
                PreStartMessageDelay = TimeSpan.FromSeconds(30),
                RaidDuration = TimeSpan.FromMinutes(5),
                MaxParticipatingBots = 0,
                Timetable = [],
                Bosses =
                [
                    new WorldBossDefinition
                    {
                        BossMonsterNumber = 59,
                        BossName = "Zaikan",
                        MapNumber = 8,
                        PosX = 50,
                        PosY = 50,
                        HealthMultiplier = 5.0f,
                        MinimumLevel = 100,
                    },
                ],
            };

            var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
            await player.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
            player.Attributes![Stats.Level] = 40;
            var messages = CaptureBlueMessages(player);
            var mapChangeView = Mock.Get(player.ViewPlugIns.GetPlugIn<IMapChangePlugIn>()!);
            var command = new WorldBossChatCommandPlugIn();

            // 1. No active raid -> rejected without warping.
            await command.HandleCommandAsync(player, "/worldboss go").ConfigureAwait(false);
            Assert.That(messages.Last(), Does.Contain("no world boss raid running"));
            mapChangeView.Verify(v => v.MapChangeAsync(), Times.Never);

            // 2. Raid enters Countdown phase, but player level 40 < MinimumLevel 100 -> rejected.
            plugIn.ForceStart();
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);

            await command.HandleCommandAsync(player, "/worldboss go").ConfigureAwait(false);
            Assert.That(messages.Last(), Does.Contain("at least level 100"));
            Assert.That(player.SelectedCharacter!.CurrentMap?.Number, Is.Zero);
            mapChangeView.Verify(v => v.MapChangeAsync(), Times.Never);

            // 3. Player reaches level 100, but can't pay the fare of the regular warp -> rejected.
            player.Attributes[Stats.Level] = 100;
            player.Money = 7999;
            await command.HandleCommandAsync(player, "/worldboss go").ConfigureAwait(false);
            mapChangeView.Verify(v => v.MapChangeAsync(), Times.Never);
            Assert.That(player.Money, Is.EqualTo(7999));

            // 4. An open trade has to be finished first.
            player.Money = 10000;
            await player.PlayerState.TryAdvanceToAsync(PlayerState.TradeRequested).ConfigureAwait(false);
            await player.PlayerState.TryAdvanceToAsync(PlayerState.TradeOpened).ConfigureAwait(false);
            await command.HandleCommandAsync(player, "/worldboss go").ConfigureAwait(false);
            mapChangeView.Verify(v => v.MapChangeAsync(), Times.Never);
            Assert.That(player.Money, Is.EqualTo(10000));
            Assert.That(player.CurrentMap, Is.Not.Null);
            await player.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);

            // 5. Otherwise it pays the cheapest fare and is warped to raid map (map 8) at safezone spawn gate (60, 70).
            await command.HandleCommandAsync(player, "  /worldboss   GO  ").ConfigureAwait(false);

            Assert.That(player.Money, Is.EqualTo(2000));
            Assert.That(player.SelectedCharacter.CurrentMap, Is.SameAs(raidMap));
            Assert.That(player.SelectedCharacter.PositionX, Is.EqualTo(60));
            Assert.That(player.SelectedCharacter.PositionY, Is.EqualTo(70));
            mapChangeView.Verify(v => v.MapChangeAsync(), Times.Once);
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Verifies that <c>/worldboss go</c> reports an unavailable warp destination when the configured
    /// boss map does not exist or is inactive, without invoking a map change.
    /// </summary>
    [Test]
    public async ValueTask WorldBossGoReportsMissingBossMapAsync()
    {
        var gameContext = (GameContext)GameContextTestHelper.CreateGameContext(
            [new PlugInConfiguration { TypeId = typeof(WorldBossRaidPlugIn).GUID, IsActive = true }]);
        gameContext.StopPeriodicTasks();
        try
        {
            var plugIn = WorldBossRaidPlugIn.GetActivePlugIn(gameContext)!;
            plugIn.Configuration = new WorldBossRaidConfiguration
            {
                PreStartMessageDelay = TimeSpan.Zero,
                RaidDuration = TimeSpan.FromMinutes(5),
                MaxParticipatingBots = 0,
                Timetable = [],
                Bosses =
                [
                    new WorldBossDefinition
                    {
                        BossMonsterNumber = 59,
                        BossName = "Zaikan",
                        MapNumber = 77,
                        PosX = 50,
                        PosY = 50,
                        MinimumLevel = 1,
                    },
                ],
            };

            var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
            await player.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
            player.Attributes![Stats.Level] = 100;
            var messages = CaptureBlueMessages(player);
            var mapChangeView = Mock.Get(player.ViewPlugIns.GetPlugIn<IMapChangePlugIn>()!);
            var command = new WorldBossChatCommandPlugIn();

            plugIn.ForceStart();
            await plugIn.ExecuteTaskAsync(gameContext).ConfigureAwait(false);

            await command.HandleCommandAsync(player, "/worldboss go").ConfigureAwait(false);

            Assert.That(messages.Last(), Does.Contain("not available right now"));
            mapChangeView.Verify(v => v.MapChangeAsync(), Times.Never);
        }
        finally
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static List<string> CaptureBlueMessages(Player player)
    {
        var messages = new List<string>();
        var mock = Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!);
        mock.Setup(v => v.ShowMessageAsync(It.IsAny<string>(), MessageType.BlueNormal))
            .Callback((string text, MessageType _) => messages.Add(text))
            .Returns(ValueTask.CompletedTask);
        return messages;
    }
}
