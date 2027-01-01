// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Managers;
using Xena.Smp.Data.Security;
using Xena.Smp.Server.Administration;
using Xena.Smp.Server.Rest;

namespace Xena.Smp.Server.Security;

/// <summary>The user of a request of the REST API.</summary>
/// <param name="Id">The ID of the user (the owner ID of its service groups).</param>
/// <param name="UserName">The login name.</param>
/// <param name="IsAdministrator">Whether the user has the role <see cref="SmpRoles.Administrator"/>.</param>
public sealed record SmpApiUser(string Id, string UserName, bool IsAdministrator);

/// <summary>
/// Checks the credentials of a request of the REST API (<c>AbstractSMPAPIExecutor.getMandatoryAuth</c> and
/// <c>SMPUserManagerPhoton.validateUserCredentials</c> of phoss-SMP): a Bearer API token, or Basic authentication with
/// the login name and password of an ASP.NET Core Identity user.
/// </summary>
public sealed partial class SmpApiAuthenticator(
    IServiceScopeFactory scopeFactory,
    ApiTokenManager apiTokens,
    SmpLoginRateLimiter rateLimiter,
    IOptions<SmpServerOptions> options,
    ILogger<SmpApiAuthenticator> logger)
{
    /// <summary>The message of every failed check when the details are hidden.</summary>
    public const string AuthFailedMessage = "Username and/or password are invalid!";

    /// <summary>The key of <see cref="HttpContext.Items"/> holding the <see cref="SmpApiUser"/> of the request.</summary>
    public const string UserItemKey = "Xena.Smp.ApiUser";

    private static readonly SmpUser DummyUser = new() { UserName = "-" };

    private static readonly Lazy<string> DummyHash = new(() => new SmpPasswordHasher().HashPassword(DummyUser, Guid.NewGuid().ToString()));

    private readonly SmpServerOptions _options = options.Value;

    /// <summary>The user of the request; throws when the credentials are missing or wrong.</summary>
    /// <exception cref="SmpUnauthorizedException">No valid credentials (HTTP 403, as phoss-SMP).</exception>
    /// <exception cref="SmpTooManyAttemptsException">The client has tried too many wrong passwords (HTTP 429).</exception>
    public async Task<SmpApiUser> AuthenticateAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var headers = context.Request.Headers.Authorization;
        if (headers.Count == 0)
        {
            throw new SmpUnauthorizedException($"Missing required HTTP header '{HeaderNames.Authorization}' for user authentication");
        }

        var header = headers[0]?.Trim() ?? string.Empty;
        SmpApiUser? user = null;
        var bearer = GetBearerToken(header);
        if (!string.IsNullOrEmpty(bearer))
        {
            user = await ValidateTokenAsync(bearer, context.RequestAborted);
        }
        else if (GetBasicCredentials(header) is { } basic)
        {
            user = await ValidatePasswordAsync(context, basic.UserName, basic.Password);
        }

        if (user is not null)
        {
            // the audit names the user of the request
            context.Items[UserItemKey] = user;
            return user;
        }

        throw new SmpUnauthorizedException(
            $"The HTTP header '{HeaderNames.Authorization}' is malformed. Contains neither a Bearer Token nor Basic Auth");
    }

    /// <summary>The user of the request, or <c>null</c> when it has no valid credentials (for the public reads).</summary>
    /// <exception cref="SmpTooManyAttemptsException">The credentials were not checked: whoever has valid ones must not get less without being told.</exception>
    public async Task<SmpApiUser?> TryAuthenticateAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Request.Headers.Authorization.Count == 0)
        {
            return null;
        }

        try
        {
            return await AuthenticateAsync(context);
        }
        catch (SmpUnauthorizedException)
        {
            return null;
        }
    }

    /// <summary>The token of a <c>Bearer</c> header value, or <c>null</c>.</summary>
    public static string? GetBearerToken(string? header)
    {
        var parts = (header ?? string.Empty).Trim().Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 2 && parts[0].Equals("Bearer", StringComparison.OrdinalIgnoreCase) ? parts[1].Trim() : null;
    }

    /// <summary>The login name and password of a <c>Basic</c> header value, or <c>null</c>.</summary>
    public static (string UserName, string Password)? GetBasicCredentials(string? header)
    {
        if (!AuthenticationHeaderValue.TryParse(header, out var value)
            || !value.Scheme.Equals("Basic", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrEmpty(value.Parameter))
        {
            return null;
        }

        string decoded;
        try
        {
            decoded = new UTF8Encoding(false, true).GetString(Convert.FromBase64String(value.Parameter));
        }
        catch (Exception ex) when (ex is FormatException or DecoderFallbackException)
        {
            return null;
        }

        var colon = decoded.IndexOf(':', StringComparison.Ordinal);

        // no user has a name with NUL, which PostgreSQL refuses as a parameter
        return colon <= 0 || decoded.IndexOf('\0', StringComparison.Ordinal) >= 0 ? null : (decoded[..colon], decoded[(colon + 1)..]);
    }

    private string Details(string message) => _options.Rest.AuthErrorDetails ? message : AuthFailedMessage;

    private async Task<SmpApiUser> ValidateTokenAsync(string secret, CancellationToken cancellationToken)
    {
        var token = await apiTokens.FindValidAsync(secret, !_options.ReadOnly, cancellationToken);
        if (token is null)
        {
            LogFailed("{BearerToken}", "unknown, revoked or expired token");
            throw new SmpUnauthorizedException(Details("Unknown Bearer token"));
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<SmpUser>>();
        var user = await users.FindByIdAsync(token.UserId);
        if (user is null)
        {
            throw new SmpUnauthorizedException(Details("Unknown Bearer token"));
        }

        return await CheckUsableAsync(users, user);
    }

    private async Task<SmpApiUser> ValidatePasswordAsync(HttpContext context, string userName, string password)
    {
        if (!_options.Rest.BasicAuthEnabled)
        {
            throw new SmpUnauthorizedException("Basic authentication is disabled; use a Bearer API token");
        }

        // else the passwords of the administration could be guessed here without its limit
        using var turn = await rateLimiter.BeginApiCheckAsync(context);
        if (turn is null)
        {
            LogFailed(SmpPublicApiMiddleware.LogEscape(userName), "too many wrong passwords from this address");
            throw new SmpTooManyAttemptsException("Too many wrong passwords. Wait a minute and try again.");
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<SmpUser>>();
        var user = await users.FindByNameAsync(userName);
        if (user is null)
        {
            // as long as the check of a password, so that the time does not tell which users exist
            users.PasswordHasher.VerifyHashedPassword(DummyUser, DummyHash.Value, password);
            rateLimiter.CountApiFailure(context);
            LogFailed(SmpPublicApiMiddleware.LogEscape(userName), "unknown user");
            throw new SmpUnauthorizedException(Details($"Unknown user '{userName}'"));
        }

        // failed passwords of the API are not counted (as phoss-SMP): anyone could lock any user out by them, also from
        // the logins of the administration; the client address is limited instead
        if (!await CheckPasswordAsync(users, user, password))
        {
            rateLimiter.CountApiFailure(context);
            LogFailed(SmpPublicApiMiddleware.LogEscape(userName), "wrong password");
            throw new SmpUnauthorizedException(AuthFailedMessage);
        }

        if (_options.Administration.TwoFactorEnabled && await users.GetTwoFactorEnabledAsync(user))
        {
            // a password alone does not prove a user with a second factor
            LogFailed(SmpPublicApiMiddleware.LogEscape(userName), "two-factor user with Basic auth");
            throw new SmpUnauthorizedException(Details("The user has two-factor authentication enabled; use a Bearer API token"));
        }

        // a lockout of the administration holds for the password here too, but not for tokens: nobody guesses a token by
        // passwords, and anyone could else stop the programs of a user by wrong logins
        if (await users.IsLockedOutAsync(user))
        {
            LogFailed(SmpPublicApiMiddleware.LogEscape(user.UserName), "locked out");
            throw new SmpUnauthorizedException(Details("User is locked out!"));
        }

        return await CheckUsableAsync(users, user);
    }

    // Identity stores a password of an older algorithm anew, which a read-only node must not
    private async Task<bool> CheckPasswordAsync(UserManager<SmpUser> users, SmpUser user, string password)
        => _options.ReadOnly
            ? !string.IsNullOrEmpty(user.PasswordHash) && users.PasswordHasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed
            : await users.CheckPasswordAsync(user, password);

    private async Task<SmpApiUser> CheckUsableAsync(UserManager<SmpUser> users, SmpUser user)
    {
        if (user.Disabled)
        {
            LogFailed(SmpPublicApiMiddleware.LogEscape(user.UserName), "disabled");
            throw new SmpUnauthorizedException(Details("User is disabled!"));
        }

        var isAdministrator = await users.IsInRoleAsync(user, SmpRoles.Administrator);
        return new SmpApiUser(user.Id, user.UserName, isAdministrator);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "[REST API] Authentication of '{User}' failed: {Reason}")]
    private partial void LogFailed(string user, string reason);
}

/// <summary>The current user of the audit: the user authenticated by the REST API in the current request.</summary>
public sealed class SmpHttpCurrentUserProvider(IHttpContextAccessor accessor) : Xena.Smp.Data.ICurrentUserProvider
{
    private static readonly AsyncLocal<string?> BackgroundUserId = new();

    /// <summary>Names the user of the work of the current background task; call it inside the task.</summary>
    public static void SetBackgroundUser(string userId) => BackgroundUserId.Value = userId;

    /// <inheritdoc/>
    public string? CurrentUserId => BackgroundUserId.Value is { } background
        ? background
        : accessor.HttpContext?.Items[SmpApiAuthenticator.UserItemKey] is SmpApiUser user
        ? user.Id
        : accessor.HttpContext?.User.Identity?.IsAuthenticated == true
            ? accessor.HttpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
            : null;
}
