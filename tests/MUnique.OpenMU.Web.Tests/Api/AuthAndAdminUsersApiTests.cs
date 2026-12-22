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

    /// <summary>The current identity exposes implied roles for administrators and cash-shop GMs.</summary>
    [Test]
    public async Task MeReturnsEffectiveRolesForAdminAndCashShopGmAsync()
    {
        await this.CreateUserAsync("roledisplayadmin", "Administrator").ConfigureAwait(false);
        await this.CreateUserAsync("roledisplaycashgm", "Operator,CashShop").ConfigureAwait(false);

        using var adminClient = this.CreateCookieClient();
        await this.LoginAsync(adminClient, "roledisplayadmin").ConfigureAwait(false);
        using (var adminMe = await adminClient.GetAsync("/api/auth/me").ConfigureAwait(false))
        {
            Assert.That(adminMe.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var body = await adminMe.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
            Assert.That(body.GetProperty("displayRole").GetString(), Is.EqualTo("Admin"));
            Assert.That(body.GetProperty("roles").EnumerateArray().Select(e => e.GetString()), Does.Contain(AdminRoles.Administrator));
            Assert.That(
                body.GetProperty("effectiveRoles").EnumerateArray().Select(e => e.GetString()),
                Is.SupersetOf(new[] { AdminRoles.Viewer, AdminRoles.Operator, AdminRoles.Administrator, AdminRoles.CashShop }));
        }

        using var gmClient = this.CreateCookieClient();
        await this.LoginAsync(gmClient, "roledisplaycashgm").ConfigureAwait(false);
        using (var gmMe = await gmClient.GetAsync("/api/auth/me").ConfigureAwait(false))
        {
            Assert.That(gmMe.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var body = await gmMe.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
            Assert.That(body.GetProperty("displayRole").GetString(), Is.EqualTo("GM"));
            var effectiveRoles = body.GetProperty("effectiveRoles").EnumerateArray().Select(e => e.GetString()).ToArray();
            Assert.That(effectiveRoles, Does.Contain(AdminRoles.Viewer).And.Contain(AdminRoles.Operator).And.Contain(AdminRoles.CashShop));
            Assert.That(effectiveRoles, Does.Not.Contain(AdminRoles.Administrator));
        }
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

    /// <summary>The role endpoint refuses to demote the last active administrator but allows it while another exists.</summary>
    [Test]
    public async Task LastActiveAdministratorCannotBeDemotedAsync()
    {
        var admin1 = await this.CreateUserAsync("demoteadmin1", "Administrator").ConfigureAwait(false);
        var admin2 = await this.CreateUserAsync("demoteadmin2", "Administrator").ConfigureAwait(false);
        using var firstAdmin = this.CreateCookieClient();
        await this.LoginAsync(firstAdmin, "demoteadmin1").ConfigureAwait(false);

        using (var demoteFirst = await firstAdmin.PutAsJsonAsync($"/api/admin-users/{admin1.Id}/role", new { role = "Operator", allowCashShop = false }).ConfigureAwait(false))
        {
            Assert.That(demoteFirst.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var demotedBody = await demoteFirst.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
            Assert.That(demotedBody.GetProperty("displayRole").GetString(), Is.EqualTo("GM"));
        }

        using var lastAdmin = this.CreateCookieClient();
        await this.LoginAsync(lastAdmin, "demoteadmin2").ConfigureAwait(false);
        using (var demoteLast = await lastAdmin.PutAsJsonAsync($"/api/admin-users/{admin2.Id}/role", new { role = "Viewer", allowCashShop = false }).ConfigureAwait(false))
        {
            Assert.That(demoteLast.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using var stillAdmin = await lastAdmin.GetAsync("/api/admin-users").ConfigureAwait(false);
        Assert.That(stillAdmin.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var adminView = (await stillAdmin.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false))
            .GetProperty("items")
            .EnumerateArray()
            .Single(item => item.GetProperty("loginName").GetString() == "demoteadmin2");
        Assert.That(adminView.GetProperty("displayRole").GetString(), Is.EqualTo("Admin"));
    }

    /// <summary>A disabled administrator does not count as an active administrator for the demotion guard.</summary>
    [Test]
    public async Task DisabledAdministratorDoesNotCountAsActiveForDemotionAsync()
    {
        var activeAdmin = await this.CreateUserAsync("activeguardadmin", "Administrator").ConfigureAwait(false);
        var disabledAdmin = await this.CreateUserAsync("disabledguardadmin", "Administrator").ConfigureAwait(false);
        await this.SetDisabledAsync("disabledguardadmin", true).ConfigureAwait(false);
        using var client = this.CreateCookieClient();
        await this.LoginAsync(client, "activeguardadmin").ConfigureAwait(false);

        using (var demoteLastActive = await client.PutAsJsonAsync($"/api/admin-users/{activeAdmin.Id}/role", new { role = "Operator", allowCashShop = false }).ConfigureAwait(false))
        {
            Assert.That(demoteLastActive.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using var demoteDisabled = await client.PutAsJsonAsync($"/api/admin-users/{disabledAdmin.Id}/role", new { role = "Viewer", allowCashShop = false }).ConfigureAwait(false);
        Assert.That(demoteDisabled.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    /// <summary>A disabled administrator does not count as an active administrator for the deletion guard.</summary>
    [Test]
    public async Task DisabledAdministratorDoesNotCountAsActiveForDeletionAsync()
    {
        var activeAdmin = await this.CreateUserAsync("activedeleteadmin", "Administrator").ConfigureAwait(false);
        var disabledAdmin = await this.CreateUserAsync("disableddeleteadmin", "Administrator").ConfigureAwait(false);
        await this.SetDisabledAsync("disableddeleteadmin", true).ConfigureAwait(false);

        using var apiKeyAdmin = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new Uri(this._host.App.Urls.Single()) };
        apiKeyAdmin.DefaultRequestHeaders.Add("X-Api-Key", "omu_mcp-admin-test");

        using (var deleteActive = await apiKeyAdmin.DeleteAsync($"/api/admin-users/{activeAdmin.Id}").ConfigureAwait(false))
        {
            Assert.That(deleteActive.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var remaining = await apiKeyAdmin.GetAsync("/api/admin-users").ConfigureAwait(false))
        {
            Assert.That(remaining.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var users = (await remaining.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("items").EnumerateArray().ToArray();
            Assert.That(users.Select(u => u.GetProperty("loginName").GetString()), Does.Contain("activedeleteadmin"));
        }

        using (var deleteDisabled = await apiKeyAdmin.DeleteAsync($"/api/admin-users/{disabledAdmin.Id}").ConfigureAwait(false))
        {
            Assert.That(deleteDisabled.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }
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

    /// <summary>Unknown users, invalid requests and unknown challenges fail without creating a session.</summary>
    [Test]
    public async Task LoginAndTwoFactorFailurePathsAsync()
    {
        using var client = this.CreateCookieClient();
        using (var unknownUser = await client.PostAsJsonAsync("/api/auth/login", new { loginName = "nobody", password = AdminPassword }).ConfigureAwait(false))
        {
            Assert.That(unknownUser.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That((await unknownUser.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("status").GetString(), Is.EqualTo("Failed"));
        }

        using (var invalidLoginBody = await client.PostAsJsonAsync("/api/auth/login", new { loginName = string.Empty, password = string.Empty }).ConfigureAwait(false))
        {
            Assert.That(invalidLoginBody.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var unknownChallenge = await client.PostAsJsonAsync("/api/auth/login/2fa", new { twoFactorToken = "not-a-real-token", code = "123456" }).ConfigureAwait(false))
        {
            Assert.That(unknownChallenge.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That((await unknownChallenge.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("status").GetString(), Is.EqualTo("Failed"));
        }

        using (var invalidTwoFactorBody = await client.PostAsJsonAsync("/api/auth/login/2fa", new { twoFactorToken = string.Empty, code = string.Empty }).ConfigureAwait(false))
        {
            Assert.That(invalidTwoFactorBody.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var anonymousLogout = await client.PostAsync("/api/auth/logout", null).ConfigureAwait(false))
        {
            Assert.That(anonymousLogout.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        }
    }

    /// <summary>Spaces and hyphens in an authenticator code are ignored during two-factor login.</summary>
    [Test]
    public async Task TwoFactorCodeFormattingIsNormalizedAsync()
    {
        var (key, _) = await this.CreateUserWithAuthenticatorAsync("formattedtotp", "Operator").ConfigureAwait(false);
        using var client = this.CreateCookieClient();
        using var login = await client.PostAsJsonAsync("/api/auth/login", new { loginName = "formattedtotp", password = AdminPassword }).ConfigureAwait(false);
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("twoFactorToken").GetString();
        var code = TestTotpGenerator.Generate(key);
        var formatted = $"{code[..2]}-{code[2..4]} {code[4..]}";
        using var complete = await client.PostAsJsonAsync("/api/auth/login/2fa", new { twoFactorToken = token, code = formatted }).ConfigureAwait(false);
        Assert.That((await complete.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("status").GetString(), Is.EqualTo("Succeeded"));
    }

    /// <summary>Repeated invalid authenticator codes lock the account out before the code is checked again.</summary>
    [Test]
    public async Task RepeatedBadTwoFactorCodesLockOutUserAsync()
    {
        var (key, _) = await this.CreateUserWithAuthenticatorAsync("lockedtotp", "Operator").ConfigureAwait(false);
        using var client = this.CreateCookieClient();
        using var login = await client.PostAsJsonAsync("/api/auth/login", new { loginName = "lockedtotp", password = AdminPassword }).ConfigureAwait(false);
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("twoFactorToken").GetString();
        var validCode = TestTotpGenerator.Generate(key);
        var invalidCode = validCode == "000000" ? "111111" : "000000";
        var statuses = new List<string?>();
        for (var i = 0; i < 5; i++)
        {
            using var attempt = await client.PostAsJsonAsync("/api/auth/login/2fa", new { twoFactorToken = token, code = invalidCode }).ConfigureAwait(false);
            statuses.Add((await attempt.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("status").GetString());
        }

        Assert.That(statuses.Take(4), Is.All.EqualTo("Failed"));
        Assert.That(statuses[4], Is.EqualTo("LockedOut"));
        using var lockedOut = await client.PostAsJsonAsync("/api/auth/login/2fa", new { twoFactorToken = token, code = validCode }).ConfigureAwait(false);
        Assert.That((await lockedOut.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("status").GetString(), Is.EqualTo("LockedOut"));
    }

    /// <summary>A user disabled after the password step loses the pending challenge token.</summary>
    [Test]
    public async Task DisabledUserPendingChallengeIsRejectedAndConsumedAsync()
    {
        var (key, _) = await this.CreateUserWithAuthenticatorAsync("disabledtotp", "Operator").ConfigureAwait(false);
        using var client = this.CreateCookieClient();
        using var login = await client.PostAsJsonAsync("/api/auth/login", new { loginName = "disabledtotp", password = AdminPassword }).ConfigureAwait(false);
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("twoFactorToken").GetString();
        await this.SetDisabledAsync("disabledtotp", true).ConfigureAwait(false);

        var code = TestTotpGenerator.Generate(key);
        using (var rejected = await client.PostAsJsonAsync("/api/auth/login/2fa", new { twoFactorToken = token, code }).ConfigureAwait(false))
        {
            Assert.That((await rejected.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("status").GetString(), Is.EqualTo("Failed"));
        }

        await this.SetDisabledAsync("disabledtotp", false).ConfigureAwait(false);
        using (var reused = await client.PostAsJsonAsync("/api/auth/login/2fa", new { twoFactorToken = token, code }).ConfigureAwait(false))
        {
            Assert.That((await reused.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("status").GetString(), Is.EqualTo("Failed"));
        }

        using var me = await client.GetAsync("/api/auth/me").ConfigureAwait(false);
        Assert.That(me.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    /// <summary>Admin user edits validate roles and passwords and refuse unknown identifiers.</summary>
    [Test]
    public async Task AdminUsersRejectInvalidInputsAndUnknownIdsAsync()
    {
        await this.CreateUserAsync("admin", "Administrator").ConfigureAwait(false);
        using var admin = this.CreateCookieClient();
        await this.LoginAsync(admin, "admin").ConfigureAwait(false);
        var unknownId = Guid.NewGuid();

        using (var weakPassword = await admin.PostAsJsonAsync("/api/admin-users", new { loginName = "weakuser", password = "short", role = "Viewer" }).ConfigureAwait(false))
        {
            Assert.That(weakPassword.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var duplicateName = await admin.PostAsJsonAsync("/api/admin-users", new { loginName = "admin", password = AdminPassword, role = "Viewer" }).ConfigureAwait(false))
        {
            Assert.That(duplicateName.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var invalidCreateRole = await admin.PostAsJsonAsync("/api/admin-users", new { loginName = "rootuser", password = AdminPassword, role = "Root" }).ConfigureAwait(false))
        {
            Assert.That(invalidCreateRole.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        Guid targetId;
        using (var target = await admin.PostAsJsonAsync("/api/admin-users", new { loginName = "targetuser", password = AdminPassword, role = "Viewer", allowCashShop = false }).ConfigureAwait(false))
        {
            Assert.That(target.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            targetId = (await target.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("id").GetGuid();
        }

        using (var invalidRole = await admin.PutAsJsonAsync($"/api/admin-users/{targetId}/role", new { role = "Root", allowCashShop = false }).ConfigureAwait(false))
        {
            Assert.That(invalidRole.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var cashShopViewer = await admin.PutAsJsonAsync($"/api/admin-users/{targetId}/role", new { role = "Viewer", allowCashShop = true }).ConfigureAwait(false))
        {
            Assert.That(cashShopViewer.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var unknownRoleTarget = await admin.PutAsJsonAsync($"/api/admin-users/{unknownId}/role", new { role = "Operator", allowCashShop = false }).ConfigureAwait(false))
        {
            Assert.That(unknownRoleTarget.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var unknownStatusTarget = await admin.PutAsJsonAsync($"/api/admin-users/{unknownId}/status", new { isDisabled = true }).ConfigureAwait(false))
        {
            Assert.That(unknownStatusTarget.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var unknownPasswordTarget = await admin.PutAsJsonAsync($"/api/admin-users/{unknownId}/password", new { password = "another-long-test-password" }).ConfigureAwait(false))
        {
            Assert.That(unknownPasswordTarget.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var weakReset = await admin.PutAsJsonAsync($"/api/admin-users/{targetId}/password", new { password = "short" }).ConfigureAwait(false))
        {
            Assert.That(weakReset.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var unknownDeleteTarget = await admin.DeleteAsync($"/api/admin-users/{unknownId}").ConfigureAwait(false))
        {
            Assert.That(unknownDeleteTarget.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        using (var normalizedGm = await admin.PostAsJsonAsync("/api/admin-users", new { loginName = "lowergm", password = AdminPassword, role = " operator ", allowCashShop = true }).ConfigureAwait(false))
        {
            Assert.That(normalizedGm.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var body = await normalizedGm.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
            Assert.That(body.GetProperty("displayRole").GetString(), Is.EqualTo("GM"));
            Assert.That(body.GetProperty("allowCashShop").GetBoolean(), Is.True);
            Assert.That(body.GetProperty("roles").EnumerateArray().Select(e => e.GetString()), Does.Contain(AdminRoles.Operator).And.Contain(AdminRoles.CashShop));
        }

        using (var normalizedAdmin = await admin.PostAsJsonAsync("/api/admin-users", new { loginName = "adminthree", password = AdminPassword, role = "Administrator", allowCashShop = true }).ConfigureAwait(false))
        {
            Assert.That(normalizedAdmin.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var body = await normalizedAdmin.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
            Assert.That(body.GetProperty("displayRole").GetString(), Is.EqualTo("Admin"));
            Assert.That(body.GetProperty("allowCashShop").GetBoolean(), Is.False);
            Assert.That(body.GetProperty("effectiveRoles").EnumerateArray().Select(e => e.GetString()), Does.Contain(AdminRoles.CashShop));
        }
    }

    /// <summary>Cookie-authenticated GMs can access cash shop routes only after being granted CashShop, and grants record the GM actor.</summary>
    [Test]
    public async Task CookieGmCashShopPermissionControlsCoinEndpointsAndRecordsGrantActorAsync()
    {
        await this.CreateUserAsync("rootadmin", "Administrator").ConfigureAwait(false);
        using var admin = this.CreateCookieClient();
        await this.LoginAsync(admin, "rootadmin").ConfigureAwait(false);

        Guid gmId;
        using (var created = await admin.PostAsJsonAsync("/api/admin-users", new { loginName = "cashgm", password = AdminPassword, role = "Operator", allowCashShop = false }).ConfigureAwait(false))
        {
            Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            gmId = (await created.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("id").GetGuid();
        }

        using var gmWithoutCashShop = this.CreateCookieClient();
        await this.LoginAsync(gmWithoutCashShop, "cashgm").ConfigureAwait(false);
        using (var forbiddenSummary = await gmWithoutCashShop.GetAsync("/api/accounts/tester/cash-shop").ConfigureAwait(false))
        {
            Assert.That(forbiddenSummary.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        using (var forbiddenGrant = await gmWithoutCashShop.PostAsJsonAsync("/api/accounts/tester/cash-shop/grants", new { coinType = "WCoinC", amount = 250, reason = "Event reward", reference = "gm-ref-1" }).ConfigureAwait(false))
        {
            Assert.That(forbiddenGrant.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        using (var promoted = await admin.PutAsJsonAsync($"/api/admin-users/{gmId}/role", new { role = "Operator", allowCashShop = true }).ConfigureAwait(false))
        {
            Assert.That(promoted.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using var gmWithCashShop = this.CreateCookieClient();
        await this.LoginAsync(gmWithCashShop, "cashgm").ConfigureAwait(false);
        using (var me = await gmWithCashShop.GetAsync("/api/auth/me").ConfigureAwait(false))
        {
            Assert.That(me.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var roles = (await me.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("effectiveRoles").EnumerateArray().Select(e => e.GetString());
            Assert.That(roles, Does.Contain(AdminRoles.CashShop));
        }

        using (var firstGrant = await gmWithCashShop.PostAsJsonAsync("/api/accounts/tester/cash-shop/grants", new { coinType = "WCoinC", amount = 250, reason = "Event reward", reference = "gm-ref-1" }).ConfigureAwait(false))
        {
            Assert.That(firstGrant.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        }

        using (var idempotentGrant = await gmWithCashShop.PostAsJsonAsync("/api/accounts/tester/cash-shop/grants", new { coinType = "WCoinC", amount = 250, reason = "Event reward", reference = "gm-ref-1" }).ConfigureAwait(false))
        {
            Assert.That(idempotentGrant.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using var summary = await gmWithCashShop.GetAsync("/api/accounts/tester/cash-shop").ConfigureAwait(false);
        Assert.That(summary.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var grants = (await summary.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("grants").EnumerateArray().ToArray();
        Assert.That(grants, Has.Length.EqualTo(1));
        Assert.That(grants[0].GetProperty("grantedBy").GetString(), Is.EqualTo("cashgm"));
        Assert.That(grants[0].GetProperty("amount").GetInt32(), Is.EqualTo(250));
    }

    /// <summary>Resetting an admin password rotates the credentials, disabling blocks login and re-enabling restores it.</summary>
    [Test]
    public async Task PasswordResetDisableAndReenableAdminUserAsync()
    {
        await this.CreateUserAsync("resetadmin", "Administrator").ConfigureAwait(false);
        var target = await this.CreateUserAsync("resettarget", "Operator").ConfigureAwait(false);
        using var admin = this.CreateCookieClient();
        await this.LoginAsync(admin, "resetadmin").ConfigureAwait(false);

        const string newPassword = "a-new-long-test-password";
        using (var oldPassClient = this.CreateCookieClient())
        {
            Assert.That(await this.TryLoginAsync(oldPassClient, "resettarget", AdminPassword).ConfigureAwait(false), Is.EqualTo("Succeeded"));
        }

        using (var reset = await admin.PutAsJsonAsync($"/api/admin-users/{target.Id}/password", new { password = newPassword }).ConfigureAwait(false))
        {
            Assert.That(reset.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using (var oldPassClient = this.CreateCookieClient())
        {
            Assert.That(await this.TryLoginAsync(oldPassClient, "resettarget", AdminPassword).ConfigureAwait(false), Is.EqualTo("Failed"));
        }

        using (var newPassClient = this.CreateCookieClient())
        {
            Assert.That(await this.TryLoginAsync(newPassClient, "resettarget", newPassword).ConfigureAwait(false), Is.EqualTo("Succeeded"));
        }

        using (var disable = await admin.PutAsJsonAsync($"/api/admin-users/{target.Id}/status", new { isDisabled = true }).ConfigureAwait(false))
        {
            Assert.That(disable.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using (var disabledClient = this.CreateCookieClient())
        {
            Assert.That(await this.TryLoginAsync(disabledClient, "resettarget", newPassword).ConfigureAwait(false), Is.EqualTo("Failed"));
        }

        using (var enable = await admin.PutAsJsonAsync($"/api/admin-users/{target.Id}/status", new { isDisabled = false }).ConfigureAwait(false))
        {
            Assert.That(enable.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using (var enabledClient = this.CreateCookieClient())
        {
            Assert.That(await this.TryLoginAsync(enabledClient, "resettarget", newPassword).ConfigureAwait(false), Is.EqualTo("Succeeded"));
        }

        using var auditResponse = await admin.GetAsync("/api/audit?offset=0&limit=100").ConfigureAwait(false);
        Assert.That(auditResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var auditItems = (await auditResponse.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("items").EnumerateArray().ToArray();
        var resetAudit = auditItems.Single(entry => entry.GetProperty("operation").GetString() == "admin_users_reset_password");
        Assert.That(resetAudit.GetProperty("principalName").GetString(), Is.EqualTo("resetadmin"));
        Assert.That(resetAudit.GetProperty("outcome").GetString(), Is.EqualTo("Succeeded"));
        Assert.That(resetAudit.GetProperty("argumentsJson").GetString(), Does.Not.Contain(newPassword));
    }

    /// <summary>Disabling or deleting an admin user immediately invalidates their active cookie session.</summary>
    [Test]
    public async Task DisablingOrDeletingAdminUserInvalidatesActiveCookieSessionAsync()
    {
        await this.CreateUserAsync("sessionadmin", "Administrator").ConfigureAwait(false);
        var gmToDisable = await this.CreateUserAsync("gmdisablelive", "Operator").ConfigureAwait(false);
        var gmToDelete = await this.CreateUserAsync("gmdeletelive", "Operator").ConfigureAwait(false);

        using var admin = this.CreateCookieClient();
        await this.LoginAsync(admin, "sessionadmin").ConfigureAwait(false);

        using var disabledGmSession = this.CreateCookieClient();
        await this.LoginAsync(disabledGmSession, "gmdisablelive").ConfigureAwait(false);
        using (var activeMe = await disabledGmSession.GetAsync("/api/auth/me").ConfigureAwait(false))
        {
            Assert.That(activeMe.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using (var disableResponse = await admin.PutAsJsonAsync($"/api/admin-users/{gmToDisable.Id}/status", new { isDisabled = true }).ConfigureAwait(false))
        {
            Assert.That(disableResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using (var disabledMe = await disabledGmSession.GetAsync("/api/auth/me").ConfigureAwait(false))
        {
            Assert.That(disabledMe.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        }

        using (var disabledWrite = await disabledGmSession.PostAsJsonAsync("/api/accounts", new { loginName = "rogueacc", password = "secret-password" }).ConfigureAwait(false))
        {
            Assert.That(disabledWrite.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        }

        using var deletedGmSession = this.CreateCookieClient();
        await this.LoginAsync(deletedGmSession, "gmdeletelive").ConfigureAwait(false);
        using (var deleteResponse = await admin.DeleteAsync($"/api/admin-users/{gmToDelete.Id}").ConfigureAwait(false))
        {
            Assert.That(deleteResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using var deletedMe = await deletedGmSession.GetAsync("/api/auth/me").ConfigureAwait(false);
        Assert.That(deletedMe.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    /// <summary>Role demotion and password resets rotate the security stamp and invalidate existing cookie sessions.</summary>
    [Test]
    public async Task RoleChangeAndPasswordResetInvalidateActiveCookieSessionAsync()
    {
        await this.CreateUserAsync("stampadmin", "Administrator").ConfigureAwait(false);
        var cashShopGm = await this.CreateUserAsync("demotelivegm", "Operator,CashShop").ConfigureAwait(false);
        var resetGm = await this.CreateUserAsync("resetlivegm", "Operator").ConfigureAwait(false);

        using var admin = this.CreateCookieClient();
        await this.LoginAsync(admin, "stampadmin").ConfigureAwait(false);

        using var demotedSession = this.CreateCookieClient();
        await this.LoginAsync(demotedSession, "demotelivegm").ConfigureAwait(false);
        using (var beforeDemote = await demotedSession.GetAsync("/api/accounts/tester/cash-shop").ConfigureAwait(false))
        {
            Assert.That(beforeDemote.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using (var demote = await admin.PutAsJsonAsync($"/api/admin-users/{cashShopGm.Id}/role", new { role = "Viewer", allowCashShop = false }).ConfigureAwait(false))
        {
            Assert.That(demote.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using (var staleCashShop = await demotedSession.GetAsync("/api/accounts/tester/cash-shop").ConfigureAwait(false))
        {
            Assert.That(staleCashShop.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized).Or.EqualTo(HttpStatusCode.Forbidden));
        }

        using var resetSession = this.CreateCookieClient();
        await this.LoginAsync(resetSession, "resetlivegm").ConfigureAwait(false);
        using (var resetResponse = await admin.PutAsJsonAsync($"/api/admin-users/{resetGm.Id}/password", new { password = "a-rotated-long-test-password" }).ConfigureAwait(false))
        {
            Assert.That(resetResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using var afterResetMe = await resetSession.GetAsync("/api/auth/me").ConfigureAwait(false);
        Assert.That(afterResetMe.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    /// <summary>A cookie-authenticated Support (Viewer) user can read all viewer endpoints and is forbidden from all mutations and privileged views.</summary>
    [Test]
    public async Task SupportCookieCanReadViewerRoutesAndIsForbiddenFromAllMutationsAsync()
    {
        await this.CreateUserAsync("supportcookie", "Viewer").ConfigureAwait(false);
        using var support = this.CreateCookieClient();
        await this.LoginAsync(support, "supportcookie").ConfigureAwait(false);

        foreach (var readableUrl in new[]
        {
            "/api/accounts",
            "/api/accounts/tester",
            "/api/characters/Hero",
            "/api/players/online",
            "/api/servers/overview",
            "/api/servers/statistics",
            "/api/guilds",
            "/api/guilds/Knights",
            "/api/catalog/maps",
            "/api/catalog/classes",
            "/api/catalog/items",
        })
        {
            using var ok = await support.GetAsync(readableUrl).ConfigureAwait(false);
            Assert.That(ok.StatusCode, Is.EqualTo(HttpStatusCode.OK), readableUrl);
        }

        using (var createAcc = await support.PostAsJsonAsync("/api/accounts", new { loginName = "supacc", password = "secret-password" }).ConfigureAwait(false))
        {
            Assert.That(createAcc.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        using (var patchChar = await support.PatchAsJsonAsync("/api/characters/Hero", new { money = 10 }).ConfigureAwait(false))
        {
            Assert.That(patchChar.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        using (var addItem = await support.PostAsJsonAsync("/api/characters/Hero/items", new { group = 0, number = 1 }).ConfigureAwait(false))
        {
            Assert.That(addItem.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        using (var kick = await support.PostAsync("/api/players/tester/disconnect", null).ConfigureAwait(false))
        {
            Assert.That(kick.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        using (var ban = await support.PostAsJsonAsync("/api/players/Hero/ban", new { reason = "No access" }).ConfigureAwait(false))
        {
            Assert.That(ban.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        using (var msg = await support.PostAsJsonAsync("/api/servers/message", new { message = "Hello", messageType = "GoldenCenter" }).ConfigureAwait(false))
        {
            Assert.That(msg.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        using (var start = await support.PostAsync("/api/servers/GameServer/4/start", null).ConfigureAwait(false))
        {
            Assert.That(start.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        using (var stop = await support.PostAsync("/api/servers/GameServer/4/stop", null).ConfigureAwait(false))
        {
            Assert.That(stop.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        using (var cashShop = await support.GetAsync("/api/accounts/tester/cash-shop").ConfigureAwait(false))
        {
            Assert.That(cashShop.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        using (var grantCoins = await support.PostAsJsonAsync("/api/accounts/tester/cash-shop/grants", new { coinType = "WCoinC", amount = 100, reason = "No access", reference = "sup-ref" }).ConfigureAwait(false))
        {
            Assert.That(grantCoins.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        using var audit = await support.GetAsync("/api/audit").ConfigureAwait(false);
        Assert.That(audit.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    private async ValueTask<string?> TryLoginAsync(HttpClient client, string loginName, string password)
    {
        using var login = await client.PostAsJsonAsync("/api/auth/login", new { loginName, password }).ConfigureAwait(false);
        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return (await login.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("status").GetString();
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

    private async ValueTask SetDisabledAsync(string loginName, bool isDisabled)
    {
        using var scope = this._host.App.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AdminUser>>();
        var user = await userManager.FindByNameAsync(loginName).ConfigureAwait(false);
        Assert.That(user, Is.Not.Null);
        user!.IsDisabled = isDisabled;
        var result = await userManager.UpdateAsync(user).ConfigureAwait(false);
        Assert.That(result.Succeeded, Is.True, string.Join(" ", result.Errors.Select(e => e.Description)));
    }
}
