// <copyright file="EquippedItemsTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.ItemEditor;

using Bunit;
using Moq;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.Web.ItemEditor;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests for the <see cref="EquippedItems"/> component and the storage view models regarding the earring slots.
/// </summary>
[TestFixture]
public class EquippedItemsTests
{
    /// <summary>
    /// Items in the earring slots are shown in the equipped area, and are not part of the bag.
    /// </summary>
    [Test]
    public void EarringsAreShownInEquippedAreaOnly()
    {
        var slotType = new Mock<ItemSlotType>();
        slotType.SetupGet(type => type.ItemSlots).Returns(new List<int> { InventoryConstants.EarringLeftSlot, InventoryConstants.EarringRightSlot });
        var definition = new ItemDefinition { Group = 13, Number = 191, Width = 1, Height = 1, ItemSlot = slotType.Object };
        var items = new List<Item>
        {
            new BasicModel.Item { Definition = definition, ItemSlot = InventoryConstants.EarringLeftSlot },
            new BasicModel.Item { Definition = definition, ItemSlot = InventoryConstants.EarringRightSlot },
        };
        var storageMock = new Mock<ItemStorage>();
        storageMock.SetupGet(s => s.Items).Returns(items);
        var storage = storageMock.Object;

        using var context = new BunitContext();
        var cut = context.Render<EquippedItems>(parameters => parameters.Add(p => p.Value, storage).Add(p => p.ValueExpression, () => storage));

        Assert.That(cut.FindAll(".slot-earring1 .mu-item-selector"), Has.Count.EqualTo(1));
        Assert.That(cut.FindAll(".slot-earring2 .mu-item-selector"), Has.Count.EqualTo(1));
        Assert.That(cut.FindAll(".equipped-container > div"), Has.Count.EqualTo(14));
        foreach (var storageType in new[] { StorageType.Inventory, StorageType.PersonalStore })
        {
            var grid = context.Render<MuItemStorage>(parameters => parameters.Add(p => p.Value, storage).Add(p => p.ValueExpression, () => storage).Add(p => p.StorageType, storageType));
            Assert.That(grid.FindAll(".mu-item-selector"), Is.Empty, storageType.ToString());
        }

        Assert.That(InventoryConstants.IsEquippedSlot(InventoryConstants.EarringLeftSlot), Is.True);
    }
}
