// <copyright file="CustomAppearanceSender.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.RemoteView.World;

using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.CustomItems;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.Network;
using MUnique.OpenMU.Network.Packets.ServerToClient;

/// <summary>
/// Sends the <see cref="CustomAppearance"/> packet, which tells the custom client about the custom wings and pets of other players.
/// </summary>
internal static class CustomAppearanceSender
{
    private const ushort None = 0xFFFF;

    /// <summary>
    /// Sends the custom wing and pet of the subject to the observer, if there are any.
    /// </summary>
    /// <param name="connection">The connection of the observer.</param>
    /// <param name="observer">The observing player, which is used to determine the id of the subject.</param>
    /// <param name="subject">The player whose appearance is sent.</param>
    /// <param name="force">If <c>true</c>, the packet is sent even if the subject has no custom wing or pet, so that the client clears its override.</param>
    /// <returns>The task.</returns>
    internal static async ValueTask SendIfNeededAsync(IConnection connection, Player observer, Player subject, bool force)
    {
        // Only the custom Season 6 client knows this packet.
        if (observer is not RemotePlayer { ClientVersion.Season: >= 6 })
        {
            return;
        }

        var wing = subject.Inventory?.GetItem(InventoryConstants.WingsSlot);
        var pet = subject.Inventory?.GetItem(InventoryConstants.PetSlot);
        var hasCustomWing = CustomItemNumbers.IsCustomWing(wing?.Definition);
        var hasCustomPet = CustomItemNumbers.IsCustomPet(pet?.Definition);
        if (!force && !hasCustomWing && !hasCustomPet)
        {
            return;
        }

        int Write()
        {
            var size = CustomAppearanceRef.Length;
            var packet = new CustomAppearanceRef(connection.Output.GetSpan(size)[..size])
            {
                PlayerId = subject.GetId(observer),
                WingNumber = hasCustomWing ? (ushort)wing!.Definition!.Number : None,
                WingLevel = hasCustomWing ? wing!.Level : (byte)0,
                PetNumber = hasCustomPet ? (ushort)pet!.Definition!.Number : None,
            };

            return packet.Header.Length;
        }

        await connection.SendAsync(Write).ConfigureAwait(false);
    }
}
