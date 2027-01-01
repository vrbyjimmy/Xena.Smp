// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Managers;
using Xena.Smp.Data.Security;

namespace Xena.Smp.Server.Administration;

/// <summary>
/// The cookies of a login. They hold the ID and the security stamp of the user, encrypted with the Data Protection keys
/// in PostgreSQL, so that they are valid on every node. Each call reads the user again: a change of the password, of the
/// two-factor login or of the user groups, a disabled user, or a login that was ended, counts at once on all nodes.
/// </summary>
public static class SmpLoginCookies
{
    /// <summary>The policy of a logged-in user.</summary>
    public const string UserPolicy = "SmpAdministrationUser";

    /// <summary>The policy of an administrator.</summary>
    public const string AdministratorPolicy = "SmpAdministrator";

    /// <summary>The cookie of a login.</summary>
    public const string CookieName = "__Secure-xena-smp";

    /// <summary>The cookie between the password and the two-factor code.</summary>
    public const string TwoFactorCookieName = "__Secure-xena-smp-2fa";

    /// <summary>How long the two-factor code may take after the password.</summary>
    public static readonly TimeSpan TwoFactorTimeout = TimeSpan.FromMinutes(5);

    private const string StampClaim = "stamp";

    private const string LoginTimeClaim = "login-time";

    private const string SessionClaim = "session";

    /// <summary>Adds the cookies and the policies. No scheme is the default one: only the calls of the administration look at the cookies.</summary>
    public static IServiceCollection AddSmpLoginCookies(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddAuthentication()
            .AddCookie(IdentityConstants.ApplicationScheme, o =>
            {
                Configure(o, CookieName);

                // only ExtendAsync: a slow call could else bring back the old cookie after a change of the login
                o.SlidingExpiration = false;
                o.Events.OnValidatePrincipal = ValidateAsync;
                o.Events.OnRedirectToLogin = c => SmpAdminApiMiddleware.WriteAsync(c.HttpContext, StatusCodes.Status401Unauthorized, "NotLoggedIn", "Log in first");
                o.Events.OnRedirectToAccessDenied = c => SmpAdminApiMiddleware.WriteAsync(c.HttpContext, StatusCodes.Status403Forbidden, "NotAllowed", "Only administrators may do this");
            })
            .AddCookie(IdentityConstants.TwoFactorUserIdScheme, o =>
            {
                Configure(o, TwoFactorCookieName);
                o.SlidingExpiration = false;
                o.ExpireTimeSpan = TwoFactorTimeout;
            });
        services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
            .Configure<IOptions<SmpServerOptions>>((o, server) => o.ExpireTimeSpan = server.Value.Administration.SessionTimeout);
        services.AddAuthorizationBuilder()
            .AddPolicy(UserPolicy, p => p.AddAuthenticationSchemes(IdentityConstants.ApplicationScheme).RequireAuthenticatedUser())
            .AddPolicy(AdministratorPolicy, p => p.AddAuthenticationSchemes(IdentityConstants.ApplicationScheme).RequireAuthenticatedUser().RequireRole(SmpRoles.AdministratorId));
        return services;
    }

    /// <summary>Keeps the user logged in after a change that ended all logins of the user. The login does not last longer by it.</summary>
    public static async Task RenewAsync(HttpContext context, SmpUser user, IReadOnlySet<string> roleIds)
    {
        ArgumentNullException.ThrowIfNull(context);
        var id = GetSessionId(context.User) ?? string.Empty;
        await context.RequestServices.GetRequiredService<AdminSessionManager>().RenewAsync(id, user);
        await SignInAsync(context, user, roleIds, GetLoginTime(context.User) ?? DateTimeOffset.MinValue, id);
    }

    /// <summary>The ID of the login in the list of all of them.</summary>
    public static string? GetSessionId(ClaimsPrincipal? principal) => principal?.FindFirst(SessionClaim)?.Value;

    /// <summary>Lets the login of the call last for the whole session timeout from now on.</summary>
    public static Task ExtendAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.SignInAsync(IdentityConstants.ApplicationScheme, context.User);
    }

    /// <summary>Logs the user in.</summary>
    public static async Task SignInAsync(HttpContext context, SmpUser user, IReadOnlySet<string> roleIds, DateTimeOffset loginTime, string sessionId)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.User = CreatePrincipal(user, roleIds, loginTime, sessionId);
        await context.SignInAsync(IdentityConstants.ApplicationScheme, context.User);
    }

    /// <summary>Remembers that the password was right.</summary>
    public static Task SignInForTwoFactorAsync(HttpContext context, SmpUser user)
        => context.SignInAsync(IdentityConstants.TwoFactorUserIdScheme, CreatePrincipal(user, new HashSet<string>(), DateTimeOffset.MinValue, string.Empty));

    /// <summary>The user whose password was right in the last minutes, if it has not changed since.</summary>
    public static async Task<SmpUser?> GetTwoFactorUserAsync(HttpContext context, UserManager<SmpUser> users)
    {
        ArgumentNullException.ThrowIfNull(users);
        var result = await context.AuthenticateAsync(IdentityConstants.TwoFactorUserIdScheme);
        return result.Succeeded ? await FindUserAsync(result.Principal, users) : null;
    }

    /// <summary>Whether the user may log in to the administration.</summary>
    public static bool IsAllowed(SmpUser user, IReadOnlySet<string> roleIds)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(roleIds);
        return !user.Disabled && roleIds.Contains(SmpRoles.ConfigId);
    }

    private static void Configure(CookieAuthenticationOptions options, string name)
    {
        options.Cookie.Name = name;
        options.Cookie.HttpOnly = true;
        options.Cookie.IsEssential = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    }

    private static DateTimeOffset? GetLoginTime(ClaimsPrincipal? principal)
        => long.TryParse(principal?.FindFirst(LoginTimeClaim)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) && ticks <= DateTimeOffset.MaxValue.Ticks
            ? new DateTimeOffset(ticks, TimeSpan.Zero) : null;

    private static ClaimsPrincipal CreatePrincipal(SmpUser user, IReadOnlySet<string> roleIds, DateTimeOffset loginTime, string sessionId)
        => new(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim(ClaimTypes.Name, user.UserName),
                new Claim(StampClaim, user.SecurityStamp),
                new Claim(LoginTimeClaim, loginTime.UtcTicks.ToString(CultureInfo.InvariantCulture)),
                new Claim(SessionClaim, sessionId),
                .. roleIds.Select(id => new Claim(ClaimTypes.Role, id)),
            ],
            IdentityConstants.ApplicationScheme));

    private static async Task<SmpUser?> FindUserAsync(ClaimsPrincipal? principal, UserManager<SmpUser> users)
        => principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value is { Length: > 0 } id && await users.FindByIdAsync(id) is { } user
            && user.SecurityStamp == principal.FindFirst(StampClaim)?.Value ? user : null;

    private static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var services = context.HttpContext.RequestServices;
        var longest = services.GetRequiredService<IOptions<SmpServerOptions>>().Value.Administration.LongestSession;
        if (GetLoginTime(context.Principal) is { } loginTime && context.Options.TimeProvider!.GetUtcNow() - loginTime < longest
            && await FindUserAsync(context.Principal, services.GetRequiredService<UserManager<SmpUser>>()) is { } user)
        {
            var roleIds = await services.GetRequiredService<SmpUserGroups>().GetRoleIdsAsync(user.Id, context.HttpContext.RequestAborted);
            if (IsAllowed(user, roleIds) && GetSessionId(context.Principal) is { Length: > 0 } session
                && await services.GetRequiredService<AdminSessionManager>().TouchAsync(session, context.HttpContext.RequestAborted))
            {
                context.ReplacePrincipal(CreatePrincipal(user, roleIds, loginTime, session));
                return;
            }
        }

        // the cookie stays in the browser, where it is of no use: to delete it could delete the new one of a change of the
        // login that was made at the same time
        context.RejectPrincipal();
    }
}
