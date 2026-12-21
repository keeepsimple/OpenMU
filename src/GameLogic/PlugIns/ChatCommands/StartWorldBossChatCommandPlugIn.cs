// <copyright file="StartWorldBossChatCommandPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A chat command plugin for game masters which immediately starts a world boss raid (<c>/startworldboss</c>).
/// </summary>
[Guid("F2C6B8A1-3D57-4E9C-A4B7-6E1F0C9D2B83")]
[PlugIn]
[Display(Name = nameof(PlugInResources.StartWorldBossChatCommandPlugIn_Name), Description = nameof(PlugInResources.StartWorldBossChatCommandPlugIn_Description), ResourceType = typeof(PlugInResources))]
[ChatCommandHelp(Command, CharacterStatus.GameMaster)]
public class StartWorldBossChatCommandPlugIn : IChatCommandPlugIn
{
    private const string Command = "/startworldboss";

    /// <inheritdoc />
    public string Key => Command;

    /// <inheritdoc />
    public CharacterStatus MinCharacterStatusRequirement => CharacterStatus.GameMaster;

    /// <inheritdoc />
    public async ValueTask HandleCommandAsync(Player player, string command)
    {
        var plugIn = WorldBossRaidPlugIn.GetActivePlugIn(player.GameContext);
        if (plugIn is null || !plugIn.IsEnabledOn(player.GameContext))
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.WorldBossRaidForceStartUnavailable)).ConfigureAwait(false);
            return;
        }

        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.WorldBossRaidForceStartInitiated)).ConfigureAwait(false);
        plugIn.ForceStart();
    }
}
