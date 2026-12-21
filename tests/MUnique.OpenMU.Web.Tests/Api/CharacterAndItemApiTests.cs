// <copyright file="CharacterAndItemApiTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Api;

using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Web.AdminPanel.Auth;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>Exercises offline character/item editing and live player REST routes with preview and apply.</summary>
[TestFixture]
public sealed class CharacterAndItemApiTests
{
    private McpIntegrationTests _host = null!;
    private HttpClient _http = null!;
    private GameConfiguration _config = null!;
    private IPersistenceContextProvider _persistence = null!;

    /// <summary>Starts an isolated host and configures one item, one class and an inventory.</summary>
    [SetUp]
    public async Task SetUpAsync()
    {
        this._host = new McpIntegrationTests();
        await this._host.SetUpAsync().ConfigureAwait(false);
        this._http = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new Uri(this._host.App.Urls.Single()) };
        this._http.DefaultRequestHeaders.Add("X-Api-Key", "omu_mcp-admin-test");
        this._config = await this._host.App.Services.GetRequiredService<IDataSource<GameConfiguration>>().GetOwnerAsync().ConfigureAwait(false);
        this._persistence = this._host.App.Services.GetRequiredService<IPersistenceContextProvider>();
        this._config.MaximumLevel = 400;
        this._config.MaximumMasterLevel = 200;
        this._config.MaximumInventoryMoney = 100000;
        this._config.Maps.Single().TerrainData = new byte[ushort.MaxValue + 3];
        var item = this._config.Items.First();
        item.Group = 0;
        item.Number = 1;
        item.Width = 1;
        item.Height = 1;
        item.MaximumItemLevel = 15;
        item.MaximumSockets = 3;
        item.Durability = 20;
        using (var configContext = this._persistence.CreateNewContext())
        {
            var characterClass = configContext.CreateNew<CharacterClass>();
            characterClass.Number = 16;
            characterClass.Name = "Dark Knight";
            this._config.CharacterClasses.Add(characterClass);
        }

        using (var context = this._persistence.CreateNewPlayerContext(this._config))
        {
            var account = await context.GetAccountByLoginNameAsync("tester").ConfigureAwait(false);
            var character = account!.Characters.Single();
            character.Inventory = context.CreateNew<ItemStorage>();
            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        var login = Mock.Get(this._host.App.Services.GetRequiredService<ILoginServer>());
        login.Setup(l => l.TryReserveAccountAsync("tester", It.IsAny<int>())).ReturnsAsync(true);
    }

    /// <summary>Stops the isolated host.</summary>
    [TearDown]
    public async Task TearDownAsync()
    {
        this._http?.Dispose();
        await this._host.TearDownAsync().ConfigureAwait(false);
    }

    /// <summary>Offline PATCH previews, requires confirmation, changes money and class, and audits the apply.</summary>
    [Test]
    public async Task PatchesOfflineCharacterWithPreviewAsync()
    {
        var body = new { money = 250, characterClassNumber = 16 };
        using var preview = await this._http.PatchAsJsonAsync("/api/characters/Hero", body).ConfigureAwait(false);
        Assert.That(preview.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var previewJson = await preview.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        var token = previewJson.GetProperty("confirmationToken").GetString();
        Assert.That(token, Is.Not.Null.And.Not.Empty);

        using (var context = this._persistence.CreateNewPlayerContext(this._config))
        {
            var unchanged = await context.GetAccountByCharacterNameAsync("Hero").ConfigureAwait(false);
            Assert.That(unchanged!.Characters.Single().Inventory!.Money, Is.Zero);
        }

        using var applied = await this._http.PatchAsJsonAsync("/api/characters/Hero", new { money = 250, characterClassNumber = 16, apply = true, confirmationToken = token }).ConfigureAwait(false);
        Assert.That(applied.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await applied.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("status").GetString(), Is.EqualTo("applied"));

        using (var context = this._persistence.CreateNewPlayerContext(this._config))
        {
            var updated = await context.GetAccountByCharacterNameAsync("Hero").ConfigureAwait(false);
            var character = updated!.Characters.Single();
            Assert.That(character.Inventory!.Money, Is.EqualTo(250));
            Assert.That(character.CharacterClass!.Number, Is.EqualTo(16));
        }

        using var invalidClass = await this._http.PatchAsJsonAsync("/api/characters/Hero", new { characterClassNumber = 999 }).ConfigureAwait(false);
        Assert.That(invalidClass.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    /// <summary>Offline item creation validates socket count, previews, applies and stores the requested options.</summary>
    [Test]
    public async Task AddsSpecifiedOfflineItemWithSocketsAsync()
    {
        using var invalid = await this._http.PostAsJsonAsync("/api/characters/Hero/items", new { group = 0, number = 1, level = 7, socketCount = 5 }).ConfigureAwait(false);
        Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var preview = await this._http.PostAsJsonAsync("/api/characters/Hero/items", new { group = 0, number = 1, level = 7, socketCount = 2 }).ConfigureAwait(false);
        Assert.That(preview.StatusCode, Is.EqualTo(HttpStatusCode.OK), await preview.Content.ReadAsStringAsync().ConfigureAwait(false));
        var token = (await preview.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("confirmationToken").GetString();

        using var applied = await this._http.PostAsJsonAsync("/api/characters/Hero/items", new { group = 0, number = 1, level = 7, socketCount = 2, apply = true, confirmationToken = token }).ConfigureAwait(false);
        Assert.That(applied.StatusCode, Is.EqualTo(HttpStatusCode.OK), await applied.Content.ReadAsStringAsync().ConfigureAwait(false));

        using var context = this._persistence.CreateNewPlayerContext(this._config);
        var account = await context.GetAccountByCharacterNameAsync("Hero").ConfigureAwait(false);
        var stored = account!.Characters.Single().Inventory!.Items.Single();
        Assert.That(stored.Level, Is.EqualTo(7));
        Assert.That(stored.SocketCount, Is.EqualTo(2));
        Assert.That(stored.Definition!.Group, Is.Zero);
        Assert.That(stored.Definition.Number, Is.EqualTo(1));
    }

    /// <summary>Live level, teleport, item, read and ban routes are routed to the owning server.</summary>
    [Test]
    public async Task LivePlayerRoutesUseOwningServerAsync()
    {
        var server = new Mock<IGameServer>();
        server.SetupGet(s => s.Id).Returns(4);
        server.SetupGet(s => s.Type).Returns(ServerType.GameServer);
        server.SetupGet(s => s.ServerState).Returns(ServerState.Started);
        server.Setup(s => s.BanPlayerAsync("Hero")).ReturnsAsync(true);
        var live = server.As<IGameServerAdministration>();
        var player = new LivePlayerInfo(Guid.NewGuid(), "tester", "Hero", 0, 100, 100, 10, 2, 42, false);
        live.Setup(s => s.GetPlayerAsync("Hero", It.IsAny<CancellationToken>())).ReturnsAsync(player);
        live.Setup(s => s.GetPlayerSnapshotAsync(It.IsAny<CancellationToken>())).ReturnsAsync([player]);
        live.Setup(s => s.SetLevelAsync("Hero", player.CharacterId, 100, false, It.IsAny<CancellationToken>())).ReturnsAsync(GameServerAdminResult.Success);
        live.Setup(s => s.TeleportAsync("Hero", player.CharacterId, 0, 120, 121, It.IsAny<CancellationToken>())).ReturnsAsync(GameServerAdminResult.Success);
        live.Setup(s => s.GiveItemAsync("Hero", player.CharacterId, It.IsAny<ItemSpecification>(), It.IsAny<CancellationToken>())).ReturnsAsync(GameServerAdminResult.Success);
        Mock.Get(this._host.App.Services.GetRequiredService<IServerProvider>()).SetupGet(s => s.Servers).Returns([server.Object]);

        using (var liveRead = await this._http.GetAsync("/api/players/Hero/live").ConfigureAwait(false))
        {
            Assert.That(liveRead.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using (var online = await this._http.GetAsync("/api/players/online?mapNumber=0").ConfigureAwait(false))
        {
            Assert.That(online.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That((await online.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("total").GetInt32(), Is.EqualTo(1));
        }

        var levelArgs = new { level = 100 };
        var levelToken = await this.PreviewAsync("/api/players/Hero/level", levelArgs).ConfigureAwait(false);
        using (var appliedLevel = await this._http.PostAsJsonAsync("/api/players/Hero/level", new { level = 100, apply = true, confirmationToken = levelToken }).ConfigureAwait(false))
        {
            Assert.That(appliedLevel.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        var teleportArgs = new { mapNumber = 0, x = 120, y = 121 };
        var teleportToken = await this.PreviewAsync("/api/players/Hero/teleport", teleportArgs).ConfigureAwait(false);
        using (var appliedTeleport = await this._http.PostAsJsonAsync("/api/players/Hero/teleport", new { mapNumber = 0, x = 120, y = 121, apply = true, confirmationToken = teleportToken }).ConfigureAwait(false))
        {
            Assert.That(appliedTeleport.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        var itemArgs = new { group = 0, number = 1, level = 7, socketCount = 2 };
        var itemToken = await this.PreviewAsync("/api/players/Hero/items", itemArgs).ConfigureAwait(false);
        using (var appliedItem = await this._http.PostAsJsonAsync("/api/players/Hero/items", new { group = 0, number = 1, level = 7, socketCount = 2, apply = true, confirmationToken = itemToken }).ConfigureAwait(false))
        {
            Assert.That(appliedItem.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using (var banned = await this._http.PostAsJsonAsync("/api/players/Hero/ban", new { reason = "Test ban" }).ConfigureAwait(false))
        {
            Assert.That(banned.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        live.Verify(s => s.SetLevelAsync("Hero", player.CharacterId, 100, false, It.IsAny<CancellationToken>()), Times.Once);
        live.Verify(s => s.TeleportAsync("Hero", player.CharacterId, 0, 120, 121, It.IsAny<CancellationToken>()), Times.Once);
        live.Verify(s => s.GiveItemAsync("Hero", player.CharacterId, It.Is<ItemSpecification>(i => i.SocketCount == 2 && i.Level == 7), It.IsAny<CancellationToken>()), Times.Once);
        server.Verify(s => s.BanPlayerAsync("Hero"), Times.Once);
    }

    /// <summary>Viewers cannot call character or item writes.</summary>
    [Test]
    public async Task ViewerCannotWriteCharactersOrItemsAsync()
    {
        this._http.DefaultRequestHeaders.Clear();
        this._http.DefaultRequestHeaders.Add("X-Api-Key", "omu_viewer-key-for-mcp-integration-tests");
        using var patch = await this._http.PatchAsJsonAsync("/api/characters/Hero", new { money = 10 }).ConfigureAwait(false);
        using var item = await this._http.PostAsJsonAsync("/api/characters/Hero/items", new { group = 0, number = 1 }).ConfigureAwait(false);
        Assert.That(patch.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(item.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    /// <summary>Supports raw patch strings, vault item delivery with options, reservation conflicts and payload validation.</summary>
    [Test]
    public async Task SupportsRawPatchStringVaultDeliveryAndRejectsInvalidPayloadsAsync()
    {
        var item = this._config.Items.First();
        using (var configContext = this._persistence.CreateNewContext())
        {
            var skill = configContext.CreateNew<Skill>();
            skill.Name = "Slash";
            item.Skill = skill;

            var optionDefinition = configContext.CreateNew<ItemOptionDefinition>();
            var luckOption = configContext.CreateNew<IncreasableItemOption>();
            luckOption.OptionType = ItemOptionTypes.Luck;
            optionDefinition.PossibleOptions.Add(luckOption);

            var normalOption = configContext.CreateNew<IncreasableItemOption>();
            normalOption.OptionType = ItemOptionTypes.Option;
            var levelOne = configContext.CreateNew<ItemOptionOfLevel>();
            levelOne.Level = 1;
            normalOption.LevelDependentOptions.Add(levelOne);
            optionDefinition.PossibleOptions.Add(normalOption);

            var excellentOption = configContext.CreateNew<IncreasableItemOption>();
            excellentOption.OptionType = ItemOptionTypes.Excellent;
            excellentOption.Number = 1;
            optionDefinition.PossibleOptions.Add(excellentOption);
            item.PossibleItemOptions.Add(optionDefinition);
        }

        using (var context = this._persistence.CreateNewPlayerContext(this._config))
        {
            var account = await context.GetAccountByLoginNameAsync("tester").ConfigureAwait(false);
            account!.Vault = context.CreateNew<ItemStorage>();
            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        using (var previewRaw = await this._http.PatchAsJsonAsync("/api/characters/Hero", new { patch = "{\"money\":750}", apply = false }).ConfigureAwait(false))
        {
            Assert.That(previewRaw.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var rawToken = (await previewRaw.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("confirmationToken").GetString();
            using var applyRaw = await this._http.PatchAsJsonAsync("/api/characters/Hero", new { patch = "{\"money\":750}", apply = true, confirmationToken = rawToken }).ConfigureAwait(false);
            Assert.That(applyRaw.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        foreach (var invalidBody in new object[]
        {
            new { money = 10, apply = "not-a-bool" },
            new { money = 10, confirmationToken = 12345 },
            new { unknownStatField = 10 },
            new { x = 300 },
            new { money = 500000 },
        })
        {
            using var invalid = await this._http.PatchAsJsonAsync("/api/characters/Hero", invalidBody).ConfigureAwait(false);
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        var vaultRequest = new
        {
            group = 0,
            number = 1,
            level = 9,
            skill = true,
            luck = true,
            optionLevel = 1,
            excellentOptions = 1,
            socketCount = 1,
            vault = true,
        };
        var vaultToken = await this.PreviewAsync("/api/characters/Hero/items", vaultRequest).ConfigureAwait(false);
        using (var vaultApplied = await this._http.PostAsJsonAsync(
            "/api/characters/Hero/items",
            new
            {
                group = 0,
                number = 1,
                level = 9,
                skill = true,
                luck = true,
                optionLevel = 1,
                excellentOptions = 1,
                socketCount = 1,
                vault = true,
                apply = true,
                confirmationToken = vaultToken,
            }).ConfigureAwait(false))
        {
            Assert.That(vaultApplied.StatusCode, Is.EqualTo(HttpStatusCode.OK), await vaultApplied.Content.ReadAsStringAsync().ConfigureAwait(false));
        }

        using (var verifyContext = this._persistence.CreateNewPlayerContext(this._config))
        {
            var account = await verifyContext.GetAccountByCharacterNameAsync("Hero").ConfigureAwait(false);
            Assert.That(account!.Characters.Single().Inventory!.Money, Is.EqualTo(750));
            Assert.That(account.Characters.Single().Inventory!.Items, Is.Empty);
            var vaultItem = account.Vault!.Items.Single();
            Assert.That(vaultItem.Level, Is.EqualTo(9));
            Assert.That(vaultItem.HasSkill, Is.True);
            Assert.That(vaultItem.SocketCount, Is.EqualTo(1));
            Assert.That(vaultItem.ItemOptions, Has.Count.EqualTo(3));
        }

        Mock.Get(this._host.App.Services.GetRequiredService<ILoginServer>())
            .Setup(l => l.TryReserveAccountAsync("tester", It.IsAny<int>()))
            .ReturnsAsync(false);
        using var conflict = await this._http.PatchAsJsonAsync("/api/characters/Hero", new { money = 100 }).ConfigureAwait(false);
        Assert.That(conflict.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    /// <summary>Operators cannot modify GameMaster characters, while administrators can.</summary>
    [Test]
    public async Task OperatorCannotEditPrivilegedCharacterWhileAdministratorCanAsync()
    {
        using (var context = this._persistence.CreateNewPlayerContext(this._config))
        {
            var account = await context.GetAccountByCharacterNameAsync("Hero").ConfigureAwait(false);
            account!.Characters.Single().CharacterStatus = CharacterStatus.GameMaster;
            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        var keys = this._host.App.Services.GetRequiredService<IApiKeyRepository>();
        await keys.AddAsync(new ApiKey
        {
            Id = Guid.NewGuid(),
            Name = "gm-operator",
            KeyHash = ApiKeyGenerator.Hash("omu_gm-operator-character-test"),
            Roles = AdminRoles.Operator,
        }).ConfigureAwait(false);

        this._http.DefaultRequestHeaders.Clear();
        this._http.DefaultRequestHeaders.Add("X-Api-Key", "omu_gm-operator-character-test");
        using (var forbiddenPatch = await this._http.PatchAsJsonAsync("/api/characters/Hero", new { money = 100 }).ConfigureAwait(false))
        {
            Assert.That(forbiddenPatch.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        using (var forbiddenItem = await this._http.PostAsJsonAsync("/api/characters/Hero/items", new { group = 0, number = 1 }).ConfigureAwait(false))
        {
            Assert.That(forbiddenItem.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        this._http.DefaultRequestHeaders.Clear();
        this._http.DefaultRequestHeaders.Add("X-Api-Key", "omu_mcp-admin-test");
        using var allowedPreview = await this._http.PatchAsJsonAsync("/api/characters/Hero", new { money = 100 }).ConfigureAwait(false);
        Assert.That(allowedPreview.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    /// <summary>Preview tokens are single-use, bound to the exact arguments and cannot bypass confirmation.</summary>
    [Test]
    public async Task PreviewTokensAreBoundToArgumentsAndSingleUseAsync()
    {
        string? firstToken;
        using (var preview = await this._http.PatchAsJsonAsync("/api/characters/Hero", new { money = 250 }).ConfigureAwait(false))
        {
            Assert.That(preview.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            firstToken = (await preview.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("confirmationToken").GetString();
        }

        using (var changedArguments = await this._http.PatchAsJsonAsync("/api/characters/Hero", new { money = 251, apply = true, confirmationToken = firstToken }).ConfigureAwait(false))
        {
            Assert.That(changedArguments.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        }

        using (var context = this._persistence.CreateNewPlayerContext(this._config))
        {
            var account = await context.GetAccountByCharacterNameAsync("Hero").ConfigureAwait(false);
            Assert.That(account!.Characters.Single().Inventory!.Money, Is.Zero);
        }

        string? secondToken;
        using (var preview = await this._http.PatchAsJsonAsync("/api/characters/Hero", new { money = 250 }).ConfigureAwait(false))
        {
            secondToken = (await preview.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("confirmationToken").GetString();
        }

        using (var missingToken = await this._http.PatchAsJsonAsync("/api/characters/Hero", new { money = 250, apply = true }).ConfigureAwait(false))
        {
            Assert.That(missingToken.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        }

        string? thirdToken;
        using (var preview = await this._http.PatchAsJsonAsync("/api/characters/Hero", new { money = 250 }).ConfigureAwait(false))
        {
            thirdToken = (await preview.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("confirmationToken").GetString();
        }

        using (var applied = await this._http.PatchAsJsonAsync("/api/characters/Hero", new { money = 250, apply = true, confirmationToken = thirdToken }).ConfigureAwait(false))
        {
            Assert.That(applied.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using (var replay = await this._http.PatchAsJsonAsync("/api/characters/Hero", new { money = 250, apply = true, confirmationToken = thirdToken }).ConfigureAwait(false))
        {
            Assert.That(replay.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        }
    }

    /// <summary>Offline item requests and patches reject unknown targets, definitions and out-of-range values.</summary>
    [Test]
    public async Task RejectsInvalidOfflineItemRequestsAndMissingTargetsAsync()
    {
        using (var missingCharacter = await this._http.PatchAsJsonAsync("/api/characters/Missing", new { money = 10 }).ConfigureAwait(false))
        {
            Assert.That(missingCharacter.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var unknownItem = await this._http.PostAsJsonAsync("/api/characters/Hero/items", new { group = 6, number = 99 }).ConfigureAwait(false))
        {
            Assert.That(unknownItem.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var levelTooHigh = await this._http.PostAsJsonAsync("/api/characters/Hero/items", new { group = 0, number = 1, level = 16 }).ConfigureAwait(false))
        {
            Assert.That(levelTooHigh.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var missingVault = await this._http.PostAsJsonAsync("/api/characters/Hero/items", new { group = 0, number = 1, vault = true }).ConfigureAwait(false))
        {
            Assert.That(missingVault.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        }

        foreach (var unsupportedOption in new object[]
        {
            new { group = 0, number = 1, skill = true },
            new { group = 0, number = 1, luck = true },
            new { group = 0, number = 1, optionLevel = 1 },
            new { group = 0, number = 1, excellentOptions = 1 },
            new { group = 0, number = 1, ancientSet = 1 },
        })
        {
            using var invalidOption = await this._http.PostAsJsonAsync("/api/characters/Hero/items", unsupportedOption).ConfigureAwait(false);
            Assert.That(invalidOption.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        foreach (var invalidPatch in new object[]
        {
            new { mapNumber = 999 },
            new { x = -1 },
            new { y = -1 },
            new { characterClassNumber = -1 },
            new { characterClassNumber = 300 },
            new { level = 0 },
            new { masterLevel = 201 },
        })
        {
            using var invalid = await this._http.PatchAsJsonAsync("/api/characters/Hero", invalidPatch).ConfigureAwait(false);
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }
    }

    /// <summary>Live mutations require an operator key and unavailable live sessions are reported as conflicts.</summary>
    [Test]
    public async Task LivePlayerRoutesRequireOperatorRoleAndLiveSessionAsync()
    {
        this._http.DefaultRequestHeaders.Clear();
        this._http.DefaultRequestHeaders.Add("X-Api-Key", "omu_viewer-key-for-mcp-integration-tests");
        using (var ban = await this._http.PostAsJsonAsync("/api/players/Hero/ban", new { reason = "Test ban" }).ConfigureAwait(false))
        {
            Assert.That(ban.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        using (var teleport = await this._http.PostAsJsonAsync("/api/players/Hero/teleport", new { mapNumber = 0, x = 120, y = 121 }).ConfigureAwait(false))
        {
            Assert.That(teleport.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        using (var level = await this._http.PostAsJsonAsync("/api/players/Hero/level", new { level = 100 }).ConfigureAwait(false))
        {
            Assert.That(level.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        using (var item = await this._http.PostAsJsonAsync("/api/players/Hero/items", new { group = 0, number = 1 }).ConfigureAwait(false))
        {
            Assert.That(item.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        this._http.DefaultRequestHeaders.Clear();
        this._http.DefaultRequestHeaders.Add("X-Api-Key", "omu_mcp-admin-test");
        Mock.Get(this._host.App.Services.GetRequiredService<ILoginServer>())
            .Setup(l => l.GetSnapshotAsync())
            .ReturnsAsync(new Dictionary<string, byte>());
        using var offline = await this._http.GetAsync("/api/players/Hero/live").ConfigureAwait(false);
        Assert.That(offline.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    /// <summary>Operators cannot operate privileged live characters, while administrators can preview the change.</summary>
    [Test]
    public async Task OperatorCannotOperatePrivilegedLiveCharacterAsync()
    {
        var server = new Mock<IGameServer>();
        server.SetupGet(s => s.Id).Returns(4);
        server.SetupGet(s => s.Type).Returns(ServerType.GameServer);
        server.SetupGet(s => s.ServerState).Returns(ServerState.Started);
        var live = server.As<IGameServerAdministration>();
        var player = new LivePlayerInfo(Guid.NewGuid(), "tester", "Hero", 0, 100, 100, 10, 2, 42, true);
        live.Setup(s => s.GetPlayerAsync("Hero", It.IsAny<CancellationToken>())).ReturnsAsync(player);
        live.Setup(s => s.TeleportAsync("Hero", player.CharacterId, 0, 120, 121, It.IsAny<CancellationToken>())).ReturnsAsync(GameServerAdminResult.Success);
        Mock.Get(this._host.App.Services.GetRequiredService<IServerProvider>()).SetupGet(s => s.Servers).Returns([server.Object]);

        var keys = this._host.App.Services.GetRequiredService<IApiKeyRepository>();
        await keys.AddAsync(new ApiKey
        {
            Id = Guid.NewGuid(),
            Name = "gm-operator-live",
            KeyHash = ApiKeyGenerator.Hash("omu_gm-operator-live-test"),
            Roles = AdminRoles.Operator,
        }).ConfigureAwait(false);

        this._http.DefaultRequestHeaders.Clear();
        this._http.DefaultRequestHeaders.Add("X-Api-Key", "omu_gm-operator-live-test");
        using (var forbidden = await this._http.PostAsJsonAsync("/api/players/Hero/teleport", new { mapNumber = 0, x = 120, y = 121 }).ConfigureAwait(false))
        {
            Assert.That(forbidden.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        live.Verify(s => s.TeleportAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<ushort>(), It.IsAny<byte>(), It.IsAny<byte>(), It.IsAny<CancellationToken>()), Times.Never);

        this._http.DefaultRequestHeaders.Clear();
        this._http.DefaultRequestHeaders.Add("X-Api-Key", "omu_mcp-admin-test");
        using var preview = await this._http.PostAsJsonAsync("/api/players/Hero/teleport", new { mapNumber = 0, x = 120, y = 121 }).ConfigureAwait(false);
        Assert.That(preview.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    /// <summary>Cookie-authenticated operators create ancient items with default sockets, hit bag-space conflicts, and record their GM identity in the audit log.</summary>
    [Test]
    public async Task CreatesOfflineAncientItemRejectsFullBagAndAuditsCookieOperatorAsync()
    {
        var item = this._config.Items.First();
        using (var configContext = this._persistence.CreateNewContext())
        {
            var bonusOption = configContext.CreateNew<IncreasableItemOption>();
            bonusOption.OptionType = ItemOptionTypes.AncientBonus;
            var setItem = configContext.CreateNew<ItemOfItemSet>();
            setItem.ItemDefinition = item;
            setItem.AncientSetDiscriminator = 1;
            setItem.BonusOption = bonusOption;
            var setGroup = configContext.CreateNew<ItemSetGroup>();
            setGroup.Items.Add(setItem);
            item.PossibleItemSetGroups.Add(setGroup);
        }

        const string gmPassword = "a-very-long-test-password";
        using (var createGm = await this._http.PostAsJsonAsync("/api/admin-users", new { loginName = "cookiegm", password = gmPassword, role = "Operator", allowCashShop = false }).ConfigureAwait(false))
        {
            Assert.That(createGm.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using var gmClient = new HttpClient(new HttpClientHandler { UseProxy = false, CookieContainer = new CookieContainer() })
        {
            BaseAddress = new Uri(this._host.App.Urls.Single()),
        };
        using (var login = await gmClient.PostAsJsonAsync("/api/auth/login", new { loginName = "cookiegm", password = gmPassword }).ConfigureAwait(false))
        {
            Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That((await login.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("status").GetString(), Is.EqualTo("Succeeded"));
        }

        string? token;
        using (var preview = await gmClient.PostAsJsonAsync("/api/characters/Hero/items", new { group = 0, number = 1, level = 5, ancientSet = 1, ancientBonusLevel = 2 }).ConfigureAwait(false))
        {
            Assert.That(preview.StatusCode, Is.EqualTo(HttpStatusCode.OK), await preview.Content.ReadAsStringAsync().ConfigureAwait(false));
            token = (await preview.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("confirmationToken").GetString();
        }

        using (var applied = await gmClient.PostAsJsonAsync("/api/characters/Hero/items", new { group = 0, number = 1, level = 5, ancientSet = 1, ancientBonusLevel = 2, apply = true, confirmationToken = token }).ConfigureAwait(false))
        {
            Assert.That(applied.StatusCode, Is.EqualTo(HttpStatusCode.OK), await applied.Content.ReadAsStringAsync().ConfigureAwait(false));
        }

        using (var verifyContext = this._persistence.CreateNewPlayerContext(this._config))
        {
            var account = await verifyContext.GetAccountByCharacterNameAsync("Hero").ConfigureAwait(false);
            var stored = account!.Characters.Single().Inventory!.Items.Single();
            Assert.That(stored.Level, Is.EqualTo(5));
            Assert.That(stored.SocketCount, Is.EqualTo(3));
            Assert.That(stored.ItemSetGroups, Has.Count.EqualTo(1));
            Assert.That(stored.ItemOptions.Single().Level, Is.EqualTo(2));
        }

        item.Width = 9;
        item.Height = 9;
        using (var noSpace = await gmClient.PostAsJsonAsync("/api/characters/Hero/items", new { group = 0, number = 1 }).ConfigureAwait(false))
        {
            Assert.That(noSpace.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        }

        using var auditResponse = await this._http.GetAsync("/api/audit?offset=0&limit=50").ConfigureAwait(false);
        Assert.That(auditResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var auditItems = (await auditResponse.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("items").EnumerateArray().ToArray();
        var itemAudit = auditItems.Single(entry => entry.GetProperty("operation").GetString() == "characters_add_spec_item");
        Assert.That(itemAudit.GetProperty("principalName").GetString(), Is.EqualTo("cookiegm"));
        Assert.That(itemAudit.GetProperty("outcome").GetString(), Is.EqualTo("Succeeded"));
    }

    /// <summary>Offline item creation applies fixed-option bitmasks, rejects unconfigured bits and sets stackable durability to one.</summary>
    [Test]
    public async Task OfflineItemSupportsFixedOptionBitmaskAndStackableDurabilityAsync()
    {
        var mount = this._config.Items.First();
        mount.Durability = 255;
        using (var configContext = this._persistence.CreateNewContext())
        {
            var weaponSlot = configContext.CreateNew<ItemSlotType>();
            weaponSlot.ItemSlots.Add(0);
            mount.ItemSlot = weaponSlot;
            var optionDefinition = configContext.CreateNew<ItemOptionDefinition>();
            var fixedOne = configContext.CreateNew<IncreasableItemOption>();
            fixedOne.OptionType = ItemOptionTypes.Option;
            fixedOne.Number = 1;
            optionDefinition.PossibleOptions.Add(fixedOne);

            var fixedFour = configContext.CreateNew<IncreasableItemOption>();
            fixedFour.OptionType = ItemOptionTypes.Option;
            fixedFour.Number = 4;
            optionDefinition.PossibleOptions.Add(fixedFour);
            mount.PossibleItemOptions.Add(optionDefinition);

            var potion = configContext.CreateNew<ItemDefinition>();
            potion.Name = "Apple";
            potion.Group = 14;
            potion.Number = 0;
            potion.Width = 1;
            potion.Height = 1;
            potion.Durability = 3;
            this._config.Items.Add(potion);
        }

        using (var unconfiguredBit = await this._http.PostAsJsonAsync("/api/characters/Hero/items", new { group = 0, number = 1, optionLevel = 2 }).ConfigureAwait(false))
        {
            Assert.That(unconfiguredBit.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        var fixedToken = await this.PreviewAsync("/api/characters/Hero/items", new { group = 0, number = 1, optionLevel = 5 }).ConfigureAwait(false);
        using (var fixedApplied = await this._http.PostAsJsonAsync("/api/characters/Hero/items", new { group = 0, number = 1, optionLevel = 5, apply = true, confirmationToken = fixedToken }).ConfigureAwait(false))
        {
            Assert.That(fixedApplied.StatusCode, Is.EqualTo(HttpStatusCode.OK), await fixedApplied.Content.ReadAsStringAsync().ConfigureAwait(false));
        }

        var stackableToken = await this.PreviewAsync("/api/characters/Hero/items", new { group = 14, number = 0 }).ConfigureAwait(false);
        using (var stackableApplied = await this._http.PostAsJsonAsync("/api/characters/Hero/items", new { group = 14, number = 0, apply = true, confirmationToken = stackableToken }).ConfigureAwait(false))
        {
            Assert.That(stackableApplied.StatusCode, Is.EqualTo(HttpStatusCode.OK), await stackableApplied.Content.ReadAsStringAsync().ConfigureAwait(false));
        }

        using var verifyContext = this._persistence.CreateNewPlayerContext(this._config);
        var account = await verifyContext.GetAccountByCharacterNameAsync("Hero").ConfigureAwait(false);
        var items = account!.Characters.Single().Inventory!.Items;
        var storedMount = items.Single(i => i.Definition!.Group == 0);
        Assert.That(storedMount.Durability, Is.EqualTo(255));
        Assert.That(storedMount.ItemOptions.Select(o => o.ItemOption!.Number), Is.EquivalentTo(new[] { 1, 4 }));

        var storedPotion = items.Single(i => i.Definition!.Group == 14);
        Assert.That(storedPotion.Durability, Is.EqualTo(1));
    }

    /// <summary>Live player REST endpoints return structured 4xx responses instead of 500 errors on invalid input or missing characters.</summary>
    [Test]
    public async Task LivePlayerRoutesReturnClientErrorsForInvalidInputsAsync()
    {
        var map = this._config.Maps.Single();
        var terrain = new byte[ushort.MaxValue + 3];
        terrain[3 + (10 * 256) + 10] = 0b0000_0100; // TerrainAttributeType.NoMove wall at (10, 10)
        map.TerrainData = terrain;

        var server = new Mock<IGameServer>();
        server.SetupGet(s => s.Id).Returns(4);
        server.SetupGet(s => s.Type).Returns(ServerType.GameServer);
        server.SetupGet(s => s.ServerState).Returns(ServerState.Started);
        var live = server.As<IGameServerAdministration>();
        var player = new LivePlayerInfo(Guid.NewGuid(), "tester", "Hero", 0, 100, 100, 10, 2, 42, false);
        live.Setup(s => s.GetPlayerAsync("Hero", It.IsAny<CancellationToken>())).ReturnsAsync(player);
        Mock.Get(this._host.App.Services.GetRequiredService<IServerProvider>()).SetupGet(s => s.Servers).Returns([server.Object]);

        using (var missingLive = await this._http.GetAsync("/api/players/Missing/live").ConfigureAwait(false))
        {
            Assert.That(missingLive.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest).Or.EqualTo(HttpStatusCode.NotFound));
        }

        using (var tooLongLive = await this._http.GetAsync("/api/players/CharacterNameTooLong/live").ConfigureAwait(false))
        {
            Assert.That(tooLongLive.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var missingBan = await this._http.PostAsJsonAsync("/api/players/Missing/ban", new { reason = "Rule violation" }).ConfigureAwait(false))
        {
            Assert.That(missingBan.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest).Or.EqualTo(HttpStatusCode.NotFound));
        }

        using (var unknownMap = await this._http.PostAsJsonAsync("/api/players/Hero/teleport", new { mapNumber = 999, x = 100, y = 100 }).ConfigureAwait(false))
        {
            Assert.That(unknownMap.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var blockedTile = await this._http.PostAsJsonAsync("/api/players/Hero/teleport", new { mapNumber = 0, x = 10, y = 10 }).ConfigureAwait(false))
        {
            Assert.That(blockedTile.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        foreach (var invalidLevel in new object[]
        {
            new { level = 0, master = false },
            new { level = 401, master = false },
            new { level = 201, master = true },
        })
        {
            using var levelResponse = await this._http.PostAsJsonAsync("/api/players/Hero/level", invalidLevel).ConfigureAwait(false);
            Assert.That(levelResponse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        foreach (var invalidItem in new object[]
        {
            new { group = 6, number = 99 },
            new { group = 0, number = 1, level = 16 },
            new { group = 0, number = 1, socketCount = 5 },
            new { group = 0, number = 1, luck = true },
        })
        {
            using var itemResponse = await this._http.PostAsJsonAsync("/api/players/Hero/items", invalidItem).ConfigureAwait(false);
            Assert.That(itemResponse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }
    }

    /// <summary>Offline character PATCH updates all editable stats, map and coordinates, and binds preview tokens to the issuing GM identity.</summary>
    [Test]
    public async Task PatchesAllOfflineCharacterStatsPositionAndRejectsCrossOperatorConfirmationTokenAsync()
    {
        using (var configContext = this._persistence.CreateNewContext())
        {
            var noria = configContext.CreateNew<GameMapDefinition>();
            noria.Number = 3;
            noria.Name = "Noria";
            this._config.Maps.Add(noria);
        }

        using (var setupContext = this._persistence.CreateNewPlayerContext(this._config))
        {
            var account = await setupContext.GetAccountByCharacterNameAsync("Hero").ConfigureAwait(false);
            var character = account!.Characters.Single();
            foreach (var definition in new[]
            {
                Stats.Level,
                Stats.MasterLevel,
                Stats.Resets,
                Stats.BaseStrength,
                Stats.BaseAgility,
                Stats.BaseVitality,
                Stats.BaseEnergy,
                Stats.BaseLeadership,
            })
            {
                var configured = setupContext.CreateNew<AttributeDefinition>(definition.Id, definition.Designation, string.Empty);
                configured.MaximumValue = 32767;
                character.Attributes.Add(setupContext.CreateNew<StatAttribute>(configured, definition == Stats.Level ? 1f : 0f));
            }

            await setupContext.SaveChangesAsync().ConfigureAwait(false);
        }

        const string gmPassword = "a-very-long-test-password";
        using (await this._http.PostAsJsonAsync("/api/admin-users", new { loginName = "gmalpha", password = gmPassword, role = "Operator", allowCashShop = false }).ConfigureAwait(false))
        {
        }

        using (await this._http.PostAsJsonAsync("/api/admin-users", new { loginName = "gmbeta", password = gmPassword, role = "Operator", allowCashShop = false }).ConfigureAwait(false))
        {
        }

        using var alphaClient = new HttpClient(new HttpClientHandler { UseProxy = false, CookieContainer = new CookieContainer() })
        {
            BaseAddress = new Uri(this._host.App.Urls.Single()),
        };
        using var betaClient = new HttpClient(new HttpClientHandler { UseProxy = false, CookieContainer = new CookieContainer() })
        {
            BaseAddress = new Uri(this._host.App.Urls.Single()),
        };
        using (await alphaClient.PostAsJsonAsync("/api/auth/login", new { loginName = "gmalpha", password = gmPassword }).ConfigureAwait(false))
        {
        }

        using (await betaClient.PostAsJsonAsync("/api/auth/login", new { loginName = "gmbeta", password = gmPassword }).ConfigureAwait(false))
        {
        }

        var patchPayload = new
        {
            level = 350,
            masterLevel = 80,
            resets = 5,
            strength = 1200,
            agility = 900,
            vitality = 700,
            energy = 500,
            leadership = 300,
            money = 5000,
            characterClassNumber = 16,
            mapNumber = 3,
            x = 175,
            y = 110,
        };

        string? alphaToken;
        using (var preview = await alphaClient.PatchAsJsonAsync("/api/characters/Hero", patchPayload).ConfigureAwait(false))
        {
            Assert.That(preview.StatusCode, Is.EqualTo(HttpStatusCode.OK), await preview.Content.ReadAsStringAsync().ConfigureAwait(false));
            alphaToken = (await preview.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("confirmationToken").GetString();
        }

        using (var wrongCaller = await betaClient.PatchAsJsonAsync(
            "/api/characters/Hero",
            new
            {
                level = 350,
                masterLevel = 80,
                resets = 5,
                strength = 1200,
                agility = 900,
                vitality = 700,
                energy = 500,
                leadership = 300,
                money = 5000,
                characterClassNumber = 16,
                mapNumber = 3,
                x = 175,
                y = 110,
                apply = true,
                confirmationToken = alphaToken,
            }).ConfigureAwait(false))
        {
            Assert.That(wrongCaller.StatusCode, Is.EqualTo(HttpStatusCode.Conflict).Or.EqualTo(HttpStatusCode.Forbidden));
        }

        string? freshToken;
        using (var preview = await alphaClient.PatchAsJsonAsync("/api/characters/Hero", patchPayload).ConfigureAwait(false))
        {
            freshToken = (await preview.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("confirmationToken").GetString();
        }

        using (var applied = await alphaClient.PatchAsJsonAsync(
            "/api/characters/Hero",
            new
            {
                level = 350,
                masterLevel = 80,
                resets = 5,
                strength = 1200,
                agility = 900,
                vitality = 700,
                energy = 500,
                leadership = 300,
                money = 5000,
                characterClassNumber = 16,
                mapNumber = 3,
                x = 175,
                y = 110,
                apply = true,
                confirmationToken = freshToken,
            }).ConfigureAwait(false))
        {
            Assert.That(applied.StatusCode, Is.EqualTo(HttpStatusCode.OK), await applied.Content.ReadAsStringAsync().ConfigureAwait(false));
        }

        using var verifyContext = this._persistence.CreateNewPlayerContext(this._config);
        var updatedAccount = await verifyContext.GetAccountByCharacterNameAsync("Hero").ConfigureAwait(false);
        var updated = updatedAccount!.Characters.Single();
        Assert.That(updated.Attributes.Single(a => a.Definition.Id == Stats.Level.Id).Value, Is.EqualTo(350));
        Assert.That(updated.Attributes.Single(a => a.Definition.Id == Stats.MasterLevel.Id).Value, Is.EqualTo(80));
        Assert.That(updated.Attributes.Single(a => a.Definition.Id == Stats.Resets.Id).Value, Is.EqualTo(5));
        Assert.That(updated.Attributes.Single(a => a.Definition.Id == Stats.BaseStrength.Id).Value, Is.EqualTo(1200));
        Assert.That(updated.Attributes.Single(a => a.Definition.Id == Stats.BaseAgility.Id).Value, Is.EqualTo(900));
        Assert.That(updated.Attributes.Single(a => a.Definition.Id == Stats.BaseVitality.Id).Value, Is.EqualTo(700));
        Assert.That(updated.Attributes.Single(a => a.Definition.Id == Stats.BaseEnergy.Id).Value, Is.EqualTo(500));
        Assert.That(updated.Attributes.Single(a => a.Definition.Id == Stats.BaseLeadership.Id).Value, Is.EqualTo(300));
        Assert.That(updated.Inventory!.Money, Is.EqualTo(5000));
        Assert.That(updated.CharacterClass!.Number, Is.EqualTo(16));
        Assert.That(updated.CurrentMap!.Number, Is.EqualTo(3));
        Assert.That(updated.PositionX, Is.EqualTo(175));
        Assert.That(updated.PositionY, Is.EqualTo(110));
    }

    /// <summary>Live master level changes route master=true to the owning server, and operators cannot live-ban GameMaster accounts.</summary>
    [Test]
    public async Task LiveMasterLevelAndPrivilegedLiveBanEnforceRoleBoundariesAsync()
    {
        var server = new Mock<IGameServer>();
        server.SetupGet(s => s.Id).Returns(4);
        server.SetupGet(s => s.Type).Returns(ServerType.GameServer);
        server.SetupGet(s => s.ServerState).Returns(ServerState.Started);
        server.Setup(s => s.BanPlayerAsync("Hero")).ReturnsAsync(true);
        var live = server.As<IGameServerAdministration>();
        var player = new LivePlayerInfo(Guid.NewGuid(), "tester", "Hero", 0, 100, 100, 400, 20, 42, false);
        live.Setup(s => s.GetPlayerAsync("Hero", It.IsAny<CancellationToken>())).ReturnsAsync(player);
        live.Setup(s => s.SetLevelAsync("Hero", player.CharacterId, 120, true, It.IsAny<CancellationToken>())).ReturnsAsync(GameServerAdminResult.Success);
        Mock.Get(this._host.App.Services.GetRequiredService<IServerProvider>()).SetupGet(s => s.Servers).Returns([server.Object]);

        var masterToken = await this.PreviewAsync("/api/players/Hero/level", new { level = 120, master = true }).ConfigureAwait(false);
        using (var appliedMaster = await this._http.PostAsJsonAsync("/api/players/Hero/level", new { level = 120, master = true, apply = true, confirmationToken = masterToken }).ConfigureAwait(false))
        {
            Assert.That(appliedMaster.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        live.Verify(s => s.SetLevelAsync("Hero", player.CharacterId, 120, true, It.IsAny<CancellationToken>()), Times.Once);

        using (var context = this._persistence.CreateNewPlayerContext(this._config))
        {
            var account = await context.GetAccountByCharacterNameAsync("Hero").ConfigureAwait(false);
            account!.State = AccountState.GameMaster;
            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        var keys = this._host.App.Services.GetRequiredService<IApiKeyRepository>();
        await keys.AddAsync(new ApiKey
        {
            Id = Guid.NewGuid(),
            Name = "gm-operator-ban",
            KeyHash = ApiKeyGenerator.Hash("omu_gm-operator-ban-test"),
            Roles = AdminRoles.Operator,
        }).ConfigureAwait(false);

        this._http.DefaultRequestHeaders.Clear();
        this._http.DefaultRequestHeaders.Add("X-Api-Key", "omu_gm-operator-ban-test");
        using (var forbiddenBan = await this._http.PostAsJsonAsync("/api/players/Hero/ban", new { reason = "Attempt privileged ban" }).ConfigureAwait(false))
        {
            Assert.That(forbiddenBan.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        server.Verify(s => s.BanPlayerAsync("Hero"), Times.Never);

        this._http.DefaultRequestHeaders.Clear();
        this._http.DefaultRequestHeaders.Add("X-Api-Key", "omu_mcp-admin-test");
        using var adminBan = await this._http.PostAsJsonAsync("/api/players/Hero/ban", new { reason = "Admin privileged ban" }).ConfigureAwait(false);
        Assert.That(adminBan.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        server.Verify(s => s.BanPlayerAsync("Hero"), Times.Once);
    }

    private async ValueTask<string?> PreviewAsync(string path, object body)
    {
        using var response = await this._http.PostAsJsonAsync(path, body).ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return (await response.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("confirmationToken").GetString();
    }
}
