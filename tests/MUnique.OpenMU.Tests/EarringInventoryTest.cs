// <copyright file="EarringInventoryTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.CustomItems;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests the two earring slots of the inventory.
/// </summary>
[TestFixture]
public class EarringInventoryTest
{
    private GameConfiguration _gameConfiguration = null!;

    private IGameContext _gameContext = null!;

    /// <summary>
    /// Sets up the test environment by initializing the season 6 configuration data.
    /// </summary>
    [OneTimeSetUp]
    public async ValueTask SetupAsync()
    {
        var contextProvider = new InMemoryPersistenceContextProvider();
        await new DataInitialization(contextProvider, new NullLoggerFactory()).CreateInitialDataAsync(0, false).ConfigureAwait(false);
        this._gameConfiguration = (await contextProvider.CreateNewConfigurationContext().GetAsync<GameConfiguration>().ConfigureAwait(false)).First();

        var mapInitializer = new MapInitializer(this._gameConfiguration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var gameContext = new GameContext(this._gameConfiguration, contextProvider, mapInitializer, new NullLoggerFactory(), new PlugInManager(null, new NullLoggerFactory(), null, null), NullDropGenerator.Instance, new ConfigurationChangeMediator());
        mapInitializer.PlugInManager = gameContext.PlugInManager;
        mapInitializer.PathFinderPool = gameContext.PathFinderPool;
        this._gameContext = gameContext;
    }

    /// <summary>
    /// Tests that an earring in the left ear slot adds its stats, and that they are gone when it's moved back.
    /// </summary>
    [Test]
    public async ValueTask EquipEarringAddsStatsAsync()
    {
        var player = await this.CreatePlayerAsync().ConfigureAwait(false);
        var earring = await this.AddToBagAsync(player, CustomItemNumbers.EarringOfVitalityNumber, 20).ConfigureAwait(false);
        var healthBefore = player.Attributes![Stats.MaximumHealth];

        await new MoveItemAction().MoveItemAsync(player, 20, Storages.Inventory, InventoryConstants.EarringLeftSlot, Storages.Inventory).ConfigureAwait(false);

        Assert.That(player.Inventory!.GetItem(InventoryConstants.EarringLeftSlot), Is.SameAs(earring));
        Assert.That(player.Inventory.EquippedItems, Does.Contain(earring));
        Assert.That(player.Attributes[Stats.MaximumHealth], Is.EqualTo(healthBefore + 300).Within(0.01));

        await new MoveItemAction().MoveItemAsync(player, InventoryConstants.EarringLeftSlot, Storages.Inventory, 20, Storages.Inventory).ConfigureAwait(false);

        Assert.That(player.Inventory.GetItem(20), Is.SameAs(earring));
        Assert.That(player.Inventory.EquippedItems, Does.Not.Contain(earring));
        Assert.That(player.Attributes[Stats.MaximumHealth], Is.EqualTo(healthBefore).Within(0.01));
    }

    /// <summary>
    /// Tests that both ear slots take an earring, that both add their stats,
    /// and that the multiplicative damage power-up really applies.
    /// </summary>
    [Test]
    public async ValueTask EarringFitsBothEarSlotsAsync()
    {
        var player = await this.CreatePlayerAsync().ConfigureAwait(false);
        var vitality = await this.AddToBagAsync(player, CustomItemNumbers.EarringOfVitalityNumber, 20).ConfigureAwait(false);
        var fury = await this.AddToBagAsync(player, CustomItemNumbers.EarringOfFuryNumber, 21).ConfigureAwait(false);
        var healthBefore = player.Attributes![Stats.MaximumHealth];
        var damageBefore = player.Attributes[Stats.MaximumPhysBaseDmg];
        Assert.That(damageBefore, Is.GreaterThan(0), "The base damage must be above 0, otherwise a multiplier can't be observed.");

        await new MoveItemAction().MoveItemAsync(player, 21, Storages.Inventory, InventoryConstants.EarringRightSlot, Storages.Inventory).ConfigureAwait(false);

        Assert.That(player.Inventory!.GetItem(InventoryConstants.EarringRightSlot), Is.SameAs(fury));
        Assert.That(player.Attributes[Stats.MaximumPhysBaseDmg], Is.EqualTo(damageBefore * 1.05f).Within(0.01));

        await new MoveItemAction().MoveItemAsync(player, 20, Storages.Inventory, InventoryConstants.EarringLeftSlot, Storages.Inventory).ConfigureAwait(false);

        Assert.That(player.Inventory.GetItem(InventoryConstants.EarringLeftSlot), Is.SameAs(vitality));
        Assert.That(player.Inventory.EquippedItems, Is.SupersetOf(new[] { vitality, fury }));
        Assert.That(player.Attributes[Stats.MaximumHealth], Is.EqualTo(healthBefore + 300).Within(0.01));
        Assert.That(player.Attributes[Stats.MaximumPhysBaseDmg], Is.GreaterThan(damageBefore));
    }

    /// <summary>
    /// Tests that the earring slots only take earrings, and that earrings don't fit into other equipment slots.
    /// </summary>
    /// <param name="itemGroup">The group of the item.</param>
    /// <param name="itemNumber">The number of the item.</param>
    /// <param name="toSlot">The target slot.</param>
    [TestCase(13, 8, 236)] // Ring of Ice -> earring slot
    [TestCase(0, 0, 237)] // Kris -> earring slot
    [TestCase(13, CustomItemNumbers.EarringOfVitalityNumber, 10)] // earring -> ring slot
    [TestCase(13, CustomItemNumbers.EarringOfVitalityNumber, 2)] // earring -> helm slot
    public async ValueTask EarringSlotsRejectOtherItemsAsync(byte itemGroup, short itemNumber, byte toSlot)
    {
        var player = await this.CreatePlayerAsync().ConfigureAwait(false);
        var definition = this._gameConfiguration.Items.First(i => i.Group == itemGroup && i.Number == itemNumber);
        var item = player.PersistenceContext.CreateNew<Item>();
        item.Definition = definition;
        item.Durability = definition.Durability;
        Assert.That(await player.Inventory!.AddItemAsync(20, item).ConfigureAwait(false), Is.True);

        await new MoveItemAction().MoveItemAsync(player, 20, Storages.Inventory, toSlot, Storages.Inventory).ConfigureAwait(false);

        Assert.That(player.Inventory.GetItem(20), Is.SameAs(item));
        Assert.That(player.Inventory.GetItem(toSlot), Is.Null);
        Assert.That(player.Inventory.EquippedItems, Does.Not.Contain(item));
    }

    /// <summary>
    /// Tests that an earring below the required level isn't worn.
    /// </summary>
    [Test]
    public async ValueTask EarringBelowRequiredLevelIsRejectedAsync()
    {
        var player = await this.CreatePlayerAsync().ConfigureAwait(false);
        player.Attributes![Stats.Level] = 149;
        var earring = await this.AddToBagAsync(player, CustomItemNumbers.EarringOfVitalityNumber, 20).ConfigureAwait(false);

        await new MoveItemAction().MoveItemAsync(player, 20, Storages.Inventory, InventoryConstants.EarringLeftSlot, Storages.Inventory).ConfigureAwait(false);

        Assert.That(player.Inventory!.GetItem(20), Is.SameAs(earring));
        Assert.That(player.Inventory.GetItem(InventoryConstants.EarringLeftSlot), Is.Null);
    }

    /// <summary>
    /// Tests that an earring which was saved in a slot of the character is worn when the inventory is created.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async ValueTask EarringsLoadFromSavedCharacterAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync(this._gameContext).ConfigureAwait(false);
        var character = player.SelectedCharacter!;
        character.Attributes.First(a => a.Definition == Stats.Level).Value = 150;
        var earring = player.PersistenceContext.CreateNew<Item>();
        earring.Definition = this.GetEarringDefinition(CustomItemNumbers.EarringOfVitalityNumber);
        earring.Durability = 50;
        earring.ItemSlot = InventoryConstants.EarringRightSlot;
        character.Inventory!.Items.Add(earring);

        var other = await PlayerTestHelper.CreatePlayerAsync(this._gameContext).ConfigureAwait(false);
        other.Attributes![Stats.Level] = 150;
        var healthWithoutEarring = other.Attributes[Stats.MaximumHealth];
        await other.SetSelectedCharacterAsync(character).ConfigureAwait(false);
        other.Attributes![Stats.Level] = 150;

        Assert.That(other.Inventory!.GetItem(InventoryConstants.EarringRightSlot), Is.SameAs(earring));
        Assert.That(other.Inventory.EquippedItems, Does.Contain(earring));
        Assert.That(other.Attributes[Stats.MaximumHealth], Is.EqualTo(healthWithoutEarring + 300).Within(0.01));
    }

    /// <summary>
    /// Tests that a pickup never uses the earring slots, even if every other slot is taken.
    /// </summary>
    [Test]
    public async ValueTask PickupNeverUsesEarringSlotsAsync()
    {
        var player = await this.CreatePlayerAsync().ConfigureAwait(false);
        var filler = this._gameConfiguration.Items.First(i => i is { Width: 1, Height: 1 } && i.Group == 14);
        foreach (var slot in player.Inventory!.FreeSlots.ToList())
        {
            var item = player.PersistenceContext.CreateNew<Item>();
            item.Definition = filler;
            item.Durability = 1;
            Assert.That(await player.Inventory.AddItemAsync(slot, item).ConfigureAwait(false), Is.True);
        }

        var extra = player.PersistenceContext.CreateNew<Item>();
        extra.Definition = filler;
        extra.Durability = 1;

        Assert.That(player.Inventory.FreeSlots, Is.Empty);
        Assert.That(player.Inventory.CheckInvSpace(extra), Is.Null);
        Assert.That(await player.Inventory.AddItemAsync(extra).ConfigureAwait(false), Is.False);
        Assert.That(player.Inventory.GetItem(InventoryConstants.EarringLeftSlot), Is.Null);
        Assert.That(player.Inventory.GetItem(InventoryConstants.EarringRightSlot), Is.Null);
    }

    /// <summary>
    /// Tests that removing a worn earring, which is what selling or dropping it does, takes its stats away like for every other worn item.
    /// </summary>
    [Test]
    public async ValueTask RemovingWornEarringTakesStatsAwayAsync()
    {
        var player = await this.CreatePlayerAsync().ConfigureAwait(false);
        var earring = await this.AddToBagAsync(player, CustomItemNumbers.EarringOfVitalityNumber, 20).ConfigureAwait(false);
        var healthBefore = player.Attributes![Stats.MaximumHealth];
        await new MoveItemAction().MoveItemAsync(player, 20, Storages.Inventory, InventoryConstants.EarringLeftSlot, Storages.Inventory).ConfigureAwait(false);

        await player.Inventory!.RemoveItemAsync(earring).ConfigureAwait(false);

        Assert.That(player.Inventory.GetItem(InventoryConstants.EarringLeftSlot), Is.Null);
        Assert.That(player.Attributes[Stats.MaximumHealth], Is.EqualTo(healthBefore).Within(0.01));
    }

    private ItemDefinition GetEarringDefinition(short number)
    {
        return this._gameConfiguration.Items.First(i => i.Group == 13 && i.Number == number);
    }

    private async ValueTask<Player> CreatePlayerAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync(this._gameContext).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
        player.Attributes![Stats.Level] = 150;
        player.Attributes.AddElement(new SimpleElement(100, AggregateType.AddRaw), Stats.MaximumPhysBaseDmg);

        // The earrings are qualified for the classes of the configuration, not for the one of the test character.
        player.SelectedCharacter!.CharacterClass = this._gameConfiguration.CharacterClasses.First();

        return player;
    }

    private async ValueTask<Item> AddToBagAsync(Player player, short number, byte slot)
    {
        var item = player.PersistenceContext.CreateNew<Item>();
        item.Definition = this.GetEarringDefinition(number);
        item.Durability = item.Definition.Durability;
        Assert.That(await player.Inventory!.AddItemAsync(slot, item).ConfigureAwait(false), Is.True);
        return item;
    }
}
