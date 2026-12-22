// <copyright file="CustomAppearanceSenderTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests.CustomItems;

using System.IO;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.GameServer.RemoteView;
using MUnique.OpenMU.GameServer.RemoteView.World;
using MUnique.OpenMU.Network.PlugIns;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests the <c>CustomAppearance</c> packet (0xBF/0x62) which tells the client about custom wings and pets of other players.
/// </summary>
[TestFixture]
public class CustomAppearanceSenderTest
{
    private static readonly ClientVersion SeasonSix = new(6, 3, ClientLanguage.Invariant);

    /// <summary>
    /// The packet has 11 bytes with the expected offsets.
    /// </summary>
    [Test]
    public async ValueTask PacketHasElevenBytesAndCorrectOffsetsAsync()
    {
        var (observer, output) = CastleSiegeRemoteViewTestHelper.CreatePlayer(SeasonSix);
        var subject = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        await EquipAsync(subject, 12, 247, 13, InventoryConstants.WingsSlot).ConfigureAwait(false);
        await EquipAsync(subject, 13, 200, 0, InventoryConstants.PetSlot).ConfigureAwait(false);

        await CustomAppearanceSender.SendIfNeededAsync(observer.Connection!, observer, subject, false).ConfigureAwait(false);

        var id = subject.GetId(observer);
        Assert.That(ReadPackets(output), Is.EqualTo(new[] { new byte[] { 0xC1, 0x0B, 0xBF, 0x62, (byte)id, (byte)(id >> 8), 0xF7, 0x00, 0x0D, 0xC8, 0x00 } }));
    }

    /// <summary>
    /// Original wings and pets don't need the packet.
    /// </summary>
    [Test]
    public async ValueTask SendsNothingForOriginalWingAndPetAsync()
    {
        var (observer, output) = CastleSiegeRemoteViewTestHelper.CreatePlayer(SeasonSix);
        var subject = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        await EquipAsync(subject, 12, 36, 0, InventoryConstants.WingsSlot).ConfigureAwait(false);
        await EquipAsync(subject, 13, 64, 0, InventoryConstants.PetSlot).ConfigureAwait(false);

        await CustomAppearanceSender.SendIfNeededAsync(observer.Connection!, observer, subject, false).ConfigureAwait(false);

        Assert.That(ReadPackets(output), Is.Empty);
    }

    /// <summary>
    /// A custom wing without pet is sent with "no pet".
    /// </summary>
    [Test]
    public async ValueTask SendsCustomWingAndNoPetAsync()
    {
        var (observer, output) = CastleSiegeRemoteViewTestHelper.CreatePlayer(SeasonSix);
        var subject = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        await EquipAsync(subject, 12, 247, 13, InventoryConstants.WingsSlot).ConfigureAwait(false);

        await CustomAppearanceSender.SendIfNeededAsync(observer.Connection!, observer, subject, false).ConfigureAwait(false);

        var packet = ReadPackets(output).Single();
        Assert.That(packet[6..], Is.EqualTo(new byte[] { 0xF7, 0x00, 0x0D, 0xFF, 0xFF }));
    }

    /// <summary>
    /// The packet isn't sent to clients which don't know it.
    /// </summary>
    [Test]
    public async ValueTask SendsNothingToOldClientsAsync()
    {
        var (observer, output) = CastleSiegeRemoteViewTestHelper.CreatePlayer(new ClientVersion(0, 97, ClientLanguage.Invariant));
        var subject = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        await EquipAsync(subject, 12, 247, 13, InventoryConstants.WingsSlot).ConfigureAwait(false);

        await CustomAppearanceSender.SendIfNeededAsync(observer.Connection!, observer, subject, true).ConfigureAwait(false);

        Assert.That(ReadPackets(output), Is.Empty);
    }

    /// <summary>
    /// Unequipping the custom wing tells the client to clear it.
    /// </summary>
    [Test]
    public async ValueTask UnequipSendsClearPacketAsync()
    {
        var (observer, output) = CreateObserverWithItemSerializer();
        var subject = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var wing = CreateItem(12, 247, 13, InventoryConstants.WingsSlot);

        await new AppearanceChangedPlugIn(observer).AppearanceChangedAsync(subject, wing, false).ConfigureAwait(false);

        var packet = ReadPackets(output).Single(p => p[2] == 0xBF && p[3] == 0x62);
        Assert.That(packet[6..], Is.EqualTo(new byte[] { 0xFF, 0xFF, 0x00, 0xFF, 0xFF }));
    }

    private static (RemotePlayer Player, MemoryStream Output) CreateObserverWithItemSerializer()
    {
        var manager = new PlugInManager(null, new NullLoggerFactory(), null, null);
        manager.RegisterPlugIn<IViewPlugIn, ItemSerializer>();
        var gameContext = new Mock<IGameServerContext>();
        gameContext.Setup(c => c.PersistenceContextProvider)
            .Returns(new Mock<IPersistenceContextProvider> { DefaultValue = DefaultValue.Mock }.Object);
        gameContext.Setup(c => c.Configuration).Returns(new GameConfiguration());
        gameContext.Setup(c => c.PlugInManager).Returns(manager);
        gameContext.Setup(c => c.FeaturePlugIns).Returns(new FeaturePlugInContainer(manager));
        gameContext.Setup(c => c.LoggerFactory).Returns(new NullLoggerFactory());
        return CastleSiegeRemoteViewTestHelper.CreatePlayer(gameContext.Object, SeasonSix);
    }

    private static async ValueTask EquipAsync(Player player, byte group, short number, byte level, byte slot)
    {
        await player.Inventory!.AddItemAsync(slot, CreateItem(group, number, level, slot)).ConfigureAwait(false);
    }

    private static Item CreateItem(byte group, short number, byte level, byte slot)
    {
        var itemMock = new Mock<Item>();
        itemMock.SetupAllProperties();
        itemMock.Setup(i => i.ItemOptions).Returns(new List<ItemOptionLink>());
        itemMock.Setup(i => i.ItemSetGroups).Returns(new List<ItemOfItemSet>());
        var definition = new Mock<ItemDefinition>();
        definition.SetupAllProperties();
        definition.Setup(d => d.BasePowerUpAttributes).Returns(new List<ItemBasePowerUpDefinition>());
        definition.Setup(d => d.PossibleItemOptions).Returns(new List<ItemOptionDefinition>());
        definition.Setup(d => d.PossibleItemSetGroups).Returns(new List<ItemSetGroup>());
        definition.Object.Group = group;
        definition.Object.Number = number;
        var item = itemMock.Object;
        item.Definition = definition.Object;
        item.Level = level;
        item.ItemSlot = slot;
        item.Durability = 1;
        return item;
    }

    private static List<byte[]> ReadPackets(MemoryStream output)
    {
        var data = output.ToArray();
        var result = new List<byte[]>();
        for (var i = 0; i < data.Length; i += data[i + 1])
        {
            result.Add(data[i..(i + data[i + 1])]);
        }

        return result;
    }
}
