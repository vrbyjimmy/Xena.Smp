// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xena.Smp.Audit;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Security;
using Xena.Smp.Server.Rest;

namespace Xena.Smp.Server.Administration;

/// <summary>
/// The logins of the administration with the users of ASP.NET Core Identity: the password, then the two-factor code or a
/// recovery code when the user has set that up. It takes the place of <c>SignInManager</c>, which tells apart unknown,
/// locked and disabled users before it has checked the password, and does not know the role a login needs.
/// </summary>
public sealed partial class SmpLoginService(
    UserManager<SmpUser> users,
    SmpUserGroups userGroups,
    ISmpAuditor auditor,
    TimeProvider time,
    IOptions<SmpServerOptions> options,
    ILogger<SmpLoginService> logger)
{
    private const string AuditLogin = "login";

    private const string AuditConfirmPassword = "confirm-password";

    private static readonly SmpUser DummyUser = new() { UserName = "-" };

    private static readonly Lazy<string> DummyHash = new(() => new SmpPasswordHasher().HashPassword(DummyUser, Guid.NewGuid().ToString()));

    /// <summary>
    /// A failed login takes at least this long: the time must not tell which users exist, and failures of existing users
    /// are saved.
    /// </summary>
    private static readonly TimeSpan MinFailedLoginTime = TimeSpan.FromMilliseconds(500);

    /// <summary>Logs in by the password. Returns the user, or <c>null</c> when the two-factor code is asked for next.</summary>
    /// <exception cref="SmpAdminException">The login failed (401), or the user may not log in to the administration (403).</exception>
    public async Task<SmpUser?> LoginAsync(HttpContext context, string userName, string password)
    {
        var start = Stopwatch.GetTimestamp();
        try
        {
            return await CheckLoginAsync(context, userName, password);
        }
        catch (SmpAdminException ex) when (ex.Status == StatusCodes.Status401Unauthorized)
        {
            if (MinFailedLoginTime - Stopwatch.GetElapsedTime(start) is { Ticks: > 0 } rest)
            {
                await Task.Delay(rest, context.RequestAborted);
            }

            throw;
        }
    }

    private async Task<SmpUser?> CheckLoginAsync(HttpContext context, string userName, string password)
    {
        var user = await users.FindByNameAsync(userName);
        if (user is null)
        {
            // as long as the check of a password, so that the time does not tell which users exist
            VerifyNothing(password);
            await auditor.AuditAsync(AuditActionType.Execute, false, AuditLogin, "no-such-loginname");
            throw Failed(userName, "The user does not exist");
        }

        if (await users.IsLockedOutAsync(user))
        {
            VerifyNothing(password);
            throw await FailedAsync(user, "user-is-locked-out", "The user is locked out after too many failed logins");
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            throw await FailedAsync(user, "invalid-password", "The password is wrong");
        }

        // other attempts at the same time may have locked the user out: then the right password is no use either
        var stamp = user.SecurityStamp;
        user = await users.FindByIdAsync(user.Id);
        if (user is null || await users.IsLockedOutAsync(user))
        {
            throw user is null ? Failed(userName, "The user does not exist") : await FailedAsync(user, "user-is-locked-out", "The user is locked out after too many failed logins");
        }

        // the password may have been replaced meanwhile. From here on the login stands for the user as read now: each
        // later change of the password makes its stamp outdated.
        if (user.SecurityStamp != stamp && !await users.CheckPasswordAsync(user, password))
        {
            throw await FailedAsync(user, "invalid-password", "The password was changed during the login");
        }

        var roleIds = await CheckAllowedAsync(user);
        if (options.Value.Administration.TwoFactorEnabled && await users.GetTwoFactorEnabledAsync(user))
        {
            // failed logins stay counted until the code is right too: else who knows the password could try codes for ever
            await context.SignOutAsync(IdentityConstants.ApplicationScheme);
            await SmpLoginCookies.SignInForTwoFactorAsync(context, user);
            return null;
        }

        return await CompleteAsync(context, user, roleIds);
    }

    /// <summary>Completes a login by the code of the authenticator app or by a recovery code, which is then used up.</summary>
    /// <exception cref="SmpAdminException">The login failed (401), or the user may not log in to the administration any more (403).</exception>
    public async Task<SmpUser> LoginTwoFactorAsync(HttpContext context, string code)
    {
        if (await SmpLoginCookies.GetTwoFactorUserAsync(context, users) is not { } user)
        {
            throw new SmpAdminException(StatusCodes.Status401Unauthorized, "LoginExpired", "The login took too long. Start again with the password.");
        }

        if (await users.IsLockedOutAsync(user))
        {
            await context.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
            throw await FailedAsync(user, "user-is-locked-out", "The user is locked out after too many failed logins");
        }

        code = string.Concat(code.Where(c => !char.IsWhiteSpace(c)));
        var isValid = code.Length == 6 && code.All(char.IsAsciiDigit)
            ? await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, code)
            : (await users.RedeemTwoFactorRecoveryCodeAsync(user, code)).Succeeded;
        if (!isValid)
        {
            await users.AccessFailedAsync(user);
            await auditor.AuditAsync(AuditActionType.Execute, false, AuditLogin, user.Id, "invalid-second-factor");
            LogFailed(SmpPublicApiMiddleware.LogEscape(user.UserName), "The two-factor code is wrong");
            throw new SmpAdminException(StatusCodes.Status401Unauthorized, "InvalidCode", "The code is wrong or was used before. Try again with a new one.");
        }

        var stamp = user.SecurityStamp;
        user = await users.FindByIdAsync(user.Id);
        if (user is not null && user.SecurityStamp != stamp)
        {
            throw Failed(user.UserName, "The password or the two-factor login was changed during the login");
        }

        if (user is null || await users.IsLockedOutAsync(user))
        {
            throw user is null ? Failed(string.Empty, "The user does not exist") : await FailedAsync(user, "user-is-locked-out", "The user is locked out after too many failed logins");
        }

        var roleIds = await CheckAllowedAsync(user);
        await context.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
        return await CompleteAsync(context, user, roleIds);
    }

    /// <summary>
    /// Ends all logins of the user, in other browsers too: the server keeps no list of them, and a copy of the cookie
    /// must not go on working.
    /// </summary>
    public async Task LogoutAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // first: this browser is logged out whatever happens then
        await context.SignOutAsync(IdentityConstants.ApplicationScheme);
        await context.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
        if (context.User.FindFirstValue(ClaimTypes.NameIdentifier) is { } id)
        {
            await EndLoginsAsync(id);
            await auditor.AuditAsync(AuditActionType.Execute, true, "logout", id);
        }

        context.User = new ClaimsPrincipal();
    }

    /// <summary>
    /// Checks the password of the logged-in user before a change of its login: who only has its browser can not take the
    /// user over. Failures count as failed logins.
    /// </summary>
    /// <exception cref="SmpAdminException">The password is wrong, or the user is locked out (400).</exception>
    public async Task<SmpUser> ConfirmPasswordAsync(HttpContext context, string password)
    {
        var user = await GetCurrentUserAsync(context);
        if (await users.IsLockedOutAsync(user))
        {
            throw await LockedOutAsync(user);
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            await auditor.AuditAsync(AuditActionType.Execute, false, AuditConfirmPassword, user.Id, "invalid-password");
            LogFailed(SmpPublicApiMiddleware.LogEscape(user.UserName), "The current password is wrong");
            throw new SmpAdminException(StatusCodes.Status400BadRequest, nameof(IdentityErrorDescriber.PasswordMismatch), "The current password is wrong");
        }

        // as in a login: other attempts at the same time may have locked the user out
        var stamp = user.SecurityStamp;
        user = await GetCurrentUserAsync(context);
        if (user.SecurityStamp != stamp)
        {
            throw NotLoggedIn();
        }

        if (await users.IsLockedOutAsync(user))
        {
            throw await LockedOutAsync(user);
        }

        await users.ResetAccessFailedCountAsync(user);
        return user;
    }

    /// <summary>The logged-in user.</summary>
    public async Task<SmpUser> GetCurrentUserAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return await users.FindByIdAsync(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!)
            ?? throw NotLoggedIn();
    }

    /// <summary>
    /// Keeps the browser logged in after a change of the user that ended all its logins. It takes the user as it was
    /// saved: another change since then ends this login too.
    /// </summary>
    public async Task RenewAsync(HttpContext context, SmpUser user)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(user);
        await SmpLoginCookies.RenewAsync(context, user, await userGroups.GetRoleIdsAsync(user.Id, context.RequestAborted));
    }

    private static SmpAdminException NotLoggedIn() => new(StatusCodes.Status401Unauthorized, "NotLoggedIn", "Log in first");

    private async Task<SmpAdminException> LockedOutAsync(SmpUser user)
    {
        await auditor.AuditAsync(AuditActionType.Execute, false, AuditConfirmPassword, user.Id, "user-is-locked-out");
        return new(StatusCodes.Status400BadRequest, "LockedOut", "Too many wrong passwords. Wait a few minutes and try again.");
    }

    private async Task EndLoginsAsync(string userId)
    {
        IdentityResult result;
        var attempt = 0;
        do
        {
            // read again when the user was changed at the same time
            if (await users.FindByIdAsync(userId) is not { } user)
            {
                return;
            }

            result = await users.UpdateSecurityStampAsync(user);
        }
        while (!result.Succeeded && ++attempt < 5);

        SmpAdminException.ThrowIfFailed(result);
    }

    private static void VerifyNothing(string password) => new SmpPasswordHasher().VerifyHashedPassword(DummyUser, DummyHash.Value, password);

    // the password was right: the user may know why
    private async Task<IReadOnlySet<string>> CheckAllowedAsync(SmpUser user)
    {
        var roleIds = await userGroups.GetRoleIdsAsync(user.Id);
        if (SmpLoginCookies.IsAllowed(user, roleIds))
        {
            return roleIds;
        }

        var (reason, message) = user.Disabled ? ("user-is-disabled", "The user is disabled") : ("user-is-missing-required-roles", "The user has no access to the administration");
        await auditor.AuditAsync(AuditActionType.Execute, false, AuditLogin, user.Id, reason);
        LogFailed(SmpPublicApiMiddleware.LogEscape(user.UserName), message);
        throw new SmpAdminException(StatusCodes.Status403Forbidden, user.Disabled ? "UserDisabled" : "NoAccess", message);
    }

    private async Task<SmpUser> CompleteAsync(HttpContext context, SmpUser? user, IReadOnlySet<string> roleIds)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            user!.FailedLogins = 0;
            user.LastLoginDateTime = time.GetUtcNow();
            user.LoginCount = (user.LoginCount ?? 0) + 1;
            if ((await users.UpdateAsync(user)).Succeeded)
            {
                break;
            }

            // changed at the same time, e.g. by another login; the statistics are not worth refusing this one
            var stamp = user.SecurityStamp;
            user = await users.FindByIdAsync(user.Id);
            if (user is null || user.SecurityStamp != stamp)
            {
                // what was checked before no longer holds
                throw Failed(string.Empty, "The password or the two-factor login was changed during the login");
            }

            if (await users.IsLockedOutAsync(user))
            {
                throw await FailedAsync(user, "user-is-locked-out", "The user is locked out after too many failed logins");
            }

            roleIds = await CheckAllowedAsync(user);
        }

        await SmpLoginCookies.SignInAsync(context, user!, roleIds, time.GetUtcNow());
        await auditor.AuditAsync(AuditActionType.Execute, true, "login-user", user!.Id, user.UserName);
        LogSucceeded(SmpPublicApiMiddleware.LogEscape(user.UserName));
        return user;
    }

    private async Task<SmpAdminException> FailedAsync(SmpUser user, string auditReason, string reason)
    {
        await auditor.AuditAsync(AuditActionType.Execute, false, AuditLogin, user.Id, auditReason);
        return Failed(user.UserName, reason);
    }

    private SmpAdminException Failed(string userName, string reason)
    {
        LogFailed(SmpPublicApiMiddleware.LogEscape(userName), reason);
        return new SmpAdminException(
            StatusCodes.Status401Unauthorized,
            "LoginFailed",
            options.Value.Administration.LoginErrorDetails ? reason : "The user name or the password is wrong, or the user is locked out for a few minutes after too many failed logins.");
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "[Administration] Login of '{User}' failed: {Reason}")]
    private partial void LogFailed(string user, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "[Administration] '{User}' has logged in")]
    private partial void LogSucceeded(string user);
}
