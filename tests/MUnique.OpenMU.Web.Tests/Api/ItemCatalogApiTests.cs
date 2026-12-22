// <copyright file="ItemCatalogApiTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Api;

using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>Exercises <c>GET /api/items</c> with real authentication.</summary>
[TestFixture]
public sealed class ItemCatalogApiTests : System.IDisposable
{
    private McpIntegrationTests _host = null!;
    private HttpClient _http = null!;

    /// <summary>Starts an isolated HTTP host with a few items.</summary>
    [SetUp]
    public async Task SetUpAsync()
    {
        this._host = new McpIntegrationTests();
        await this._host.SetUpAsync().ConfigureAwait(false);
        this._http = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new Uri(this._host.App.Urls.Single()) };
        var configuration = await this._host.App.Services.GetRequiredService<IDataSource<GameConfiguration>>().GetOwnerAsync().ConfigureAwait(false);
        using var context = this._host.App.Services.GetRequiredService<IPersistenceContextProvider>().CreateNewContext();
        AddItem(context, configuration, 13, 191, "Earring of Vitality");
        AddItem(context, configuration, 13, 192, "Localized Ring");
        var localized = configuration.Items.Single(i => i.Number == 192);
        localized.Name = new LocalizedString("Localized Ring").WithTranslation(new CultureInfo("vi"), "Nhan Viet").WithSourceKey("ring.key").WithSourceStamp();
        for (short i = 1; i <= 60; i++)
        {
            AddItem(context, configuration, 14, i, $"Bulk {i}");
        }

        this._http.DefaultRequestHeaders.Add("X-Api-Key", "omu_viewer-key-for-mcp-integration-tests");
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

    private static void AddItem(IContext context, GameConfiguration configuration, byte group, short number, string name)
    {
        var item = context.CreateNew<ItemDefinition>();
        item.Group = group;
        item.Number = number;
        item.Name = name;
        item.Width = 1;
        item.Height = 1;
        configuration.Items.Add(item);
    }

    /// <summary>A viewer finds an item by name, in any case, and by its group and number.</summary>
    /// <param name="search">The search text.</param>
    [TestCase("earring of vit")]
    [TestCase("13/191")]
    public async Task ViewerFindsItemAsync(string search)
    {
        using var response = await this._http.GetAsync("/api/items?search=" + Uri.EscapeDataString(search)).ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        var item = json.RootElement.GetProperty("items").EnumerateArray().Single();
        Assert.That(item.GetProperty("group").GetInt32(), Is.EqualTo(13));
        Assert.That(item.GetProperty("number").GetInt32(), Is.EqualTo(191));
        Assert.That(item.GetProperty("name").GetString(), Is.EqualTo("Earring of Vitality"));
        Assert.That(item.GetProperty("optionLevels").ValueKind, Is.EqualTo(JsonValueKind.Array));
    }

    /// <summary>Without a search, the response holds 50 items, sorted, and the real total.</summary>
    [Test]
    public async Task ReturnsAtMostFiftyItemsAsync()
    {
        using var response = await this._http.GetAsync("/api/items").ConfigureAwait(false);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        var items = json.RootElement.GetProperty("items");
        Assert.That(items.GetArrayLength(), Is.EqualTo(50));
        Assert.That(json.RootElement.GetProperty("total").GetInt32(), Is.EqualTo(63));
        Assert.That(items[0].GetProperty("group").GetInt32(), Is.EqualTo(0));
        Assert.That(items[1].GetProperty("group").GetInt32(), Is.EqualTo(13));
    }

    /// <summary>The names are searched without their localization metadata.</summary>
    /// <param name="search">The search text.</param>
    /// <param name="found">Whether the localized item is expected.</param>
    [TestCase("localized ring", true)]
    [TestCase("nhan viet", true)]
    [TestCase("@src", false)]
    [TestCase("||", false)]
    [TestCase("ring.key", false)]
    public async Task SearchIgnoresLocalizationMetadataAsync(string search, bool found)
    {
        using var response = await this._http.GetAsync("/api/items?search=" + Uri.EscapeDataString(search)).ConfigureAwait(false);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        var numbers = json.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("number").GetInt32());
        Assert.That(numbers.Contains(192), Is.EqualTo(found));
    }

    /// <summary>A request without a key is refused.</summary>
    [Test]
    public async Task WithoutKeyIsUnauthorizedAsync()
    {
        this._http.DefaultRequestHeaders.Clear();
        using var response = await this._http.GetAsync("/api/items").ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    /// <summary>A key without the viewer role is refused.</summary>
    [Test]
    public async Task UnrelatedRoleIsForbiddenAsync()
    {
        this._http.DefaultRequestHeaders.Clear();
        this._http.DefaultRequestHeaders.Add("X-Api-Key", "omu_unrelated-role");
        using var response = await this._http.GetAsync("/api/items").ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }
}
