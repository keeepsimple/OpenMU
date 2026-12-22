// <copyright file="CharacterWriteOperations.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations;

using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Administration;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.AdminAuth;

/// <summary>Edits offline characters under an exclusive login-server reservation.</summary>
/// <param name="persistence">The persistence provider.</param>
/// <param name="configurations">The configuration source.</param>
/// <param name="login">The login coordinator.</param>
/// <param name="executor">The audit executor.</param>
/// <param name="confirmations">The preview coordinator.</param>
/// <param name="settings">The write policy.</param>
public sealed class CharacterWriteOperations(IPersistenceContextProvider persistence, IDataSource<GameConfiguration> configurations, ILoginServer login, AdminOperationExecutor executor, AdminChangeConfirmation confirmations, AdminWriteSettings settings)
{
    private static readonly IReadOnlyDictionary<string, AttributeDefinition> EditableStats = new Dictionary<string, AttributeDefinition>(StringComparer.Ordinal)
    {
        ["level"] = Stats.Level,
        ["masterLevel"] = Stats.MasterLevel,
        ["resets"] = Stats.Resets,
        ["strength"] = Stats.BaseStrength,
        ["agility"] = Stats.BaseAgility,
        ["vitality"] = Stats.BaseVitality,
        ["energy"] = Stats.BaseEnergy,
        ["leadership"] = Stats.BaseLeadership,
    };

    /// <summary>Updates level, stats, money, class or position of an offline character after preview.</summary>
    /// <param name="characterName">The exact character name.</param>
    /// <param name="patch">JSON object: level, masterLevel, resets, strength, agility, vitality, energy, leadership, money, characterClassNumber, mapNumber, x, y.</param>
    /// <param name="apply">Whether to apply the confirmed preview.</param>
    /// <param name="confirmationToken">The preview token.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The preview or applied result.</returns>
    [AdminOperation(AdminRole.Operator, ReadOnly = false)]
    public ValueTask<JsonObject> UpdateAsync(string characterName, string patch, bool apply, string? confirmationToken, CancellationToken cancellationToken)
        => this.ChangeAsync(characterName, patch, null, null, null, false, apply, confirmationToken, cancellationToken);

    /// <summary>Adds one plain item to an offline character's bag or vault, respecting item dimensions.</summary>
    /// <param name="characterName">The exact character name.</param>
    /// <param name="itemId">The item definition identifier.</param>
    /// <param name="level">The item level, bounded by the definition.</param>
    /// <param name="vault">Whether to use the account vault instead of the bag.</param>
    /// <param name="apply">Whether to apply the preview.</param>
    /// <param name="confirmationToken">The preview token.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The proposed slot and item, or applied result.</returns>
    [AdminOperation(AdminRole.Operator, ReadOnly = false)]
    public ValueTask<JsonObject> AddItemAsync(string characterName, Guid itemId, byte level, bool vault, bool apply, string? confirmationToken, CancellationToken cancellationToken)
        => this.ChangeAsync(characterName, "{}", itemId, level, null, vault, apply, confirmationToken, cancellationToken);

    /// <summary>Adds one fully specified item with options, luck, skill, excellent options and sockets to an offline character's bag or vault.</summary>
    /// <param name="characterName">The exact character name.</param>
    /// <param name="item">The item specification.</param>
    /// <param name="vault">Whether to use the account vault instead of the bag.</param>
    /// <param name="apply">Whether to apply the preview.</param>
    /// <param name="confirmationToken">The preview token.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The proposed slot and item, or applied result.</returns>
    [AdminOperation(AdminRole.Operator, ReadOnly = false)]
    [NotExposedToAgents("GM tool REST API offline item creation; agents use players_give_item for live characters.")]
    public ValueTask<JsonObject> AddSpecifiedItemAsync(string characterName, ItemSpecification item, bool vault, bool apply, string? confirmationToken, CancellationToken cancellationToken)
        => this.ChangeAsync(characterName, "{}", null, null, item, vault, apply, confirmationToken, cancellationToken);

    private static JsonObject Snapshot(Character character) => new()
    {
        ["id"] = character.Id.ToString(),
        ["stats"] = JsonSerializer.SerializeToNode(character.Attributes.OrderBy(a => a.Definition.Id).Select(a => new { id = a.Definition.Id, a.Value })),
        ["money"] = character.Inventory?.Money,
        ["mapId"] = character.CurrentMap?.GetId().ToString(),
        ["characterClassNumber"] = character.CharacterClass?.Number,
        ["x"] = character.PositionX,
        ["y"] = character.PositionY,
    };

    private static void ValidateStats(JsonObject patch, Character character, GameConfiguration config)
    {
        foreach (var (field, value) in patch)
        {
            if (EditableStats.TryGetValue(field, out var definition))
            {
                var existing = character.Attributes.SingleOrDefault(a => a.Definition.Id == definition.Id);
                var maximum = field == "level" ? config.MaximumLevel : field == "masterLevel" ? config.MaximumMasterLevel : existing?.Definition.MaximumValue ?? int.MaxValue;
                if (value is not JsonValue scalar || !scalar.TryGetValue<int>(out var number) || number < (field == "level" ? 1 : 0) || number > maximum
                    || existing is null)
                {
                    throw new AdminOperationException("A stat is missing or outside its configured range. Use characters_get to inspect it.", AdminOperationErrorKind.InvalidInput);
                }
            }
            else if (field == "characterClassNumber")
            {
                if (value is not JsonValue scalar || !scalar.TryGetValue<int>(out var number) || number < 0 || number > byte.MaxValue
                    || config.CharacterClasses.All(c => c.Number != number))
                {
                    throw new AdminOperationException("The character class number is unknown. Use the catalog classes to select it.", AdminOperationErrorKind.InvalidInput);
                }
            }
            else if (field is "money" or "mapNumber" or "x" or "y")
            {
                if (value is not JsonValue scalar || !scalar.TryGetValue<int>(out var number) || number < 0
                    || (field is "x" or "y" && number > byte.MaxValue) || (field == "money" && number > config.MaximumInventoryMoney)
                    || (field == "mapNumber" && config.Maps.All(m => m.Number != number)))
                {
                    throw new AdminOperationException("Money or position is outside its configured range.", AdminOperationErrorKind.InvalidInput);
                }
            }
            else
            {
                throw new AdminOperationException($"Unknown {nameof(character)} field. Allowed fields: level, masterLevel, resets, strength, agility, vitality, energy, leadership, money, characterClassNumber, mapNumber, x, y.", AdminOperationErrorKind.InvalidInput);
            }
        }
    }

    private async ValueTask<JsonObject> ChangeAsync(string characterName, string patch, Guid? itemId, byte? plainLevel, ItemSpecification? specification, bool vault, bool apply, string? token, CancellationToken cancellationToken)
    {
        var actor = await AdminChangeExecution.RequireAsync(executor, settings, AdminRoles.Operator, cancellationToken).ConfigureAwait(false);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(1));
        cancellationToken = timeout.Token;
        using var gate = apply ? await confirmations.Gate.LockAsync(cancellationToken).ConfigureAwait(false) : null;
        using var read = new ConfigurationReadScope();
        await read.LoadAsync(persistence, configurations, cancellationToken).ConfigureAwait(false);
        var config = read.Configuration;
        using var context = persistence.CreateNewPlayerContext(config);
        var account = await context.GetAccountByCharacterNameAsync(characterName, cancellationToken).ConfigureAwait(false)
            ?? throw new AdminOperationException("Character not found.", AdminOperationErrorKind.InvalidInput);
        if (account.State is not (AccountState.Normal or AccountState.Banned or AccountState.TemporarilyBanned))
        {
            await executor.RequireAsync(AdminRoles.Administrator, cancellationToken).ConfigureAwait(false);
        }

        var reservationId = RandomNumberGenerator.GetInt32(byte.MaxValue + 1, int.MaxValue);
        JsonObject? result = null;
        Exception? operationFailure = null;
        try
        {
            if (!await login.TryReserveAccountAsync(account.LoginName, reservationId).ConfigureAwait(false))
            {
                throw new AdminOperationException("The account is online, reserved, or its login state is unavailable. Disconnect it first; in distributed deployments, log in and out once to initialize a new account's login state.");
            }

            // Reload only after the login reservation: an online session may have saved just before it was acquired.
            using var edit = persistence.CreateNewPlayerContext(config);
            account = await edit.GetAccountByCharacterNameAsync(characterName, cancellationToken).ConfigureAwait(false)
                ?? throw new AdminOperationException("Character no longer exists.");
            var character = account.Characters.Single(c => c.Name == characterName);
            if (account.State is not (AccountState.Normal or AccountState.Banned or AccountState.TemporarilyBanned) || character.CharacterStatus == CharacterStatus.GameMaster)
            {
                await executor.RequireAsync(AdminRoles.Administrator, cancellationToken).ConfigureAwait(false);
            }

            var before = Snapshot(character);
            before["accountState"] = account.State.ToString();
            before["characterStatus"] = character.CharacterStatus.ToString();
            var changes = ConfigurationPatch.Parse(patch);
            ValidateStats(changes, character, config);
            var after = before.DeepClone().AsObject();
            ItemStorage? storage = null;
            DataModel.Configuration.Items.ItemDefinition? definition = null;
            byte? slot = null;
            TemporaryItem? temporaryItem = null;
            var requestedLevel = specification?.Level ?? plainLevel ?? 0;
            if (specification is not null)
            {
                definition = config.Items.FirstOrDefault(d => d.Group == specification.Group && d.Number == specification.Number)
                    ?? throw new AdminOperationException("Item definition not found.", AdminOperationErrorKind.InvalidInput);
                if (!GameMasterItemFactory.IsValid(definition, specification))
                {
                    throw new AdminOperationException("The item or its options are outside the configured definition.", AdminOperationErrorKind.InvalidInput);
                }
            }

            if (specification is not null || itemId is not null)
            {
                if (definition is null)
                {
                    var requestedDefinitionId = itemId ?? throw new AdminOperationException("Item definition not found.", AdminOperationErrorKind.InvalidInput);
                    definition = config.Items.SingleOrDefault(d => d.GetId() == requestedDefinitionId)
                        ?? throw new AdminOperationException("Item definition not found.", AdminOperationErrorKind.InvalidInput);
                }

                if (requestedLevel > definition.MaximumItemLevel)
                {
                    throw new AdminOperationException("The requested item level exceeds its definition's maximum.", AdminOperationErrorKind.InvalidInput);
                }

                storage = vault ? account.Vault : character.Inventory;
                if (storage is null)
                {
                    throw new AdminOperationException("The character has no inventory or the account has no vault. Open it in game first.");
                }

                // Use detached storage/items for placement checks: Storage repairs malformed layouts in its constructor.
                // An item which finds no place, e.g. because its definition grew, waits for space in the inventory
                // when the storage is loaded in the game, so it takes no place here.
                var detached = new PreviewStorage(storage);
                Func<Item, bool> ignoreItemWithoutPlace = _ => false;
                var grid = vault
                    ? new Storage(InventoryConstants.WarehouseSize, 0, 0, detached, ignoreItemWithoutPlace)
                    : new Storage(
                        InventoryConstants.GetInventorySize(0),
                        InventoryConstants.EquippableSlotsCount,
                        0,
                        new ItemStorageAdapter(detached, 0, InventoryConstants.GetInventorySize(0)),
                        ignoreItemWithoutPlace);
                slot = grid.CheckInvSpace(new Item { Definition = definition, Level = requestedLevel });
                if (slot is null)
                {
                    throw new AdminOperationException("The base bag or vault has no free rectangle for this item. Free space first.");
                }

                if (specification is not null)
                {
                    temporaryItem = GameMasterItemFactory.CreateItem(definition, specification);
                }

                before["storage"] = JsonSerializer.SerializeToNode(storage.Items.OrderBy(i => i.ItemSlot).Select(i => new { id = i.GetId(), i.ItemSlot, definitionId = i.Definition?.GetId(), i.Level, i.Durability }));
                if (temporaryItem is not null)
                {
                    after["addItem"] = JsonSerializer.SerializeToNode(new
                    {
                        itemId = definition.GetId(),
                        level = requestedLevel,
                        vault,
                        slot,
                        skill = temporaryItem.HasSkill,
                        socketCount = temporaryItem.SocketCount,
                        options = temporaryItem.ItemOptions.Select(o => new
                        {
                            optionType = o.ItemOption?.OptionType is { } optionType ? optionType.Name.ValueInNeutralLanguage : null,
                            o.Level,
                            o.Index,
                            name = o.ItemOption?.PowerUpDefinition?.TargetAttribute?.Designation,
                        }),
                    });
                }
                else
                {
                    after["addItem"] = JsonSerializer.SerializeToNode(new { itemId = definition.GetId(), level = requestedLevel, vault, slot });
                }
            }
            else
            {
                after["requestedValues"] = changes.DeepClone();
            }

            var operation = specification is not null ? "characters_add_spec_item" : itemId is null ? "characters_update" : "characters_add_item";
            result = await AdminChangeExecution.RunAsync(
                executor,
                confirmations,
                actor,
                AdminRoles.Operator,
                operation,
                new { characterName, patch, itemId, level = requestedLevel, vault, specification },
                new JsonObject { ["before"] = before, ["after"] = after },
                apply,
                token,
                async () =>
                {
                    foreach (var (field, value) in changes)
                    {
                        var number = value!.GetValue<int>();
                        if (EditableStats.TryGetValue(field, out var stat))
                        {
                            character.Attributes.Single(a => a.Definition.Id == stat.Id).Value = number;
                        }
                        else
                        {
                            switch (field)
                            {
                                case "money":
                                    (character.Inventory ?? throw new AdminOperationException("Inventory is missing.")).Money = number;
                                    break;
                                case "characterClassNumber":
                                    character.CharacterClass = config.CharacterClasses.FirstOrDefault(c => c.Number == number)
                                        ?? throw new AdminOperationException("Unknown character class number.", AdminOperationErrorKind.InvalidInput);
                                    break;
                                case "mapNumber":
                                    character.CurrentMap = config.Maps.Single(m => m.Number == number);
                                    break;
                                case "x":
                                    character.PositionX = (byte)number;
                                    break;
                                case "y":
                                    character.PositionY = (byte)number;
                                    break;
                                default:
                                    throw new AdminOperationException("Unknown character field.", AdminOperationErrorKind.InvalidInput);
                            }
                        }
                    }

                    if (definition is not null && storage is not null && slot is { } freeSlot)
                    {
                        var item = edit.CreateNew<Item>();
                        item.Definition = definition;
                        item.Level = temporaryItem?.Level ?? requestedLevel;
                        item.Durability = temporaryItem?.Durability ?? definition.Durability;
                        item.ItemSlot = freeSlot;
                        if (temporaryItem is not null)
                        {
                            item.HasSkill = temporaryItem.HasSkill;
                            item.SocketCount = temporaryItem.SocketCount;
                            foreach (var option in temporaryItem.ItemOptions)
                            {
                                var optionLink = edit.CreateNew<ItemOptionLink>();
                                optionLink.ItemOption = option.ItemOption;
                                optionLink.Level = option.Level;
                                optionLink.Index = option.Index;
                                item.ItemOptions.Add(optionLink);
                            }

                            foreach (var setGroup in temporaryItem.ItemSetGroups)
                            {
                                item.ItemSetGroups.Add(setGroup);
                            }
                        }

                        storage.Items.Add(item);
                    }

                    await AdminChangeExecution.SaveAsync(edit, cancellationToken).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            operationFailure = exception;
        }

        try
        {
            // Also release after a lost reserve response; ownership checking makes this safe for online accounts.
            await login.ReleaseAccountReservationAsync(account.LoginName, reservationId).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            throw new AdminOperationException(
                "The offline edit or preview finished, but releasing its login reservation could not be confirmed. Check the current state and login coordination before retrying.",
                AdminOperationErrorKind.Uncertain,
                operationFailure is null ? exception : new AggregateException(operationFailure, exception));
        }

        if (operationFailure is not null)
        {
            ExceptionDispatchInfo.Capture(operationFailure).Throw();
        }

        return result ?? throw new InvalidOperationException("The offline operation produced no result.");
    }

    private sealed class PreviewStorage : ItemStorage
    {
        internal PreviewStorage(ItemStorage source)
        {
            this.Items = source.Items.Select(i => new Item { Definition = i.Definition, ItemSlot = i.ItemSlot, Level = i.Level }).ToList();
        }
    }
}
