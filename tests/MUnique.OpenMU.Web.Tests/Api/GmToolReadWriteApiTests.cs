// <copyright file="GmToolReadWriteApiTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Api;

using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Web.AdminPanel.Auth;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>Exercises the GM tool read and server control REST routes.</summary>
[TestFixture]
public sealed class GmToolReadWriteApiTests
{
    private McpIntegrationTests _host = null!;
    private HttpClient _http = null!;

    /// <summary>Starts an isolated HTTP host.</summary>
    [SetUp]
    public async Task SetUpAsync()
    {
        this._host = new McpIntegrationTests();
        await this._host.SetUpAsync().ConfigureAwait(false);
        this._http = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new Uri(this._host.App.Urls.Single()) };
        this._http.DefaultRequestHeaders.Add("X-Api-Key", "omu_viewer-key-for-mcp-integration-tests");
    }

    /// <summary>Stops the isolated host.</summary>
    [TearDown]
    public async Task TearDownAsync()
    {
        this._http?.Dispose();
        await this._host.TearDownAsync().ConfigureAwait(false);
    }

    /// <summary>Account search and online player listing return bounded pages.</summary>
    [Test]
    public async Task SearchesAccountsAndListsOnlinePlayersAsync()
    {
        using var accounts = await this._http.GetAsync("/api/accounts?text=tester&offset=0&limit=25").ConfigureAwait(false);
        Assert.That(accounts.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var accountsBody = await accounts.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        Assert.That(accountsBody.GetProperty("total").GetInt32(), Is.EqualTo(1));
        Assert.That(accountsBody.GetProperty("items")[0].GetProperty("loginName").GetString(), Is.EqualTo("tester"));

        using var players = await this._http.GetAsync("/api/players/online?offset=0&limit=50").ConfigureAwait(false);
        Assert.That(players.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var playersBody = await players.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        Assert.That(playersBody.GetProperty("total").GetInt32(), Is.EqualTo(1));
        Assert.That(playersBody.GetProperty("items")[0].GetProperty("account").GetString(), Is.EqualTo("tester"));
    }

    /// <summary>Catalogs, overview, guilds and audit are readable with the expected roles.</summary>
    [Test]
    public async Task ReadsCatalogsOverviewGuildsAndAuditAsync()
    {
        using var maps = await this._http.GetAsync("/api/catalog/maps").ConfigureAwait(false);
        Assert.That(maps.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await maps.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("items")[0].GetProperty("number").GetInt32(), Is.Zero);
        using var classes = await this._http.GetAsync("/api/catalog/classes").ConfigureAwait(false);
        Assert.That(classes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var items = await this._http.GetAsync("/api/catalog/items").ConfigureAwait(false);
        Assert.That(items.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var itemsBody = await items.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        Assert.That(itemsBody.GetProperty("items")[0].GetProperty("name").GetString(), Is.EqualTo("Test Sword"));

        using var overview = await this._http.GetAsync("/api/servers/overview").ConfigureAwait(false);
        Assert.That(overview.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var guilds = await this._http.GetAsync("/api/guilds?text=Knight").ConfigureAwait(false);
        Assert.That(guilds.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var guild = await this._http.GetAsync("/api/guilds/Knights").ConfigureAwait(false);
        Assert.That(guild.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var missingGuild = await this._http.GetAsync("/api/guilds/Missing").ConfigureAwait(false);
        Assert.That(missingGuild.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        using var auditForbidden = await this._http.GetAsync("/api/audit").ConfigureAwait(false);
        Assert.That(auditForbidden.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        var keys = this._host.App.Services.GetRequiredService<IApiKeyRepository>();
        await keys.AddAsync(new ApiKey { Id = Guid.NewGuid(), Name = "gm-key", KeyHash = ApiKeyGenerator.Hash("omu_gm-operator-key-for-tests"), Roles = AdminRoles.Operator }).ConfigureAwait(false);
        this._http.DefaultRequestHeaders.Clear();
        this._http.DefaultRequestHeaders.Add("X-Api-Key", "omu_gm-operator-key-for-tests");
        using var operatorAudit = await this._http.GetAsync("/api/audit").ConfigureAwait(false);
        Assert.That(operatorAudit.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var operatorCatalog = await this._http.GetAsync("/api/catalog/items").ConfigureAwait(false);
        Assert.That(operatorCatalog.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        this._http.DefaultRequestHeaders.Clear();
        this._http.DefaultRequestHeaders.Add("X-Api-Key", "omu_mcp-admin-test");
        using var adminAudit = await this._http.GetAsync("/api/audit?offset=0&limit=50").ConfigureAwait(false);
        Assert.That(adminAudit.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    /// <summary>Operators send global messages and start or stop servers; viewers are refused.</summary>
    [Test]
    public async Task OperatorControlsServersAsync()
    {
        var keys = this._host.App.Services.GetRequiredService<IApiKeyRepository>();
        await keys.AddAsync(new ApiKey { Id = Guid.NewGuid(), Name = "gm-key", KeyHash = ApiKeyGenerator.Hash("omu_gm-operator-key-for-tests"), Roles = AdminRoles.Operator }).ConfigureAwait(false);
        var server = new Mock<IGameServer>();
        server.SetupGet(s => s.Id).Returns(4);
        server.SetupGet(s => s.Type).Returns(ServerType.GameServer);
        server.SetupGet(s => s.ServerState).Returns(ServerState.Started);
        Mock.Get(this._host.App.Services.GetRequiredService<IServerProvider>()).SetupGet(s => s.Servers).Returns(new List<IManageableServer> { server.Object });

        using (var refused = await this._http.PostAsJsonAsync("/api/servers/message", new { serverId = 4, message = "Hello", messageType = "GoldenCenter" }).ConfigureAwait(false))
        {
            Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        this._http.DefaultRequestHeaders.Clear();
        this._http.DefaultRequestHeaders.Add("X-Api-Key", "omu_gm-operator-key-for-tests");
        using (var sent = await this._http.PostAsJsonAsync("/api/servers/message", new { serverId = 4, message = "Hello", messageType = "GoldenCenter" }).ConfigureAwait(false))
        {
            Assert.That(sent.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            server.Verify(s => s.SendGlobalMessageAsync("Hello", MessageType.GoldenCenter), Times.Once);
        }

        using (var started = await this._http.PostAsync("/api/servers/GameServer/4/start", null).ConfigureAwait(false))
        {
            Assert.That(started.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        server.SetupGet(s => s.ServerState).Returns(ServerState.Stopped);
        using (var stopped = await this._http.PostAsync("/api/servers/GameServer/4/stop", null).ConfigureAwait(false))
        {
            Assert.That(stopped.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using (var invalidType = await this._http.PostAsync("/api/servers/NotAType/4/start", null).ConfigureAwait(false))
        {
            Assert.That(invalidType.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }
    }

    /// <summary>Catalog items project option limits, skill flags and ancient discriminators, and server statistics are readable.</summary>
    [Test]
    public async Task ProjectsCatalogOptionsAncientSetsAndStatisticsAsync()
    {
        var config = await this._host.App.Services.GetRequiredService<IDataSource<GameConfiguration>>().GetOwnerAsync().ConfigureAwait(false);
        var persistence = this._host.App.Services.GetRequiredService<IPersistenceContextProvider>();
        var sword = config.Items.First();
        sword.Group = 0;
        sword.Number = 2;
        sword.MaximumItemLevel = 15;
        sword.MaximumSockets = 4;
        using (var context = persistence.CreateNewContext())
        {
            var skill = context.CreateNew<Skill>();
            skill.Name = "Cyclone";
            sword.Skill = skill;

            var optionDefinition = context.CreateNew<ItemOptionDefinition>();
            var normalOption = context.CreateNew<IncreasableItemOption>();
            normalOption.OptionType = ItemOptionTypes.Option;
            var levelFour = context.CreateNew<ItemOptionOfLevel>();
            levelFour.Level = 4;
            normalOption.LevelDependentOptions.Add(levelFour);
            optionDefinition.PossibleOptions.Add(normalOption);

            var excellentOption = context.CreateNew<IncreasableItemOption>();
            excellentOption.OptionType = ItemOptionTypes.Excellent;
            excellentOption.Number = 2;
            optionDefinition.PossibleOptions.Add(excellentOption);
            sword.PossibleItemOptions.Add(optionDefinition);

            var setGroup = context.CreateNew<ItemSetGroup>();
            var setItem = context.CreateNew<ItemOfItemSet>();
            setItem.ItemDefinition = sword;
            setItem.AncientSetDiscriminator = 1;
            setGroup.Items.Add(setItem);
            sword.PossibleItemSetGroups.Add(setGroup);
        }

        using var catalogResponse = await this._http.GetAsync("/api/catalog/items").ConfigureAwait(false);
        Assert.That(catalogResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var itemJson = (await catalogResponse.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("items")[0];
        Assert.That(itemJson.GetProperty("maximumItemLevel").GetInt32(), Is.EqualTo(15));
        Assert.That(itemJson.GetProperty("maximumSockets").GetInt32(), Is.EqualTo(4));
        Assert.That(itemJson.GetProperty("hasSkill").GetBoolean(), Is.True);
        Assert.That(itemJson.GetProperty("ancientSets").EnumerateArray().Select(e => e.GetInt32()), Is.EqualTo(new[] { 1 }));

        var options = itemJson.GetProperty("possibleOptions").EnumerateArray().ToArray();
        Assert.That(options, Has.Length.EqualTo(2));
        Assert.That(options.Single(o => o.GetProperty("optionType").GetString() == "Option").GetProperty("maxLevel").GetInt32(), Is.EqualTo(4));
        Assert.That(options.Single(o => o.GetProperty("optionType").GetString() == "Excellent Option").GetProperty("number").GetInt32(), Is.EqualTo(2));

        using var statsResponse = await this._http.GetAsync("/api/servers/statistics?newAccountDays=7").ConfigureAwait(false);
        Assert.That(statsResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var statsJson = await statsResponse.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        Assert.That(statsJson.GetProperty("newAccountDays").GetInt32(), Is.EqualTo(7));
        Assert.That(statsJson.GetProperty("accounts").GetProperty("accountCount").GetInt32(), Is.GreaterThanOrEqualTo(1));
        Assert.That(statsJson.GetProperty("guilds").GetProperty("guildCount").GetInt32(), Is.GreaterThanOrEqualTo(1));
    }

    /// <summary>Catalog classes project progression and fixed options report their non-levelled maximum.</summary>
    [Test]
    public async Task ProjectsCatalogClassesAndFixedOptionsAsync()
    {
        var config = await this._host.App.Services.GetRequiredService<IDataSource<GameConfiguration>>().GetOwnerAsync().ConfigureAwait(false);
        var persistence = this._host.App.Services.GetRequiredService<IPersistenceContextProvider>();
        var sword = config.Items.First();
        sword.Group = 0;
        sword.Number = 3;
        using (var context = persistence.CreateNewContext())
        {
            var fixedOptionDefinition = context.CreateNew<ItemOptionDefinition>();
            var fixedOption = context.CreateNew<IncreasableItemOption>();
            fixedOption.OptionType = ItemOptionTypes.Option;
            fixedOption.Number = 2;
            fixedOptionDefinition.PossibleOptions.Add(fixedOption);
            sword.PossibleItemOptions.Add(fixedOptionDefinition);

            var darkKnight = context.CreateNew<CharacterClass>();
            darkKnight.Number = 16;
            darkKnight.Name = "Dark Knight";
            darkKnight.IsActive = true;
            darkKnight.CanGetCreated = true;
            var bladeKnight = context.CreateNew<CharacterClass>();
            bladeKnight.Number = 17;
            bladeKnight.Name = "Blade Knight";
            bladeKnight.IsMasterClass = true;
            darkKnight.NextGenerationClass = bladeKnight;
            config.CharacterClasses.Add(darkKnight);
            config.CharacterClasses.Add(bladeKnight);
        }

        using var classesResponse = await this._http.GetAsync("/api/catalog/classes").ConfigureAwait(false);
        Assert.That(classesResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var classes = (await classesResponse.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("items").EnumerateArray().ToArray();
        Assert.That(classes, Has.Length.EqualTo(2));
        Assert.That(classes[0].GetProperty("number").GetInt32(), Is.EqualTo(16));
        Assert.That(classes[0].GetProperty("name").GetString(), Is.EqualTo("Dark Knight"));
        Assert.That(classes[0].GetProperty("isActive").GetBoolean(), Is.True);
        Assert.That(classes[0].GetProperty("canGetCreated").GetBoolean(), Is.True);
        Assert.That(classes[0].GetProperty("isMasterClass").GetBoolean(), Is.False);
        Assert.That(classes[0].GetProperty("nextGenerationClassNumber").GetInt32(), Is.EqualTo(17));
        Assert.That(classes[1].GetProperty("number").GetInt32(), Is.EqualTo(17));
        Assert.That(classes[1].GetProperty("isMasterClass").GetBoolean(), Is.True);

        using var itemsResponse = await this._http.GetAsync("/api/catalog/items").ConfigureAwait(false);
        Assert.That(itemsResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var item = (await itemsResponse.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("items").EnumerateArray().Single(i => i.GetProperty("number").GetInt32() == 3);
        var option = item.GetProperty("possibleOptions").EnumerateArray().Single();
        Assert.That(option.GetProperty("isFixedOption").GetBoolean(), Is.True);
        Assert.That(option.GetProperty("maxLevel").GetInt32(), Is.Zero);
    }

    /// <summary>Server message validation, broadcast targeting and idempotent start and stop commands behave consistently.</summary>
    [Test]
    public async Task ValidatesServerMessagesAndSkipsRedundantStateChangesAsync()
    {
        var keys = this._host.App.Services.GetRequiredService<IApiKeyRepository>();
        await keys.AddAsync(new ApiKey { Id = Guid.NewGuid(), Name = "gm-operator-server", KeyHash = ApiKeyGenerator.Hash("omu_gm-operator-server-test"), Roles = AdminRoles.Operator }).ConfigureAwait(false);
        var server = new Mock<IGameServer>();
        server.SetupGet(s => s.Id).Returns(4);
        server.SetupGet(s => s.Type).Returns(ServerType.GameServer);
        server.SetupGet(s => s.ServerState).Returns(ServerState.Started);
        Mock.Get(this._host.App.Services.GetRequiredService<IServerProvider>()).SetupGet(s => s.Servers).Returns(new List<IManageableServer> { server.Object });

        this._http.DefaultRequestHeaders.Clear();
        this._http.DefaultRequestHeaders.Add("X-Api-Key", "omu_gm-operator-server-test");
        using (var blankMessage = await this._http.PostAsJsonAsync("/api/servers/message", new { serverId = 4, message = "   ", messageType = "GoldenCenter" }).ConfigureAwait(false))
        {
            Assert.That(blankMessage.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var tooLongMessage = await this._http.PostAsJsonAsync("/api/servers/message", new { serverId = 4, message = new string('x', 513), messageType = "GoldenCenter" }).ConfigureAwait(false))
        {
            Assert.That(tooLongMessage.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var unknownServer = await this._http.PostAsJsonAsync("/api/servers/message", new { serverId = 99, message = "Hello", messageType = "GoldenCenter" }).ConfigureAwait(false))
        {
            Assert.That(unknownServer.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var broadcast = await this._http.PostAsJsonAsync("/api/servers/message", new { message = "Hello all", messageType = "BlueNormal" }).ConfigureAwait(false))
        {
            Assert.That(broadcast.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That((await broadcast.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("sentToServers").EnumerateArray().Select(e => e.GetInt32()), Is.EqualTo(new[] { 4 }));
            server.Verify(s => s.SendGlobalMessageAsync("Hello all", MessageType.BlueNormal), Times.Once);
        }

        using (var start = await this._http.PostAsync("/api/servers/GameServer/4/start", null).ConfigureAwait(false))
        {
            Assert.That(start.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        server.Verify(s => s.StartAsync(), Times.Never);
        server.SetupGet(s => s.ServerState).Returns(ServerState.Stopped);
        using (var stop = await this._http.PostAsync("/api/servers/GameServer/4/stop", null).ConfigureAwait(false))
        {
            Assert.That(stop.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        server.Verify(s => s.ShutdownAsync(), Times.Never);
        using (var missingServer = await this._http.PostAsync("/api/servers/GameServer/99/start", null).ConfigureAwait(false))
        {
            Assert.That(missingServer.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }
    }

    /// <summary>Account search applies the state filter and empty searches, while statistics default to a seven day window.</summary>
    [Test]
    public async Task FiltersAccountsByStateAndUsesDefaultStatisticsWindowAsync()
    {
        using (var normal = await this._http.GetAsync("/api/accounts?state=Normal").ConfigureAwait(false))
        {
            Assert.That(normal.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That((await normal.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("total").GetInt32(), Is.EqualTo(1));
        }

        using (var banned = await this._http.GetAsync("/api/accounts?state=Banned").ConfigureAwait(false))
        {
            Assert.That(banned.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That((await banned.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("total").GetInt32(), Is.Zero);
        }

        using (var noMatch = await this._http.GetAsync("/api/accounts?text=does-not-exist").ConfigureAwait(false))
        {
            Assert.That(noMatch.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That((await noMatch.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("total").GetInt32(), Is.Zero);
        }

        using var defaultStats = await this._http.GetAsync("/api/servers/statistics").ConfigureAwait(false);
        Assert.That(defaultStats.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await defaultStats.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("newAccountDays").GetInt32(), Is.EqualTo(7));

        using var maps = await this._http.GetAsync("/api/catalog/maps").ConfigureAwait(false);
        Assert.That(maps.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var map = (await maps.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("items")[0];
        Assert.That(map.GetProperty("number").GetInt32(), Is.Zero);
        Assert.That(map.GetProperty("name").ValueKind, Is.EqualTo(JsonValueKind.String));
        Assert.That(map.GetProperty("isActive").ValueKind, Is.EqualTo(JsonValueKind.True).Or.EqualTo(JsonValueKind.False));
        Assert.That(map.GetProperty("expMultiplier").GetDouble(), Is.GreaterThanOrEqualTo(0));
    }

    /// <summary>Invalid pagination, statistics windows and unavailable live filters return 400 Bad Request instead of 500 errors.</summary>
    [Test]
    public async Task RejectsInvalidPagingStatisticsWindowAndUnavailableLiveFiltersWithBadRequestAsync()
    {
        this._http.DefaultRequestHeaders.Clear();
        this._http.DefaultRequestHeaders.Add("X-Api-Key", "omu_mcp-admin-test");

        foreach (var invalidUrl in new[]
        {
            "/api/accounts?offset=-1&limit=25",
            "/api/accounts?offset=0&limit=0",
            "/api/accounts?offset=0&limit=101",
            "/api/players/online?offset=-1&limit=50",
            "/api/players/online?offset=0&limit=101",
            "/api/players/online?mapNumber=0",
            "/api/players/online?guildName=Knights",
            "/api/guilds?offset=-1&limit=25",
            "/api/guilds?offset=0&limit=0",
            "/api/audit?offset=-1&limit=50",
            "/api/audit?offset=0&limit=101",
            "/api/servers/statistics?newAccountDays=0",
            "/api/servers/statistics?newAccountDays=366",
        })
        {
            using var response = await this._http.GetAsync(invalidUrl).ConfigureAwait(false);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), invalidUrl);
        }
    }

    /// <summary>Online player listing filters accurately by server identifier, map number and resolved live guild identifier.</summary>
    [Test]
    public async Task FiltersOnlinePlayersByServerMapAndLiveGuildAsync()
    {
        Mock.Get(this._host.App.Services.GetRequiredService<ILoginServer>())
            .Setup(l => l.GetSnapshotAsync())
            .ReturnsAsync(new Dictionary<string, byte> { ["tester"] = 4, ["ally"] = 4 });

        var server = new Mock<IGameServer>();
        server.SetupGet(s => s.Id).Returns(4);
        server.SetupGet(s => s.Type).Returns(ServerType.GameServer);
        server.SetupGet(s => s.ServerState).Returns(ServerState.Started);
        var live = server.As<IGameServerAdministration>();
        var hero = new LivePlayerInfo(Guid.NewGuid(), "tester", "Hero", 0, 120, 125, 400, 50, 77, false);
        var ally = new LivePlayerInfo(Guid.NewGuid(), "ally", "AllyMage", 2, 200, 210, 250, 0, null, false);
        live.Setup(s => s.GetPlayerSnapshotAsync(It.IsAny<System.Threading.CancellationToken>())).ReturnsAsync([hero, ally]);
        Mock.Get(this._host.App.Services.GetRequiredService<IServerProvider>()).SetupGet(s => s.Servers).Returns([server.Object]);

        using (var guildContext = this._host.App.Services.GetRequiredService<IPersistenceContextProvider>().CreateNewGuildContext())
        {
            var knightsId = await guildContext.GetPersistentGuildIdByNameAsync("Knights").ConfigureAwait(false);
            Assert.That(knightsId, Is.Not.Null);
            Mock.Get(this._host.App.Services.GetRequiredService<IGuildServer>())
                .Setup(g => g.GetGuildIdAsync(knightsId!.Value))
                .ReturnsAsync(77u);
        }

        using (var byGuild = await this._http.GetAsync("/api/players/online?guildName=Knights").ConfigureAwait(false))
        {
            Assert.That(byGuild.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var body = await byGuild.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
            Assert.That(body.GetProperty("total").GetInt32(), Is.EqualTo(1));
            Assert.That(body.GetProperty("items")[0].GetProperty("character").GetString(), Is.EqualTo("Hero"));
            Assert.That(body.GetProperty("items")[0].GetProperty("guildId").GetUInt32(), Is.EqualTo(77u));
        }

        using (var byMap = await this._http.GetAsync("/api/players/online?serverId=4&mapNumber=2").ConfigureAwait(false))
        {
            Assert.That(byMap.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var body = await byMap.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
            Assert.That(body.GetProperty("total").GetInt32(), Is.EqualTo(1));
            Assert.That(body.GetProperty("items")[0].GetProperty("character").GetString(), Is.EqualTo("AllyMage"));
        }

        using (var unknownGuild = await this._http.GetAsync("/api/players/online?guildName=NoSuchGuild").ConfigureAwait(false))
        {
            Assert.That(unknownGuild.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That((await unknownGuild.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("total").GetInt32(), Is.Zero);
        }

        using var otherServer = await this._http.GetAsync("/api/players/online?serverId=99").ConfigureAwait(false);
        Assert.That(otherServer.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await otherServer.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("total").GetInt32(), Is.Zero);
    }
}
