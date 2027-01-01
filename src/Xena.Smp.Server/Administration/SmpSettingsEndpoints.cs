// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;

namespace Xena.Smp.Server.Administration;

/// <summary>All runtime settings; none may be left out.</summary>
public sealed record SettingsRequest
{
    /// <summary>The version of the settings that were read before.</summary>
    public required string Version { get; init; }

    /// <summary>Whether the writable REST API is disabled.</summary>
    public required bool RestWritableApiDisabled { get; init; }

    /// <summary>Whether to warn when the Peppol Directory is off.</summary>
    public required bool DirectoryIntegrationRequired { get; init; }

    /// <summary>Whether the Peppol Directory is used.</summary>
    public required bool DirectoryIntegrationEnabled { get; init; }

    /// <summary>Whether the Peppol Directory is told of every change.</summary>
    public required bool DirectoryIntegrationAutoUpdate { get; init; }

    /// <summary>The URL of the Peppol Directory.</summary>
    public required string? DirectoryHostName { get; init; }

    /// <summary>Whether to warn when the SML is off.</summary>
    public required bool SmlRequired { get; init; }

    /// <summary>Whether service groups are registered in the SML.</summary>
    public required bool SmlEnabled { get; init; }

    /// <summary>The ID of the SML.</summary>
    public required string? SmlInfoId { get; init; }

    /// <summary>Whether the user interface shows the extended help.</summary>
    public required bool ExtendedHelpEnabled { get; init; }
}

/// <summary>The runtime settings. As in phoss-SMP, every user of the administration may change them.</summary>
internal static class SmpSettingsEndpoints
{
    // of the column
    private const int SettingMaxLength = 500;

    public static void Map(IEndpointRouteBuilder api)
    {
        var settings = api.MapGroup("/settings").RequireAuthorization(SmpLoginCookies.UserPolicy);
        settings.MapGet(string.Empty, async (SettingsManager manager, CancellationToken cancellationToken) => ToResponse(await manager.GetAsync(cancellationToken)));
        settings.MapPut(string.Empty, async (SettingsRequest request, SettingsManager manager, SmlInfoManager smls, SmpSigningKey signingKey, CancellationToken cancellationToken) =>
        {
            // the checks of PageSecureSMPSettings
            var errors = new SmpFormErrors();
            var smlInfo = string.IsNullOrWhiteSpace(request.SmlInfoId) ? null : await smls.GetAsync(request.SmlInfoId.Trim(), cancellationToken);
            if (smlInfo is null && !string.IsNullOrWhiteSpace(request.SmlInfoId))
            {
                errors.Add("smlInfoId", "UnknownSml", $"The SML '{request.SmlInfoId.Trim()}' does not exist");
            }
            else if (smlInfo is null && request.SmlEnabled)
            {
                errors.Add("smlInfoId", "SmlMissing", "An SML must be selected when the SML is used");
            }

            if (request.SmlEnabled && signingKey.Signer is null)
            {
                errors.Add("smlEnabled", "KeystoreInvalid", "The SML can not be used, because the keystore of the configuration is missing or invalid");
            }

            var directory = request.DirectoryHostName?.Trim() ?? string.Empty;
            if (directory.Length == 0 && request.DirectoryIntegrationEnabled)
            {
                errors.Add("directoryHostName", "DirectoryHostNameMissing", "The URL of the Peppol Directory is needed when the Directory is used");
            }
            else if (directory.Length > 0 && !(Uri.TryCreate(directory, UriKind.Absolute, out var url) && url.Scheme is "http" or "https"))
            {
                errors.Add("directoryHostName", "DirectoryHostNameInvalid", "The URL of the Peppol Directory must be an http or https URL");
            }

            if (directory.Length > SettingMaxLength)
            {
                errors.Add("directoryHostName", "TooLong", $"The URL may have at most {SettingMaxLength} characters");
            }

            errors.ThrowIfAny();

            await manager.UpdateAsync(
                new SmpSettings
                {
                    RestWritableApiDisabled = request.RestWritableApiDisabled,
                    DirectoryIntegrationRequired = request.DirectoryIntegrationRequired,
                    DirectoryIntegrationEnabled = request.DirectoryIntegrationEnabled,
                    DirectoryIntegrationAutoUpdate = request.DirectoryIntegrationAutoUpdate,
                    DirectoryHostName = directory,
                    SmlRequired = request.SmlRequired,
                    SmlEnabled = request.SmlEnabled,
                    SmlInfoId = smlInfo?.Id,
                    ExtendedHelpEnabled = request.ExtendedHelpEnabled,
                },
                request.Version,
                cancellationToken);
            return ToResponse(await manager.GetAsync(cancellationToken));
        });
    }

    private static SettingsRequest ToResponse(SmpSettings s) => new()
    {
        Version = SettingsManager.GetVersion(s),
        RestWritableApiDisabled = s.RestWritableApiDisabled,
        DirectoryIntegrationRequired = s.DirectoryIntegrationRequired,
        DirectoryIntegrationEnabled = s.DirectoryIntegrationEnabled,
        DirectoryIntegrationAutoUpdate = s.DirectoryIntegrationAutoUpdate,
        DirectoryHostName = s.DirectoryHostName,
        SmlRequired = s.SmlRequired,
        SmlEnabled = s.SmlEnabled,
        SmlInfoId = s.SmlInfoId,
        ExtendedHelpEnabled = s.ExtendedHelpEnabled,
    };
}
