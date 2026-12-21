// <copyright file="AdminUserOperations.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations;

using System.Text.Json.Nodes;
using System.Threading;
using Microsoft.AspNetCore.Identity;
using MUnique.OpenMU.Persistence.AdminAuth;

/// <summary>Manages the admin panel users (Admin, GM and Support) for the GM tool REST API.</summary>
/// <param name="userManager">The Identity user manager.</param>
/// <param name="repository">The admin user repository.</param>
/// <param name="executor">The authorization and audit service.</param>
public sealed class AdminUserOperations(
    UserManager<AdminUser> userManager,
    IAdminUserRepository repository,
    AdminOperationExecutor executor)
{
    /// <summary>Lists all admin panel users with their effective roles.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The bounded user list.</returns>
    [AdminOperation(AdminRole.Administrator)]
    [NotExposedToAgents("GM tool REST API only; the admin panel manages users interactively.")]
    public async ValueTask<JsonObject> ListAsync(CancellationToken cancellationToken)
    {
        await executor.RequireAsync(AdminRoles.Administrator, cancellationToken).ConfigureAwait(false);
        var users = await repository.GetAllAsync(cancellationToken).ConfigureAwait(false);
        return AdminReadResult.Page(users.OrderBy(u => u.LoginName, StringComparer.OrdinalIgnoreCase).Take(AdminReadResult.MaximumRows).Select(ToView), users.Count, 0, AdminReadResult.MaximumRows);
    }

    /// <summary>Creates a new admin panel user.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="password">The initial password, which is never audited.</param>
    /// <param name="role">The role name: Viewer, Operator or Administrator.</param>
    /// <param name="allowCashShop">Whether a GM additionally receives the cash shop role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The created user.</returns>
    [AdminOperation(AdminRole.Administrator, ReadOnly = false)]
    [NotExposedToAgents("GM tool REST API only; the admin panel manages users interactively.")]
    public ValueTask<JsonObject> CreateAsync(string loginName, string password, string role, bool allowCashShop, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.Administrator,
            "admin_users_create",
            new { loginName, role, allowCashShop },
            async _ =>
            {
                var normalizedRole = NormalizeRoles(role, allowCashShop);
                var user = new AdminUser
                {
                    Id = Guid.NewGuid(),
                    LoginName = loginName.Trim(),
                    Roles = normalizedRole,
                };
                var result = await userManager.CreateAsync(user, password).ConfigureAwait(false);
                if (!result.Succeeded)
                {
                    throw new AdminOperationException(string.Join(" ", result.Errors.Select(e => e.Description)), AdminOperationErrorKind.InvalidInput);
                }

                return AdminReadResult.From(ToView(user));
            },
            cancellationToken);

    /// <summary>Changes the role and optional cash shop permission of an admin panel user.</summary>
    /// <param name="id">The user identifier.</param>
    /// <param name="role">The role name: Viewer, Operator or Administrator.</param>
    /// <param name="allowCashShop">Whether a GM additionally receives the cash shop role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated user.</returns>
    [AdminOperation(AdminRole.Administrator, ReadOnly = false)]
    [NotExposedToAgents("GM tool REST API only; the admin panel manages users interactively.")]
    public ValueTask<JsonObject> UpdateRoleAsync(Guid id, string role, bool allowCashShop, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.Administrator,
            "admin_users_set_role",
            new { id, role, allowCashShop },
            async _ =>
            {
                var normalizedRoles = NormalizeRoles(role, allowCashShop);
                var user = await this.GetRequiredUserAsync(id, cancellationToken).ConfigureAwait(false);
                if (IsAdministrator(user) && !IsAdministratorRole(normalizedRoles) && !user.IsDisabled)
                {
                    var users = await repository.GetAllAsync(cancellationToken).ConfigureAwait(false);
                    if (users.Count(u => IsAdministrator(u) && !u.IsDisabled) <= 1)
                    {
                        throw new AdminOperationException("The last active administrator can't be demoted.", AdminOperationErrorKind.InvalidInput);
                    }
                }

                user.Roles = normalizedRoles;
                await this.UpdateSecurityStampAsync(user).ConfigureAwait(false);
                return AdminReadResult.From(ToView(user));
            },
            cancellationToken);

    /// <summary>Locks or unlocks an admin panel user.</summary>
    /// <param name="id">The user identifier.</param>
    /// <param name="isDisabled">Whether the user should be disabled.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated user.</returns>
    [AdminOperation(AdminRole.Administrator, ReadOnly = false)]
    [NotExposedToAgents("GM tool REST API only; the admin panel manages users interactively.")]
    public ValueTask<JsonObject> SetStatusAsync(Guid id, bool isDisabled, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.Administrator,
            "admin_users_set_status",
            new { id, isDisabled },
            async actor =>
            {
                var user = await this.GetRequiredUserAsync(id, cancellationToken).ConfigureAwait(false);
                if (isDisabled && string.Equals(actor.Name, user.LoginName, StringComparison.OrdinalIgnoreCase))
                {
                    throw new AdminOperationException("You can't disable your own account.", AdminOperationErrorKind.InvalidInput);
                }

                if (isDisabled && IsAdministrator(user))
                {
                    var users = await repository.GetAllAsync(cancellationToken).ConfigureAwait(false);
                    if (users.Count(u => IsAdministrator(u) && !u.IsDisabled) <= 1)
                    {
                        throw new AdminOperationException("The last active administrator can't be disabled.", AdminOperationErrorKind.InvalidInput);
                    }
                }

                user.IsDisabled = isDisabled;
                await this.UpdateSecurityStampAsync(user).ConfigureAwait(false);
                return AdminReadResult.From(ToView(user));
            },
            cancellationToken);

    /// <summary>Sets a new password for an admin panel user, invalidating existing sessions.</summary>
    /// <param name="id">The user identifier.</param>
    /// <param name="password">The new password, which is never audited.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated user.</returns>
    [AdminOperation(AdminRole.Administrator, ReadOnly = false)]
    [NotExposedToAgents("GM tool REST API only; the admin panel manages users interactively.")]
    public ValueTask<JsonObject> ResetPasswordAsync(Guid id, string password, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.Administrator,
            "admin_users_reset_password",
            new { id },
            async _ =>
            {
                var user = await this.GetRequiredUserAsync(id, cancellationToken).ConfigureAwait(false);
                var token = await userManager.GeneratePasswordResetTokenAsync(user).ConfigureAwait(false);
                var result = await userManager.ResetPasswordAsync(user, token, password).ConfigureAwait(false);
                if (!result.Succeeded)
                {
                    throw new AdminOperationException(string.Join(" ", result.Errors.Select(e => e.Description)), AdminOperationErrorKind.InvalidInput);
                }

                return AdminReadResult.From(ToView(user));
            },
            cancellationToken);

    /// <summary>Deletes an admin panel user, refusing self deletion and the last administrator.</summary>
    /// <param name="id">The user identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A confirmation without credentials.</returns>
    [AdminOperation(AdminRole.Administrator, ReadOnly = false)]
    [NotExposedToAgents("GM tool REST API only; the admin panel manages users interactively.")]
    public ValueTask<JsonObject> DeleteAsync(Guid id, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.Administrator,
            "admin_users_delete",
            new { id },
            async actor =>
            {
                var user = await this.GetRequiredUserAsync(id, cancellationToken).ConfigureAwait(false);
                if (string.Equals(actor.Name, user.LoginName, StringComparison.OrdinalIgnoreCase))
                {
                    throw new AdminOperationException("You can't delete your own account.", AdminOperationErrorKind.InvalidInput);
                }

                if (IsAdministrator(user))
                {
                    var users = await repository.GetAllAsync(cancellationToken).ConfigureAwait(false);
                    if (users.Count(IsAdministrator) <= 1
                        || (!user.IsDisabled && users.Count(u => IsAdministrator(u) && !u.IsDisabled) <= 1))
                    {
                        throw new AdminOperationException("The last active administrator can't be deleted.", AdminOperationErrorKind.InvalidInput);
                    }
                }

                var result = await userManager.DeleteAsync(user).ConfigureAwait(false);
                if (!result.Succeeded)
                {
                    throw new AdminOperationException(string.Join(" ", result.Errors.Select(e => e.Description)), AdminOperationErrorKind.InvalidInput);
                }

                return AdminReadResult.From(new { id, deleted = true });
            },
            cancellationToken);

    private static bool IsAdministrator(AdminUser user)
        => IsAdministratorRole(user.Roles);

    private static bool IsAdministratorRole(string? roles)
        => (roles ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Contains(AdminRole.Administrator.ToString(), StringComparer.OrdinalIgnoreCase);

    private static string NormalizeRoles(string role, bool allowCashShop)
    {
        if (!Enum.TryParse<AdminRole>(role?.Trim(), ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
        {
            throw new AdminOperationException("The role must be Viewer, Operator or Administrator.", AdminOperationErrorKind.InvalidInput);
        }

        if (parsed == AdminRole.Administrator)
        {
            return AdminRoles.Administrator;
        }

        if (allowCashShop)
        {
            if (parsed != AdminRole.Operator)
            {
                throw new AdminOperationException("Cash shop access is only available for the GM (Operator) role; administrators have it implicitly.", AdminOperationErrorKind.InvalidInput);
            }

            return AdminRoles.Operator + "," + AdminRoles.CashShop;
        }

        return parsed.ToString();
    }

    private static object ToView(AdminUser user)
    {
        var assignedRoles = (user.Roles ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var effectiveRoles = assignedRoles
            .SelectMany(AdminRoles.GetEffectiveRoles)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var displayRole = effectiveRoles.Contains(AdminRoles.Administrator, StringComparer.OrdinalIgnoreCase)
            ? "Admin"
            : effectiveRoles.Contains(AdminRoles.Operator, StringComparer.OrdinalIgnoreCase) ? "GM" : "Support";
        return new
        {
            id = user.Id,
            loginName = user.LoginName,
            roles = assignedRoles,
            effectiveRoles,
            displayRole,
            allowCashShop = assignedRoles.Contains(AdminRoles.CashShop, StringComparer.OrdinalIgnoreCase),
            isDisabled = user.IsDisabled,
            isTwoFactorEnabled = user.IsTwoFactorEnabled,
            createdAt = user.CreatedAt,
            lastLoginAt = user.LastLoginAt,
        };
    }

    private async ValueTask UpdateSecurityStampAsync(AdminUser user)
    {
        var result = await userManager.UpdateSecurityStampAsync(user).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            throw new AdminOperationException(string.Join(" ", result.Errors.Select(e => e.Description)), AdminOperationErrorKind.InvalidInput);
        }
    }

    private async ValueTask<AdminUser> GetRequiredUserAsync(Guid id, CancellationToken cancellationToken)
    {
        return await userManager.FindByIdAsync(id.ToString()).ConfigureAwait(false)
            ?? throw new AdminOperationException("Admin user not found.", AdminOperationErrorKind.InvalidInput);
    }
}
