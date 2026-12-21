// <copyright file="AuthAndAdminUsersApiTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Api;

using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Web.AdminPanel.Auth;
using MUnique.OpenMU.Web.Tests.AdminAuth;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>Exercises the cookie login and admin-user REST endpoints of the GM tool.</summary>
[TestFixture]
public sealed class AuthAndAdminUsersApiTests
{
    private const string AdminPassword = "a-very-long-test-password";
    private McpIntegrationTests _host = null!;
    private HttpClient _anonymous = null!;

    /// <summary>Starts an isolated HTTP host with in-memory admin users.</summary>
    [SetUp]
    public async Task SetUpAsync()
    {
        this._host = new McpIntegrationTests();
        await this._host.SetUpAsync().ConfigureAwait(false);
        this._anonymous = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new Uri(this._host.App.Urls.Single()) };
    }

    /// <summary>Stops the isolated host.</summary>
    [TearDown]
    public async Task TearDownAsync()
    {
        this._anonymous?.Dispose();
        await this._host.TearDownAsync().ConfigureAwait(false);
    }

    /// <summary>Cookie login returns the effective roles and me, and logout clears the session.</summary>
    [TestCase("Viewer", "Support")]
    [TestCase("Operator", "GM")]
    [TestCase("Administrator", "Admin")]
    public async Task CookieLoginMeAndLogoutAsync(string role, string expectedDisplayRole)
    {
        var loginName = "user" + role.ToLowerInvariant();
        await this.CreateUserAsync(loginName, role).ConfigureAwait(false);
        using var client = this.CreateCookieClient();

        using var failed = await client.PostAsJsonAsync("/api/auth/login", new { loginName, password = "wrong-password-here" }).ConfigureAwait(false);
        Assert.That(failed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await failed.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("status").GetString(), Is.EqualTo("Failed"));

        using var login = await client.PostAsJsonAsync("/api/auth/login", new { loginName, password = AdminPassword }).ConfigureAwait(false);
        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var body = await login.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        Assert.That(body.GetProperty("status").GetString(), Is.EqualTo("Succeeded"));
        Assert.That(body.GetProperty("user").GetProperty("displayRole").GetString(), Is.EqualTo(expectedDisplayRole));

        using var me = await client.GetAsync("/api/auth/me").ConfigureAwait(false);
        Assert.That(me.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var meBody = await me.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        Assert.That(meBody.GetProperty("loginName").GetString(), Is.EqualTo(loginName));
        Assert.That(meBody.GetProperty("displayRole").GetString(), Is.EqualTo(expectedDisplayRole));
        Assert.That(meBody.GetProperty("effectiveRoles").EnumerateArray().Select(e => e.GetString()), Does.Not.Contain("Unrelated"));

        using var logout = await client.PostAsync("/api/auth/logout", null).ConfigureAwait(false);
        Assert.That(logout.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        using var afterLogout = await client.GetAsync("/api/auth/me").ConfigureAwait(false);
        Assert.That(afterLogout.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    /// <summary>Anonymous me is refused and repeated wrong passwords lock the user out.</summary>
    [Test]
    public async Task AnonymousAndLockoutAsync()
    {
        using (var anonymousMe = await this._anonymous.GetAsync("/api/auth/me").ConfigureAwait(false))
        {
            Assert.That(anonymousMe.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        }

        await this.CreateUserAsync("locked", "Operator").ConfigureAwait(false);
        using var client = this.CreateCookieClient();
        string? status = null;
        for (var i = 0; i < 5; i++)
        {
            using var failed = await client.PostAsJsonAsync("/api/auth/login", new { loginName = "locked", password = "wrong-password-here" }).ConfigureAwait(false);
            status = (await failed.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("status").GetString();
        }

        Assert.That(status, Is.EqualTo("LockedOut"));
        using var lockedOut = await client.PostAsJsonAsync("/api/auth/login", new { loginName = "locked", password = AdminPassword }).ConfigureAwait(false);
        Assert.That((await lockedOut.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("status").GetString(), Is.EqualTo("LockedOut"));
    }

    /// <summary>A user with a second factor gets a challenge token and can only finish with a valid code.</summary>
    [Test]
    public async Task TwoFactorLoginAsync()
    {
        var (key, _) = await this.CreateUserWithAuthenticatorAsync("totpuser", "Operator").ConfigureAwait(false);
        using var client = this.CreateCookieClient();

        using var login = await client.PostAsJsonAsync("/api/auth/login", new { loginName = "totpuser", password = AdminPassword }).ConfigureAwait(false);
        var loginBody = await login.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        Assert.That(loginBody.GetProperty("status").GetString(), Is.EqualTo("TwoFactorRequired"));
        var token = loginBody.GetProperty("twoFactorToken").GetString();
        Assert.That(token, Is.Not.Null.And.Not.Empty);
        using (var notYet = await client.GetAsync("/api/auth/me").ConfigureAwait(false))
        {
            Assert.That(notYet.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        }

        using var wrong = await client.PostAsJsonAsync("/api/auth/login/2fa", new { twoFactorToken = token, code = "000000" }).ConfigureAwait(false);
        Assert.That((await wrong.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("status").GetString(), Is.EqualTo("Failed"));
        var totpCode = TestTotpGenerator.Generate(key);
        using var complete = await client.PostAsJsonAsync("/api/auth/login/2fa", new { twoFactorToken = token, code = totpCode }).ConfigureAwait(false);
        var completeBody = await complete.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        Assert.That(completeBody.GetProperty("status").GetString(), Is.EqualTo("Succeeded"));
        Assert.That(completeBody.GetProperty("user").GetProperty("displayRole").GetString(), Is.EqualTo("GM"));
        using var me = await client.GetAsync("/api/auth/me").ConfigureAwait(false);
        Assert.That(me.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Consumed challenge token and replayed TOTP code within the same time step must both fail.
        using var secondClient = this.CreateCookieClient();
        using var reusedChallenge = await secondClient.PostAsJsonAsync("/api/auth/login/2fa", new { twoFactorToken = token, code = totpCode }).ConfigureAwait(false);
        Assert.That((await reusedChallenge.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("status").GetString(), Is.EqualTo("Failed"));

        using var secondLogin = await secondClient.PostAsJsonAsync("/api/auth/login", new { loginName = "totpuser", password = AdminPassword }).ConfigureAwait(false);
        var secondToken = (await secondLogin.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("twoFactorToken").GetString();
        using var replayedTotp = await secondClient.PostAsJsonAsync("/api/auth/login/2fa", new { twoFactorToken = secondToken, code = totpCode }).ConfigureAwait(false);
        Assert.That((await replayedTotp.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("status").GetString(), Is.EqualTo("Failed"));
    }

    /// <summary>Recovery codes complete two-factor login once and cannot be redeemed a second time.</summary>
    [Test]
    public async Task TwoFactorRecoveryCodeIsSingleUseAsync()
    {
        var (_, recoveryCodes) = await this.CreateUserWithAuthenticatorAsync("recoverygm", "Operator").ConfigureAwait(false);
        var recoveryCode = recoveryCodes[0];

        using var firstClient = this.CreateCookieClient();
        using var firstLogin = await firstClient.PostAsJsonAsync("/api/auth/login", new { loginName = "recoverygm", password = AdminPassword }).ConfigureAwait(false);
        var firstToken = (await firstLogin.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("twoFactorToken").GetString();
        using var redeemed = await firstClient.PostAsJsonAsync("/api/auth/login/2fa", new { twoFactorToken = firstToken, code = recoveryCode, isRecoveryCode = true }).ConfigureAwait(false);
        Assert.That((await redeemed.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("status").GetString(), Is.EqualTo("Succeeded"));

        using var secondClient = this.CreateCookieClient();
        using var secondLogin = await secondClient.PostAsJsonAsync("/api/auth/login", new { loginName = "recoverygm", password = AdminPassword }).ConfigureAwait(false);
        var secondToken = (await secondLogin.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("twoFactorToken").GetString();
        using var reused = await secondClient.PostAsJsonAsync("/api/auth/login/2fa", new { twoFactorToken = secondToken, code = recoveryCode, isRecoveryCode = true }).ConfigureAwait(false);
        Assert.That((await reused.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("status").GetString(), Is.EqualTo("Failed"));
    }

    /// <summary>Enforces self-modification guards, last-admin protection, disabled-account login rejection and role validation.</summary>
    [Test]
    public async Task EnforcesSelfProtectionLastAdminDisabledLoginAndRoleValidationAsync()
    {
        var admin1 = await this.CreateUserAsync("admin1", "Administrator").ConfigureAwait(false);
        await this.CreateUserAsync("supportuser", "Viewer").ConfigureAwait(false);

        using var apiKeyAdmin = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new Uri(this._host.App.Urls.Single()) };
        apiKeyAdmin.DefaultRequestHeaders.Add("X-Api-Key", "omu_mcp-admin-test");
        using (var disableLastAdmin = await apiKeyAdmin.PutAsJsonAsync($"/api/admin-users/{admin1.Id}/status", new { isDisabled = true }).ConfigureAwait(false))
        {
            Assert.That(disableLastAdmin.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var deleteLastAdmin = await apiKeyAdmin.DeleteAsync($"/api/admin-users/{admin1.Id}").ConfigureAwait(false))
        {
            Assert.That(deleteLastAdmin.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        var admin2 = await this.CreateUserAsync("admin2", "Administrator").ConfigureAwait(false);
        using var adminClient = this.CreateCookieClient();
        await this.LoginAsync(adminClient, "admin1").ConfigureAwait(false);

        using (var disableSelf = await adminClient.PutAsJsonAsync($"/api/admin-users/{admin1.Id}/status", new { isDisabled = true }).ConfigureAwait(false))
        {
            Assert.That(disableSelf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var deleteSelf = await adminClient.DeleteAsync($"/api/admin-users/{admin1.Id}").ConfigureAwait(false))
        {
            Assert.That(deleteSelf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var disableSecondAdmin = await adminClient.PutAsJsonAsync($"/api/admin-users/{admin2.Id}/status", new { isDisabled = true }).ConfigureAwait(false))
        {
            Assert.That(disableSecondAdmin.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using (var disabledClient = this.CreateCookieClient())
        {
            using var disabledLogin = await disabledClient.PostAsJsonAsync("/api/auth/login", new { loginName = "admin2", password = AdminPassword }).ConfigureAwait(false);
            Assert.That((await disabledLogin.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("status").GetString(), Is.EqualTo("Failed"));
        }

        using (var invalidRole = await adminClient.PostAsJsonAsync("/api/admin-users", new { loginName = "badrole", password = AdminPassword, role = "SuperAdmin", allowCashShop = false }).ConfigureAwait(false))
        {
            Assert.That(invalidRole.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var viewerWithCashShop = await adminClient.PostAsJsonAsync("/api/admin-users", new { loginName = "badviewer", password = AdminPassword, role = "Viewer", allowCashShop = true }).ConfigureAwait(false))
        {
            Assert.That(viewerWithCashShop.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using var supportClient = this.CreateCookieClient();
        await this.LoginAsync(supportClient, "supportuser").ConfigureAwait(false);
        using var supportForbidden = await supportClient.GetAsync("/api/admin-users").ConfigureAwait(false);
        Assert.That(supportForbidden.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    /// <summary>Administrators manage admin users; GMs are refused.</summary>
    [Test]
    public async Task AdminUsersAreOnlyAccessibleByAdministratorsAsync()
    {
        await this.CreateUserAsync("admin", "Administrator").ConfigureAwait(false);
        await this.CreateUserAsync("gm", "Operator").ConfigureAwait(false);
        using var admin = this.CreateCookieClient();
        await this.LoginAsync(admin, "admin").ConfigureAwait(false);
        using (var list = await admin.GetAsync("/api/admin-users").ConfigureAwait(false))
        {
            Assert.That(list.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var body = await list.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
            Assert.That(body.GetProperty("total").GetInt32(), Is.GreaterThanOrEqualTo(2));
        }

        using var created = await admin.PostAsJsonAsync("/api/admin-users", new { loginName = "support1", password = AdminPassword, role = "Viewer", allowCashShop = false }).ConfigureAwait(false);
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var createdBody = await created.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        var id = createdBody.GetProperty("id").GetGuid();
        Assert.That(createdBody.GetProperty("displayRole").GetString(), Is.EqualTo("Support"));

        using var role = await admin.PutAsJsonAsync($"/api/admin-users/{id}/role", new { role = "Operator", allowCashShop = true }).ConfigureAwait(false);
        Assert.That(role.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var roleBody = await role.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        Assert.That(roleBody.GetProperty("displayRole").GetString(), Is.EqualTo("GM"));
        Assert.That(roleBody.GetProperty("allowCashShop").GetBoolean(), Is.True);
        Assert.That(roleBody.GetProperty("effectiveRoles").EnumerateArray().Select(e => e.GetString()), Does.Contain(AdminRoles.CashShop));

        using var status = await admin.PutAsJsonAsync($"/api/admin-users/{id}/status", new { isDisabled = true }).ConfigureAwait(false);
        Assert.That(status.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await status.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("isDisabled").GetBoolean(), Is.True);

        using var password = await admin.PutAsJsonAsync($"/api/admin-users/{id}/password", new { password = "another-long-test-password" }).ConfigureAwait(false);
        Assert.That(password.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var deleted = await admin.DeleteAsync($"/api/admin-users/{id}").ConfigureAwait(false);
        Assert.That(deleted.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await deleted.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("deleted").GetBoolean(), Is.True);

        using var gm = this.CreateCookieClient();
        await this.LoginAsync(gm, "gm").ConfigureAwait(false);
        using var forbiddenList = await gm.GetAsync("/api/admin-users").ConfigureAwait(false);
        Assert.That(forbiddenList.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var forbiddenCreate = await gm.PostAsJsonAsync("/api/admin-users", new { loginName = "nope", password = AdminPassword, role = "Viewer" }).ConfigureAwait(false);
        Assert.That(forbiddenCreate.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    /// <summary>An operator may not grant GameMaster state to a game account.</summary>
    [Test]
    public async Task OperatorCannotGrantGameMasterStateAsync()
    {
        await this.CreateUserAsync("gm", "Operator").ConfigureAwait(false);
        Mock.Get(this._host.App.Services.GetRequiredService<ILoginServer>())
            .Setup(l => l.GetSnapshotAsync())
            .ReturnsAsync(new Dictionary<string, byte>());
        using var gm = this.CreateCookieClient();
        await this.LoginAsync(gm, "gm").ConfigureAwait(false);
        using var response = await gm.PutAsJsonAsync("/api/accounts/tester/state", new { state = "GameMaster", reason = "Test privilege" }).ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    private HttpClient CreateCookieClient() => new(new HttpClientHandler { UseProxy = false, CookieContainer = new CookieContainer() })
    {
        BaseAddress = new Uri(this._host.App.Urls.Single()),
    };

    private async ValueTask LoginAsync(HttpClient client, string loginName)
    {
        using var login = await client.PostAsJsonAsync("/api/auth/login", new { loginName, password = AdminPassword }).ConfigureAwait(false);
        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var body = await login.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        Assert.That(body.GetProperty("status").GetString(), Is.EqualTo("Succeeded"), body.ToString());
    }

    private async ValueTask<AdminUser> CreateUserAsync(string loginName, string role)
    {
        using var scope = this._host.App.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AdminUser>>();
        var user = new AdminUser { Id = Guid.NewGuid(), LoginName = loginName, Roles = role };
        var result = await userManager.CreateAsync(user, AdminPassword).ConfigureAwait(false);
        Assert.That(result.Succeeded, Is.True, string.Join(" ", result.Errors.Select(e => e.Description)));
        return user;
    }

    private async ValueTask<(string Key, IReadOnlyList<string> RecoveryCodes)> CreateUserWithAuthenticatorAsync(string loginName, string role)
    {
        var user = await this.CreateUserAsync(loginName, role).ConfigureAwait(false);
        using var scope = this._host.App.Services.CreateScope();
        var setupService = scope.ServiceProvider.GetRequiredService<AuthenticatorSetupService>();
        var setup = await setupService.BeginSetupAsync(user).ConfigureAwait(false);
        var key = setup.SharedKey.Replace(" ", string.Empty);
        var recoveryCodes = await setupService.ConfirmSetupAsync(user, TestTotpGenerator.Generate(key)).ConfigureAwait(false);
        Assert.That(recoveryCodes, Is.Not.Null.And.Not.Empty);
        return (key, recoveryCodes!);
    }
}
