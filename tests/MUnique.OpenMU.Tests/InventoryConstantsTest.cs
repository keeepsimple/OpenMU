// <copyright file="InventoryConstantsTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.DataModel;

/// <summary>
/// Tests for the <see cref="InventoryConstants"/>.
/// </summary>
[TestFixture]
public class InventoryConstantsTest
{
    /// <summary>
    /// Tests that the equippable slots and the earring slots are worn slots.
    /// </summary>
    /// <param name="slot">The slot.</param>
    [TestCaseSource(nameof(EquippedSlots))]
    public void IsEquippedSlotIsTrueForWornSlots(int slot)
    {
        Assert.That(InventoryConstants.IsEquippedSlot(slot), Is.True);
    }

    /// <summary>
    /// Tests that the slots of the inventory, extensions, store and others aren't worn slots.
    /// </summary>
    /// <param name="slot">The slot.</param>
    [TestCase(-1)]
    [TestCase(12)]
    [TestCase(75)]
    [TestCase(76)]
    [TestCase(203)]
    [TestCase(204)]
    [TestCase(235)]
    [TestCase(238)]
    public void IsEquippedSlotIsFalseForOtherSlots(int slot)
    {
        Assert.That(InventoryConstants.IsEquippedSlot(slot), Is.False);
    }

    /// <summary>
    /// Tests that the earring slots don't move the other slot boundaries, which position the stored items.
    /// </summary>
    [Test]
    public void EarringSlotsKeepTheStorageBoundaries()
    {
        Assert.That(InventoryConstants.EarringLeftSlot, Is.EqualTo(236));
        Assert.That(InventoryConstants.EarringRightSlot, Is.EqualTo(237));
        Assert.That(InventoryConstants.EquippableSlotsCount, Is.EqualTo(12));
        Assert.That(InventoryConstants.FirstExtensionItemSlotIndex, Is.EqualTo(76));
        Assert.That(InventoryConstants.FirstStoreItemSlotIndex, Is.EqualTo(204));
    }

    private static IEnumerable<int> EquippedSlots() => Enumerable.Range(0, 12).Concat([236, 237]);
}
