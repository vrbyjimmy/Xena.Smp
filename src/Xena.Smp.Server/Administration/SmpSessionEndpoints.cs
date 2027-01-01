// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xena.Smp.Data.Managers;
using Xena.Smp.Data.Security;
using Xena.Smp.Server.Caching;
using Xena.Smp.Server.Rest;

namespace Xena.Smp.Server.Administration;

/// <summary>A login by the password.</summary>
public sealed record LoginRequest(string UserName, string Password);

/// <summary>The second step of a login: the code of the authenticator app or a recovery code.</summary>
public sealed record TwoFactorLoginRequest(string Code);

/// <summary>The logged-in user.</summary>
public sealed record SessionUser(
    string Id, string UserName, string? Email, string? FirstName, string? LastName, string? Locale, bool IsAdministrator, bool TwoFactorEnabled, int RecoveryCodeCount, bool HelpExpanded);

/// <summary>The state of the login: with a user, or waiting for the two-factor code.</summary>
public sealed record SessionResponse(bool TwoFactorRequired, SessionUser? User);

/// <summary>The name and the looks of the application, and which of its functions the configuration leaves on.</summary>
public sealed record ApplicationResponse(
    string Name,
    string Version,
    string? Build,
    bool IsTest,
    string? Logo,
    string? ImprintText,
    string? ImprintUrl,
    bool ImprintInNewTab,
    string DirectoryName,
    bool TwoFactorEnabled,
    bool ShowExtensions,
    bool SystemMessageMarkdown,
    bool IsHrEDelivery,
    bool ShowSessions,
    bool NetworkTools)
{
    /// <summary>That of a configuration.</summary>
    public static ApplicationResponse Of(SmpServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var (a, administration) = (options.Appearance, options.Administration);
        return new ApplicationResponse(
            a.ApplicationName,
            SmpBuild.Version,
            SmpBuild.Number,
            a.TestVersion,
            SmpPublicPage.GetLogo(options),
            string.IsNullOrWhiteSpace(a.ImprintText) ? null : a.ImprintText,
            string.IsNullOrWhiteSpace(a.ImprintUrl) ? null : a.ImprintUrl,
            a.ImprintInNewTab,
            a.DirectoryName,
            administration.TwoFactorEnabled,
            administration.ShowExtensions,
            administration.SystemMessageMarkdown,
            options.HrEDelivery.Enabled,
            administration.ShowSessions,
            administration.NetworkTools);
    }
}

/// <summary>Login and logout.</summary>
internal static class SmpSessionEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapPost("/session", async (LoginRequest request, HttpContext context, SmpLoginService logins, UserDirectory directory) =>
            await logins.LoginAsync(context, request.UserName.Trim(), request.Password) is { } user
                ? await GetAsync(context, user.Id, directory)
                : new SessionResponse(true, null)).LimitAttempts();
        api.MapPost("/session/two-factor", async (TwoFactorLoginRequest request, HttpContext context, SmpLoginService logins, UserDirectory directory) =>
            await GetAsync(context, (await logins.LoginTwoFactorAsync(context, request.Code)).Id, directory)).LimitAttempts();

        // the only call that extends the login: the web application makes it while it is used, and not beside a change of the login
        api.MapGet("/session", async (HttpContext context, SmpLoginService logins, UserDirectory directory) =>
        {
            var session = await GetAsync(context, (await logins.GetCurrentUserAsync(context)).Id, directory);
            await SmpLoginCookies.ExtendAsync(context);
            return session;
        }).RequireAuthorization(SmpLoginCookies.UserPolicy);
        api.MapDelete("/session", async (HttpContext context, SmpLoginService logins) =>
        {
            await logins.LogoutAsync(context);
            return TypedResults.NoContent();
        }).RequireAuthorization(SmpLoginCookies.UserPolicy);

        // what the login page needs too
        api.MapGet("/application", (IOptions<SmpServerOptions> options) => ApplicationResponse.Of(options.Value));
        api.MapGet("/system-message", async (SystemMessageManager messages, CancellationToken cancellationToken) => await messages.GetAsync(cancellationToken));
    }

    private static async Task<SessionResponse> GetAsync(HttpContext context, string userId, UserDirectory directory)
    {
        var info = await directory.GetAsync(userId, context.RequestAborted) ?? throw new SmpAdminException(StatusCodes.Status401Unauthorized, "NotLoggedIn", "Log in first");
        var user = info.User;
        var twoFactor = info.TwoFactor is { Enabled: true } enabled ? enabled : null;
        return new SessionResponse(false, new SessionUser(
            user.Id, user.UserName, user.Email, user.FirstName, user.LastName, user.Locale, context.User.IsInRole(SmpRoles.AdministratorId), twoFactor is not null, twoFactor?.RecoveryCodeCount ?? 0,
            await context.RequestServices.GetRequiredService<UserSettingsManager>().GetAsync(userId, UserSettingsManager.ExtendedHelp, context.RequestAborted) is { } expanded
                ? string.Equals(expanded, "true", StringComparison.OrdinalIgnoreCase)
                : (await context.RequestServices.GetRequiredService<SmpPublicDataCache>().GetSettingsAsync(context.RequestAborted)).ExtendedHelpEnabled));
    }
}
