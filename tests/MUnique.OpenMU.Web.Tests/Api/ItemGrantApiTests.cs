// <copyright file="ItemGrantApiTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Api;

using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Web.AdminPanel.Auth;
using MUnique.OpenMU.Web.Tests.AdminAuth;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>Exercises <c>GET /api/players</c> and <c>POST /api/players/{name}/items</c> with real authentication.</summary>
[TestFixture]
public sealed class ItemGrantApiTests : System.IDisposable
{
    private const string OperatorKey = "omu_grant-operator";
    private McpIntegrationTests _host = null!;
    private HttpClient _http = null!;
    private Mock<IGameServerAdministration> _live = null!;
    private InMemoryAdminAuditRepository _audit = null!;
    private LivePlayerInfo _player = null!;

    /// <summary>Starts an isolated HTTP host with one online character on a fake game server.</summary>
    [SetUp]
    public async Task SetUpAsync()
    {
        this._host = new McpIntegrationTests();
        await this._host.SetUpAsync().ConfigureAwait(false);
        this._http = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new Uri(this._host.App.Urls.Single()) };
        this._audit = (InMemoryAdminAuditRepository)this._host.App.Services.GetRequiredService<IAdminAuditRepository>();
        await this._host.App.Services.GetRequiredService<IApiKeyRepository>().AddAsync(new ApiKey { Id = Guid.NewGuid(), Name = "grant-operator", KeyHash = ApiKeyGenerator.Hash(OperatorKey), Roles = AdminRoles.Operator }).ConfigureAwait(false);
        var server = new Mock<IGameServer>();
        server.SetupGet(s => s.Id).Returns(4);
        server.SetupGet(s => s.Type).Returns(ServerType.GameServer);
        server.SetupGet(s => s.ServerState).Returns(ServerState.Started);
        this._live = server.As<IGameServerAdministration>();
        this._player = new(Guid.NewGuid(), "tester", "Hero", 0, 100, 100, 10, 2, 42, false);
        this._live.Setup(s => s.GetPlayerAsync("Hero", It.IsAny<CancellationToken>())).ReturnsAsync(() => this._player);
        this._live.Setup(s => s.GetPlayerSnapshotAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => new[] { this._player });
        this._live.Setup(s => s.GiveItemAsync("Hero", It.IsAny<Guid>(), It.IsAny<ItemSpecification>(), It.IsAny<CancellationToken>())).ReturnsAsync(GameServerAdminResult.Success);
        Mock.Get(this._host.App.Services.GetRequiredService<IServerProvider>()).SetupGet(s => s.Servers).Returns([server.Object]);
        var configuration = await this._host.App.Services.GetRequiredService<IDataSource<GameConfiguration>>().GetOwnerAsync().ConfigureAwait(false);
        using var context = this._host.App.Services.GetRequiredService<IPersistenceContextProvider>().CreateNewContext();
        var definition = context.CreateNew<ItemDefinition>();
        definition.Group = 0;
        definition.Number = 1;
        definition.MaximumItemLevel = 15;
        configuration.Items.Add(definition);
        this.UseKey(OperatorKey);
    }

    /// <summary>Stops the isolated host.</summary>
    [TearDown]
    public async Task TearDownAsync()
    {
        this.Dispose();
        await this._host.TearDownAsync().ConfigureAwait(false);
    }

    /// <summary>Disposes the HTTP client owned by this fixture.</summary>
    public void Dispose()
    {
        this._http?.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>A preview changes nothing; the confirmed apply gives the item once, and the token is single use.</summary>
    [Test]
    public async Task PreviewThenApplyGivesItemOnceAsync()
    {
        var item = new ItemSpecification(0, 1, 7);
        using var preview = await this.PostAsync("Hero", new { item }).ConfigureAwait(false);
        Assert.That(preview.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var previewBody = JsonDocument.Parse(await preview.Content.ReadAsStringAsync().ConfigureAwait(false)).RootElement;
        var token = previewBody.GetProperty("confirmationToken").GetString();
        Assert.That(token, Is.Not.Empty);
        Assert.That(previewBody.TryGetProperty("expiresAt", out _), Is.True);
        this.VerifyGiven(Times.Never());

        using var applied = await this.PostAsync("Hero", new { item, apply = true, confirmationToken = token }).ConfigureAwait(false);
        Assert.That(applied.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var appliedBody = JsonDocument.Parse(await applied.Content.ReadAsStringAsync().ConfigureAwait(false)).RootElement;
        Assert.That(appliedBody.GetProperty("status").GetString(), Is.EqualTo("applied"));
        this._live.Verify(s => s.GiveItemAsync("Hero", this._player.CharacterId, item, It.IsAny<CancellationToken>()), Times.Once);

        using var replay = await this.PostAsync("Hero", new { item, apply = true, confirmationToken = token }).ConfigureAwait(false);
        Assert.That(replay.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        this.VerifyGiven(Times.Once());
    }

    /// <summary>A token of one item cannot give another item.</summary>
    [Test]
    public async Task ChangedItemInvalidatesTokenAsync()
    {
        using var preview = await this.PostAsync("Hero", new { item = new ItemSpecification(0, 1, 7) }).ConfigureAwait(false);
        var token = JsonDocument.Parse(await preview.Content.ReadAsStringAsync().ConfigureAwait(false)).RootElement.GetProperty("confirmationToken").GetString();
        using var applied = await this.PostAsync("Hero", new { item = new ItemSpecification(0, 1, 8), apply = true, confirmationToken = token }).ConfigureAwait(false);
        Assert.That(applied.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        this.VerifyGiven(Times.Never());
    }

    /// <summary>The history has one successful entry, whose actor is the name of the API key.</summary>
    [Test]
    public async Task ApplyIsAuditedWithKeyNameAsync()
    {
        var item = new ItemSpecification(0, 1, 7);
        using var preview = await this.PostAsync("Hero", new { item }).ConfigureAwait(false);
        var token = JsonDocument.Parse(await preview.Content.ReadAsStringAsync().ConfigureAwait(false)).RootElement.GetProperty("confirmationToken").GetString();
        using var applied = await this.PostAsync("Hero", new { item, apply = true, confirmationToken = token }).ConfigureAwait(false);
        Assert.That(applied.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var entry = (await this._audit.ReadAsync(0, 100).ConfigureAwait(false)).Items.Single();
        Assert.That(entry.Outcome, Is.EqualTo("Succeeded"));
        Assert.That(entry.PrincipalName, Is.EqualTo("grant-operator"));
    }

    /// <summary>A viewer key is forbidden, and no key or only an operator cookie is unauthorized.</summary>
    [Test]
    public async Task OnlyOperatorKeysCanGiveItemsAsync()
    {
        var body = new { item = new ItemSpecification(0, 1, 7) };
        this.UseKey("omu_viewer-key-for-mcp-integration-tests");
        using var viewer = await this.PostAsync("Hero", body).ConfigureAwait(false);
        Assert.That(viewer.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        this._http.DefaultRequestHeaders.Clear();
        using var anonymous = await this.PostAsync("Hero", body).ConfigureAwait(false);
        Assert.That(anonymous.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var options = this._host.App.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(CookieAuthenticationDefaults.AuthenticationScheme);
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "test-operator"), new Claim(ClaimTypes.Name, "admin"), new Claim(ClaimTypes.Role, AdminRoles.Viewer), new Claim(ClaimTypes.Role, AdminRoles.Operator)], CookieAuthenticationDefaults.AuthenticationScheme);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), CookieAuthenticationDefaults.AuthenticationScheme);
        this._http.DefaultRequestHeaders.Add("Cookie", $"{options.Cookie.Name}={options.TicketDataFormat.Protect(ticket)}");
        using var cookie = await this.PostAsync("Hero", body).ConfigureAwait(false);
        Assert.That(cookie.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        this.VerifyGiven(Times.Never());
    }

    /// <summary>An operator may not touch a game master, and is told why.</summary>
    [Test]
    public async Task OperatorCannotGiveToGameMasterAsync()
    {
        this._player = this._player with { Privileged = true };
        using var response = await this.PostAsync("Hero", new { item = new ItemSpecification(0, 1, 7) }).ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await ReadErrorAsync(response).ConfigureAwait(false), Is.Not.Empty);
    }

    /// <summary>Bad input gets a readable message, without the name of the C# parameter.</summary>
    /// <param name="name">The character name.</param>
    /// <param name="body">The JSON body.</param>
    [TestCase("Hero", """{"item":{"group":9,"number":99}}""")]
    [TestCase("Hero", """{"item":{"group":0,"number":1,"level":99}}""")]
    [TestCase("Hero", """{"item":{"group":0,"number":1,"excellentOptions":1}}""")]
    [TestCase("Nobody", """{"item":{"group":0,"number":1}}""")]
    [TestCase("ElevenChars", """{"item":{"group":0,"number":1}}""")]
    [TestCase("Hero", "{}")]
    public async Task InvalidRequestsReturnReadableErrorAsync(string name, string body)
    {
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        using var response = await this._http.PostAsync($"/api/players/{name}/items", content).ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var error = await ReadErrorAsync(response).ConfigureAwait(false);
        Assert.That(error, Is.Not.Empty);
        Assert.That(error, Does.Not.Contain("Parameter '"));
        this.VerifyGiven(Times.Never());
    }

    /// <summary>A level which doesn't fit a byte is refused by the model binding, before the operation runs.</summary>
    [Test]
    public async Task OutOfRangeLevelIsRefusedAsync()
    {
        using var content = new StringContent("""{"item":{"group":0,"number":1,"level":300}}""", System.Text.Encoding.UTF8, "application/json");
        using var response = await this._http.PostAsync("/api/players/Hero/items", content).ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        this.VerifyGiven(Times.Never());
    }

    /// <summary>An offline character is a conflict.</summary>
    [Test]
    public async Task OfflineCharacterReturnsConflictAsync()
    {
        Mock.Get(this._host.App.Services.GetRequiredService<ILoginServer>()).Setup(l => l.GetSnapshotAsync()).ReturnsAsync(new Dictionary<string, byte>());
        using var response = await this.PostAsync("Hero", new { item = new ItemSpecification(0, 1, 7) }).ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await ReadErrorAsync(response).ConfigureAwait(false), Is.Not.Empty);
    }

    /// <summary>The game server's failure is reported as uncertain, without the text of the exception.</summary>
    [Test]
    public async Task LostConnectionIsUncertainAsync()
    {
        this._live.Setup(s => s.GiveItemAsync("Hero", It.IsAny<Guid>(), It.IsAny<ItemSpecification>(), It.IsAny<CancellationToken>())).ThrowsAsync(new TimeoutException("secret detail"));
        var item = new ItemSpecification(0, 1, 7);
        using var preview = await this.PostAsync("Hero", new { item }).ConfigureAwait(false);
        var token = JsonDocument.Parse(await preview.Content.ReadAsStringAsync().ConfigureAwait(false)).RootElement.GetProperty("confirmationToken").GetString();
        using var response = await this.PostAsync("Hero", new { item, apply = true, confirmationToken = token }).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(text, Does.Contain("\"kind\":\"Uncertain\"").And.Not.Contain("secret detail"));
    }

    /// <summary>A viewer lists the online players, and sees which one is a game master.</summary>
    [Test]
    public async Task ViewerListsOnlinePlayersAsync()
    {
        this.UseKey("omu_viewer-key-for-mcp-integration-tests");
        var hero = await this.ReadHeroAsync().ConfigureAwait(false);
        Assert.That(hero.GetProperty("character").GetString(), Is.EqualTo("Hero"));
        Assert.That(hero.GetProperty("account").GetString(), Is.EqualTo("tester"));
        Assert.That(hero.GetProperty("masterLevel").GetInt32(), Is.EqualTo(2));
        Assert.That(hero.GetProperty("privileged").GetBoolean(), Is.False);

        this._player = this._player with { Privileged = true };
        Assert.That((await this.ReadHeroAsync().ConfigureAwait(false)).GetProperty("privileged").GetBoolean(), Is.True);
    }

    /// <summary>Paging parameters outside their range are refused, and no key is unauthorized.</summary>
    [Test]
    public async Task PlayerListChecksPagingAndKeyAsync()
    {
        using var tooMany = await this._http.GetAsync("/api/players?limit=101").ConfigureAwait(false);
        Assert.That(tooMany.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var negative = await this._http.GetAsync("/api/players?offset=-1").ConfigureAwait(false);
        Assert.That(negative.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        this._http.DefaultRequestHeaders.Clear();
        using var anonymous = await this._http.GetAsync("/api/players").ConfigureAwait(false);
        Assert.That(anonymous.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return json.RootElement.GetProperty("error").GetString() ?? string.Empty;
    }

    private async Task<JsonElement> ReadHeroAsync()
    {
        using var response = await this._http.GetAsync("/api/players").ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false)).RootElement;
        return json.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("character").GetString() == "Hero").Clone();
    }

    private void UseKey(string key)
    {
        this._http.DefaultRequestHeaders.Clear();
        this._http.DefaultRequestHeaders.Add("X-Api-Key", key);
    }

    private Task<HttpResponseMessage> PostAsync(string name, object body)
        => this._http.PostAsJsonAsync($"/api/players/{name}/items", body, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private void VerifyGiven(Times times)
        => this._live.Verify(s => s.GiveItemAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<ItemSpecification>(), It.IsAny<CancellationToken>()), times);
}
