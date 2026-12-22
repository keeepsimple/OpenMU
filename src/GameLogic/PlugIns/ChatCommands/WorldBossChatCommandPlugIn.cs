// <copyright file="WorldBossChatCommandPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;

using System.Globalization;
using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.PlayerActions;
using MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;
using MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A chat command plugin which shows the current world boss raid status (<c>/worldboss</c>) and
/// moves the player to the raid map (<c>/worldboss go</c>).
/// </summary>
[Guid("D4A7E1C3-5F82-4B6A-8E19-0C7B2D9F3A56")]
[PlugIn]
[Display(Name = nameof(PlugInResources.WorldBossChatCommandPlugIn_Name), Description = nameof(PlugInResources.WorldBossChatCommandPlugIn_Description), ResourceType = typeof(PlugInResources))]
[ChatCommandHelp(Command, CharacterStatus.Normal)]
public class WorldBossChatCommandPlugIn : IChatCommandPlugIn
{
    private const string Command = "/worldboss";
    private const string GoArgument = "go";

    private readonly WarpAction _warpAction = new();

    /// <inheritdoc />
    public string Key => Command;

    /// <inheritdoc />
    public CharacterStatus MinCharacterStatusRequirement => CharacterStatus.Normal;

    /// <inheritdoc />
    public async ValueTask HandleCommandAsync(Player player, string command)
    {
        try
        {
            var trimmed = command.Trim();
            var arguments = trimmed.Length > Command.Length ? trimmed[Command.Length..].Trim() : string.Empty;
            var plugIn = WorldBossRaidPlugIn.GetActivePlugIn(player.GameContext);
            if (arguments.Equals(GoArgument, StringComparison.OrdinalIgnoreCase))
            {
                await this.MoveToRaidAsync(player, plugIn).ConfigureAwait(false);
            }
            else
            {
                await this.ShowStatusAsync(player, plugIn).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "Unexpected error handling the chat command '{Command}'.", this.Key);
        }
    }

    private async ValueTask ShowStatusAsync(Player player, WorldBossRaidPlugIn? plugIn)
    {
        if (plugIn is null)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.WorldBossRaidUnavailable)).ConfigureAwait(false);
            return;
        }

        var state = plugIn.GetState(player.GameContext);
        if ((state.State is PeriodicTaskState.Prepared or PeriodicTaskState.Started) && state.CurrentBoss is { } boss)
        {
            var update = plugIn.GetRaidStateUpdate(player.GameContext, player);
            var mapDefinition = player.GameContext.Configuration.Maps.FirstOrDefault(map => map.Number == boss.MapNumber);
            var mapName = mapDefinition?.Name.GetTranslation(player.Culture) ?? boss.MapNumber.ToString(CultureInfo.InvariantCulture);
            var healthPercent = update.MaxHealth > 0 ? (int)Math.Round(update.CurrentHealth * 100.0 / update.MaxHealth) : 0;
            await player.ShowLocalizedBlueMessageAsync(
                nameof(PlayerMessage.WorldBossRaidStatusMessage),
                update.BossName,
                mapName,
                update.PosX,
                update.PosY,
                update.CurrentHealth,
                update.MaxHealth,
                healthPercent,
                update.RemainingSeconds,
                update.ParticipantCount).ConfigureAwait(false);
            return;
        }

        var configuration = plugIn.Configuration;
        var nextStartUtc = configuration?.GetNextStartUtc(DateTime.UtcNow, player.GameContext.ServerTimeZone);
        if (nextStartUtc is { } nextStart)
        {
            var localTime = TimeZoneInfo.ConvertTimeFromUtc(nextStart, player.GameContext.ServerTimeZone);
            await player.ShowLocalizedBlueMessageAsync(
                nameof(PlayerMessage.WorldBossRaidNextScheduleMessage),
                localTime.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)).ConfigureAwait(false);
        }
        else
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.WorldBossRaidNoScheduleMessage)).ConfigureAwait(false);
        }
    }

    private async ValueTask MoveToRaidAsync(Player player, WorldBossRaidPlugIn? plugIn)
    {
        if (plugIn is null)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.WorldBossRaidUnavailable)).ConfigureAwait(false);
            return;
        }

        var state = plugIn.GetState(player.GameContext);
        if (state.State is not (PeriodicTaskState.Prepared or PeriodicTaskState.Started)
            || state.CurrentBoss is not { } boss)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.WorldBossRaidNotActive)).ConfigureAwait(false);
            return;
        }

        if (player.Level < boss.MinimumLevel)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.WorldBossRaidLevelRequired), boss.MinimumLevel).ConfigureAwait(false);
            return;
        }

        var mapDefinition = player.GameContext.Configuration.Maps
            .FirstOrDefault(map => map.Number == boss.MapNumber && map.IsActive);
        if (mapDefinition is null)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.WorldBossRaidWarpUnavailable)).ConfigureAwait(false);
            return;
        }

        if (mapDefinition.TryGetRequirementError(player, out var errorMessage))
        {
            await player.ShowBlueMessageAsync(errorMessage).ConfigureAwait(false);
            return;
        }

        var spawnGate = mapDefinition.GetSafezoneGate();
        var gate = new ExitGate
        {
            Map = mapDefinition,
            IsSpawnGate = true,
            X1 = spawnGate?.X1 ?? boss.PosX,
            X2 = spawnGate?.X2 ?? boss.PosX,
            Y1 = spawnGate?.Y1 ?? boss.PosY,
            Y2 = spawnGate?.Y2 ?? boss.PosY,
        };

        // The fare is the one of the cheapest regular warp to this map. Maps which aren't in the warp list are free.
        var costs = player.GameContext.Configuration.WarpList?
            .Where(info => info.IsWarpable && info.Gate?.Map == mapDefinition)
            .Select(info => info.Costs)
            .DefaultIfEmpty(0)
            .Min() ?? 0;
        await this._warpAction.WarpToGateAsync(player, gate, costs).ConfigureAwait(false);
    }
}
