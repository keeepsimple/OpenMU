// <copyright file="WorldBossRaidViewPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.RemoteView.World;

using System.Runtime.InteropServices;
using System.Text;
using MUnique.OpenMU.GameLogic.PlugIns.WorldBoss;
using MUnique.OpenMU.GameLogic.Views.World;
using MUnique.OpenMU.Network;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using MUnique.OpenMU.Network.PlugIns;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// The implementation of the <see cref="IWorldBossRaidViewPlugIn"/> which forwards the raid state
/// and result to the game client with the custom 0xBF/0x60 and 0xBF/0x61 packets.
/// </summary>
[PlugIn]
[Display(Name = nameof(PlugInResources.WorldBossRaidViewPlugIn_Name), Description = nameof(PlugInResources.WorldBossRaidViewPlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("3E1C7A54-9B2D-4F18-8C6E-5A0D3B7F2C91")]
[MinimumClient(6, 0, ClientLanguage.Invariant)]
public class WorldBossRaidViewPlugIn : IWorldBossRaidViewPlugIn
{
    private const byte BotFlag = 0x01;
    private const byte SelfFlag = 0x02;

    private readonly RemotePlayer _player;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorldBossRaidViewPlugIn"/> class.
    /// </summary>
    /// <param name="player">The player.</param>
    public WorldBossRaidViewPlugIn(RemotePlayer player) => this._player = player;

    /// <inheritdoc />
    public async ValueTask UpdateRaidStateAsync(WorldBossRaidStateUpdate state)
    {
        if (WorldBossRaidPlugIn.GetConfiguration(this._player.GameContext)?.BroadcastRaidHudPackets == false)
        {
            return;
        }

        var connection = this._player.Connection;
        if (connection is null)
        {
            return;
        }

        var entries = state.TopEntries.Take(5).ToArray();
        int WritePacket()
        {
            var length = WorldBossRaidStateRef.GetRequiredSize(entries.Length);
            var packet = new WorldBossRaidStateRef(connection.Output.GetSpan(length)[..length]);
            packet.Phase = (byte)state.Phase;
            packet.BossMonsterNumber = state.BossMonsterNumber;
            packet.MapNumber = state.MapNumber;
            packet.PosX = state.PosX;
            packet.PosY = state.PosY;
            packet.CurrentHealth = state.CurrentHealth;
            packet.MaxHealth = state.MaxHealth;
            packet.RemainingSeconds = state.RemainingSeconds;
            packet.ParticipantCount = state.ParticipantCount;
            packet.OwnRank = state.OwnRank;
            packet.OwnDamage = state.OwnDamage;
            packet.BossName = LimitUtf8(state.BossName, 24);
            packet.TopCount = (byte)entries.Length;
            for (var i = 0; i < entries.Length; i++)
            {
                var entry = packet[i];
                entry.Name = LimitUtf8(entries[i].Name, 10);
                entry.Damage = entries[i].Damage;
                entry.Flags = (byte)((entries[i].IsBot ? BotFlag : 0) | (entries[i].IsSelf ? SelfFlag : 0));
            }

            return packet.Header.Length;
        }

        await connection.SendAsync(WritePacket).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask ShowRaidResultAsync(WorldBossRaidResultInfo result)
    {
        if (WorldBossRaidPlugIn.GetConfiguration(this._player.GameContext)?.BroadcastRaidHudPackets == false)
        {
            return;
        }

        var connection = this._player.Connection;
        if (connection is null)
        {
            return;
        }

        var entries = result.TopEntries.Take(5).ToArray();
        int WritePacket()
        {
            var length = WorldBossRaidResultRef.GetRequiredSize(entries.Length);
            var packet = new WorldBossRaidResultRef(connection.Output.GetSpan(length)[..length]);
            packet.Outcome = (byte)result.Outcome;
            packet.MapNumber = result.MapNumber;
            packet.DurationSeconds = result.DurationSeconds;
            packet.OwnRank = result.OwnRank;
            packet.OwnDamage = result.OwnDamage;
            packet.RewardZen = result.RewardZen;
            packet.RewardExperience = result.RewardExperience;
            packet.BossName = LimitUtf8(result.BossName, 24);
            packet.KillerName = LimitUtf8(result.KillerName, 10);
            packet.TopCount = (byte)entries.Length;
            for (var i = 0; i < entries.Length; i++)
            {
                var entry = packet[i];
                entry.Name = LimitUtf8(entries[i].Name, 10);
                entry.Damage = entries[i].Damage;
                entry.Flags = (byte)((entries[i].IsBot ? BotFlag : 0) | (entries[i].IsSelf ? SelfFlag : 0));
            }

            return packet.Header.Length;
        }

        await connection.SendAsync(WritePacket).ConfigureAwait(false);
    }

    private static string LimitUtf8(string? value, int maxBytes)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        if (Encoding.UTF8.GetByteCount(value) <= maxBytes)
        {
            return value;
        }

        var builder = new StringBuilder(maxBytes);
        var used = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            var length = rune.Utf8SequenceLength;
            if (used + length > maxBytes)
            {
                break;
            }

            builder.Append(rune.ToString());
            used += length;
        }

        return builder.ToString();
    }
}
