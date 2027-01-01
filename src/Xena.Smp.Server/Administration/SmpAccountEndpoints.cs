// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Managers;
using Xena.Smp.Data.Security;

namespace Xena.Smp.Server.Administration;

/// <summary>A change of the own password.</summary>
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

/// <summary>The current password, asked for again before a change of the own login.</summary>
public sealed record ConfirmPasswordRequest(string CurrentPassword);

/// <summary>The code that proves that the authenticator app has the new secret.</summary>
public sealed record ConfirmTwoFactorRequest(string Code);

/// <summary>A new secret of the two-factor login: the text to type in, and the URI for a QR code.</summary>
public sealed record TwoFactorSetupResponse(string Secret, string Uri);

/// <summary>New recovery codes, shown once.</summary>
public sealed record RecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes);

/// <summary>Whether the texts of help are open for the user.</summary>
public sealed record HelpRequest(bool Expanded);

/// <summary>The state of the two-factor login: <c>null</c> when it was never set up.</summary>
public sealed record TwoFactorResponse(SmpTwoFactorInfo? TwoFactor);

/// <summary>What users change of their own login, which ends their logins in other browsers, and of their pages.</summary>
internal static class SmpAccountEndpoints
{
    // as phoss-SMP
    private const int RecoveryCodeCount = 10;

    public static void Map(IEndpointRouteBuilder account)
    {
        account.MapPut("/password", async (ChangePasswordRequest request, HttpContext context, SmpLoginService logins, UserManager<SmpUser> users) =>
        {
            var user = await logins.ConfirmPasswordAsync(context, request.CurrentPassword);
            SmpAdminException.ThrowIfFailed(await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword), "newPassword");
            await logins.RenewAsync(context, user);
            return TypedResults.NoContent();
        }).LimitAttempts();

        account.MapPut("/help", async (HelpRequest request, HttpContext context, SmpLoginService logins, UserSettingsManager settings, CancellationToken cancellationToken) =>
        {
            await settings.SetAsync((await logins.GetCurrentUserAsync(context)).Id, UserSettingsManager.ExtendedHelp, request.Expanded ? "true" : "false", cancellationToken);
            return TypedResults.NoContent();
        });

        account.MapGet("/two-factor", async (HttpContext context, SmpLoginService logins, UserDirectory directory, CancellationToken cancellationToken) =>
            new TwoFactorResponse((await directory.GetAsync((await logins.GetCurrentUserAsync(context)).Id, cancellationToken))?.TwoFactor));

        // a new secret takes the place of the old one at once, as phoss-SMP: until it is confirmed there is no two-factor login
        account.MapPost("/two-factor", async (ConfirmPasswordRequest request, HttpContext context, SmpLoginService logins, UserManager<SmpUser> users, IOptions<SmpServerOptions> options) =>
        {
            if (!options.Value.Administration.TwoFactorEnabled)
            {
                throw new SmpAdminException(StatusCodes.Status409Conflict, "TwoFactorNotUsed", "The two-factor login is switched off in the configuration (Smp:Administration:TwoFactorEnabled)");
            }

            var user = await logins.ConfirmPasswordAsync(context, request.CurrentPassword);
            SmpAdminException.ThrowIfFailed(await users.ResetAuthenticatorKeyAsync(user));
            await logins.RenewAsync(context, user);
            var secret = (await users.GetAuthenticatorKeyAsync(user))!;
            return new TwoFactorSetupResponse(secret, GetUri(options.Value.Administration.TwoFactorIssuer, user.UserName, secret));
        }).LimitAttempts();

        account.MapPost("/two-factor/confirm", async (ConfirmTwoFactorRequest request, HttpContext context, SmpLoginService logins, UserManager<SmpUser> users) =>
        {
            var user = await logins.GetCurrentUserAsync(context);
            if (await users.GetTwoFactorEnabledAsync(user))
            {
                throw new SmpAdminException(StatusCodes.Status409Conflict, "TwoFactorEnabled", "The two-factor login is on already");
            }

            var code = string.Concat(request.Code.Where(c => !char.IsWhiteSpace(c)));
            if (!await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, code))
            {
                throw new SmpAdminException(StatusCodes.Status400BadRequest, "InvalidCode", "The code is wrong or was used before. Try again with a new one.");
            }

            var (result, codes) = await ((SmpUserManager)users).EnableTwoFactorAsync(user, RecoveryCodeCount);
            SmpAdminException.ThrowIfFailed(result);
            await logins.RenewAsync(context, user);
            return new RecoveryCodesResponse(codes);
        }).LimitAttempts();

        account.MapPost("/two-factor/recovery-codes", async (ConfirmPasswordRequest request, HttpContext context, SmpLoginService logins, UserManager<SmpUser> users) =>
        {
            var user = await logins.ConfirmPasswordAsync(context, request.CurrentPassword);
            if (!await users.GetTwoFactorEnabledAsync(user))
            {
                throw new SmpAdminException(StatusCodes.Status409Conflict, "TwoFactorDisabled", "The two-factor login is not on");
            }

            return new RecoveryCodesResponse([.. await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount) ?? throw NoRecoveryCodes()]);
        }).LimitAttempts();

        // ends the setup too
        account.MapPost("/two-factor/disable", async (ConfirmPasswordRequest request, HttpContext context, SmpLoginService logins, UserManager<SmpUser> users) =>
        {
            var user = await logins.ConfirmPasswordAsync(context, request.CurrentPassword);
            SmpAdminException.ThrowIfFailed(await ((SmpUserManager)users).RemoveTwoFactorAsync(user));
            await logins.RenewAsync(context, user);
            return TypedResults.NoContent();
        }).LimitAttempts();
    }

    private static string GetUri(string issuer, string userName, string secret)
        => $"otpauth://totp/{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(userName)}?secret={secret}&issuer={Uri.EscapeDataString(issuer)}&algorithm=SHA1&digits=6&period={SmpTotp.PeriodSeconds}";

    private static SmpAdminException NoRecoveryCodes()
        => new(StatusCodes.Status409Conflict, nameof(IdentityErrorDescriber.ConcurrencyFailure), "The user was changed at the same time. The old recovery codes are still valid; try again.");
}
