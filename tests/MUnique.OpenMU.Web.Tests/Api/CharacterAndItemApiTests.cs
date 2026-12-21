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
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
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

    private async ValueTask<string?> PreviewAsync(string path, object body)
    {
        using var response = await this._http.PostAsJsonAsync(path, body).ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return (await response.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("confirmationToken").GetString();
    }
}
