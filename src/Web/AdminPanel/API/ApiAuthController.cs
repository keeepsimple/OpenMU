// <copyright file="ApiAuthController.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.Security.Claims;
using System.Threading;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Web.AdminPanel.Auth;

/// <summary>Cookie session login endpoints for the GM tool REST API.</summary>
[ApiController]
[Route("api/auth")]
public sealed class ApiAuthController : ControllerBase
{
    private readonly UserManager<AdminUser> _userManager;
    private readonly AdminUserStore _userStore;
    private readonly ApiTwoFactorChallengeStore _challenges;
    private readonly ILogger<ApiAuthController> _logger;

    /// <summary>Initializes a new instance of the <see cref="ApiAuthController"/> class.</summary>
    /// <param name="userManager">The Identity user manager.</param>
    /// <param name="userStore">The admin user store used for atomic authenticator time steps.</param>
    /// <param name="challenges">The pending two-factor challenge store.</param>
    /// <param name="logger">The logger.</param>
    public ApiAuthController(
        UserManager<AdminUser> userManager,
        AdminUserStore userStore,
        ApiTwoFactorChallengeStore challenges,
        ILogger<ApiAuthController> logger)
    {
        this._userManager = userManager;
        this._userStore = userStore;
        this._challenges = challenges;
        this._logger = logger;
    }

    /// <summary>Checks the login name and password and sets the session cookie, or starts a second-factor challenge.</summary>
    /// <param name="request">The login data.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The login status, challenge token or authenticated user.</returns>
    [HttpPost("login")]
    [AllowAnonymous]
    public async ValueTask<ActionResult<ApiAuthResponse>> LoginAsync([FromBody] ApiLoginRequest request, CancellationToken cancellationToken)
    {
        var user = await this._userManager.FindByNameAsync(request.LoginName).ConfigureAwait(false);
        if (user is null || user.IsDisabled)
        {
            this._logger.LogWarning("Failed GM tool login attempt for unknown or disabled user '{LoginName}'.", request.LoginName);
            return this.Ok(new ApiAuthResponse { Status = "Failed" });
        }

        if (await this._userManager.IsLockedOutAsync(user).ConfigureAwait(false))
        {
            return this.Ok(new ApiAuthResponse { Status = "LockedOut" });
        }

        if (!await this._userManager.CheckPasswordAsync(user, request.Password).ConfigureAwait(false))
        {
            await this._userManager.AccessFailedAsync(user).ConfigureAwait(false);
            this._logger.LogWarning("Failed GM tool login attempt for user '{LoginName}' (wrong password).", user.LoginName);
            return this.Ok(new ApiAuthResponse { Status = await this._userManager.IsLockedOutAsync(user).ConfigureAwait(false) ? "LockedOut" : "Failed" });
        }

        if (user.IsTwoFactorEnabled)
        {
            var token = this._challenges.Issue(user.Id, request.RememberMe);
            return this.Ok(new ApiAuthResponse { Status = "TwoFactorRequired", TwoFactorToken = token });
        }

        await this.CompleteSignInAsync(user, usedSecondFactor: false, request.RememberMe).ConfigureAwait(false);
        return this.Ok(new ApiAuthResponse { Status = "Succeeded", User = ToUser(user) });
    }

    /// <summary>Completes a login challenge with an authenticator or recovery code and sets the session cookie.</summary>
    /// <param name="request">The challenge token and second-factor code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The login status and authenticated user.</returns>
    [HttpPost("login/2fa")]
    [AllowAnonymous]
    public async ValueTask<ActionResult<ApiAuthResponse>> LoginTwoFactorAsync([FromBody] ApiTwoFactorRequest request, CancellationToken cancellationToken)
    {
        if (!this._challenges.TryGet(request.TwoFactorToken, out var userId, out var isPersistent))
        {
            return this.Ok(new ApiAuthResponse { Status = "Failed" });
        }

        var user = await this._userManager.FindByIdAsync(userId.ToString()).ConfigureAwait(false);
        if (user is null || user.IsDisabled)
        {
            this._challenges.Remove(request.TwoFactorToken);
            return this.Ok(new ApiAuthResponse { Status = "Failed" });
        }

        if (await this._userManager.IsLockedOutAsync(user).ConfigureAwait(false))
        {
            return this.Ok(new ApiAuthResponse { Status = "LockedOut" });
        }

        var code = request.Code.Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);
        bool isValid;
        if (request.IsRecoveryCode)
        {
            var result = await this._userManager.RedeemTwoFactorRecoveryCodeAsync(user, code).ConfigureAwait(false);
            isValid = result.Succeeded;
        }
        else
        {
            isValid = await this._userManager
                .VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, code)
                .ConfigureAwait(false)
                && await this.TryConsumeTimeStepAsync(user, code).ConfigureAwait(false);
        }

        if (!isValid)
        {
            await this._userManager.AccessFailedAsync(user).ConfigureAwait(false);
            this._logger.LogWarning("Failed second factor for GM tool user '{LoginName}'.", user.LoginName);
            return this.Ok(new ApiAuthResponse { Status = await this._userManager.IsLockedOutAsync(user).ConfigureAwait(false) ? "LockedOut" : "Failed" });
        }

        this._challenges.Remove(request.TwoFactorToken);
        await this.CompleteSignInAsync(user, usedSecondFactor: true, isPersistent).ConfigureAwait(false);
        return this.Ok(new ApiAuthResponse { Status = "Succeeded", User = ToUser(user) });
    }

    /// <summary>Signs the caller out and removes the session cookie.</summary>
    /// <returns>No content.</returns>
    [HttpPost("logout")]
    [AllowAnonymous]
    public async ValueTask<IActionResult> LogoutAsync()
    {
        await this.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme).ConfigureAwait(false);
        return this.NoContent();
    }

    /// <summary>Returns the currently authenticated GM tool identity.</summary>
    /// <returns>The login name, roles and display role.</returns>
    [HttpGet("me")]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Policy = AdminPolicies.AuthenticatedViewer)]
    public ActionResult<ApiAuthUser> Me()
    {
        var principal = this.User;
        var roles = principal.FindAll(ClaimTypes.Role)
            .Select(claim => claim.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return this.Ok(new ApiAuthUser
        {
            LoginName = principal.Identity?.Name ?? string.Empty,
            Roles = roles,
            EffectiveRoles = roles,
            DisplayRole = GetDisplayRole(roles),
        });
    }

    private static ApiAuthUser ToUser(AdminUser user)
    {
        var roles = (user.Roles ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var effectiveRoles = roles
            .SelectMany(AdminRoles.GetEffectiveRoles)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return new ApiAuthUser
        {
            LoginName = user.LoginName,
            Roles = roles,
            EffectiveRoles = effectiveRoles,
            DisplayRole = GetDisplayRole(effectiveRoles),
        };
    }

    private static string GetDisplayRole(IEnumerable<string> roles)
    {
        var list = roles.ToArray();
        if (list.Contains(AdminRoles.Administrator, StringComparer.OrdinalIgnoreCase))
        {
            return "Admin";
        }

        return list.Contains(AdminRoles.Operator, StringComparer.OrdinalIgnoreCase) ? "GM" : "Support";
    }

    private async ValueTask<bool> TryConsumeTimeStepAsync(AdminUser user, string code)
    {
        var key = await this._userManager.GetAuthenticatorKeyAsync(user).ConfigureAwait(false);
        var codeStep = key is null ? null : AuthenticatorTimeStep.FindStep(key, code, AuthenticatorTimeStep.GetStep(DateTimeOffset.UtcNow));
        if (codeStep is not { } step || !await this._userStore.TryAdvanceTotpStepAsync(user, step, default).ConfigureAwait(false))
        {
            this._logger.LogWarning("Rejected a replayed authenticator code of GM tool user '{LoginName}'.", user.LoginName);
            return false;
        }

        return true;
    }

    private async ValueTask CompleteSignInAsync(AdminUser user, bool usedSecondFactor, bool isPersistent)
    {
        await this._userManager.ResetAccessFailedCountAsync(user).ConfigureAwait(false);
        user.LastLoginAt = DateTime.UtcNow;
        await this._userManager.UpdateAsync(user).ConfigureAwait(false);
        var claims = AdminLoginService.CreateClaims(user, usedSecondFactor);
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme, ClaimTypes.Name, ClaimTypes.Role);
        var properties = new AuthenticationProperties { IsPersistent = isPersistent };
        await this.HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity), properties).ConfigureAwait(false);
        this._logger.LogInformation("GM tool user '{LoginName}' logged in (second factor: {UsedSecondFactor}).", user.LoginName, usedSecondFactor);
    }
}
