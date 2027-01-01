// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Xena.Smp.Domain;

/// <summary>
/// The runtime settings of the SMP that the administrators change in the UI (kept in the database). The defaults are
/// those of phoss-SMP; the configuration of the application may change them.
/// </summary>
public sealed record SmpSettings
{
    /// <summary>Default of the Peppol Directory host of production.</summary>
    public const string DirectoryHostNameProduction = "https://directory.peppol.eu";

    /// <summary>Default of the Peppol Directory host of test.</summary>
    public const string DirectoryHostNameTest = "https://test-directory.peppol.eu";

    /// <summary>Whether the writable REST API (PUT, DELETE) is disabled.</summary>
    public bool RestWritableApiDisabled { get; init; }

    /// <summary>Whether the Peppol Directory integration is required (shown in the UI).</summary>
    public bool DirectoryIntegrationRequired { get; init; } = true;

    /// <summary>Whether the Peppol Directory integration is enabled.</summary>
    public bool DirectoryIntegrationEnabled { get; init; } = true;

    /// <summary>Whether business cards are pushed to the Directory on every change.</summary>
    public bool DirectoryIntegrationAutoUpdate { get; init; } = true;

    /// <summary>The Peppol Directory URL.</summary>
    public string DirectoryHostName { get; init; } = DirectoryHostNameProduction;

    /// <summary>Whether the SML integration is required (shown in the UI).</summary>
    public bool SmlRequired { get; init; } = true;

    /// <summary>Whether service groups are registered in the SML.</summary>
    public bool SmlEnabled { get; init; }

    /// <summary>The ID of the selected <see cref="SmlInfo"/>.</summary>
    public string? SmlInfoId { get; init; }

    /// <summary>Whether the UI shows the extended help.</summary>
    public bool ExtendedHelpEnabled { get; init; }

    /// <summary>Keys of the settings in the database table <c>smp_settings</c>, as phoss-SMP stores them.</summary>
    public static class Keys
    {
        /// <summary>Key of <see cref="RestWritableApiDisabled"/>.</summary>
        public const string RestWritableApiDisabled = "smp-rest-writable-api-disabled";

        /// <summary>Key of <see cref="DirectoryIntegrationRequired"/>.</summary>
        public const string DirectoryIntegrationRequired = "directory-required";

        /// <summary>Key of <see cref="DirectoryIntegrationEnabled"/>.</summary>
        public const string DirectoryIntegrationEnabled = "directory-enabled";

        /// <summary>Key of <see cref="DirectoryIntegrationAutoUpdate"/>.</summary>
        public const string DirectoryIntegrationAutoUpdate = "directory-auto-update";

        /// <summary>Key of <see cref="DirectoryHostName"/>.</summary>
        public const string DirectoryHostName = "directory-hostname";

        /// <summary>Key of <see cref="SmlRequired"/>.</summary>
        public const string SmlRequired = "sml-required";

        /// <summary>Key of <see cref="SmlEnabled"/>.</summary>
        public const string SmlEnabled = "sml-enabled";

        /// <summary>Key of <see cref="SmlInfoId"/>.</summary>
        public const string SmlInfoId = "smlinfo-id";

        /// <summary>Key of <see cref="ExtendedHelpEnabled"/>.</summary>
        public const string ExtendedHelpEnabled = "ui-extended-help-enabled";
    }

    /// <summary>The settings as key/value pairs of the database.</summary>
    public IReadOnlyDictionary<string, string?> ToDictionary() => new Dictionary<string, string?>
    {
        [Keys.RestWritableApiDisabled] = Bool(RestWritableApiDisabled),
        [Keys.DirectoryIntegrationRequired] = Bool(DirectoryIntegrationRequired),
        [Keys.DirectoryIntegrationEnabled] = Bool(DirectoryIntegrationEnabled),
        [Keys.DirectoryIntegrationAutoUpdate] = Bool(DirectoryIntegrationAutoUpdate),
        [Keys.DirectoryHostName] = DirectoryHostName,
        [Keys.SmlRequired] = Bool(SmlRequired),
        [Keys.SmlEnabled] = Bool(SmlEnabled),
        [Keys.SmlInfoId] = SmlInfoId,
        [Keys.ExtendedHelpEnabled] = Bool(ExtendedHelpEnabled),
    };

    /// <summary>Settings of the key/value pairs; a missing or unreadable value keeps the one of <paramref name="defaults"/>.</summary>
    public static SmpSettings FromDictionary(IReadOnlyDictionary<string, string?> values, SmpSettings? defaults = null)
    {
        var d = defaults ?? new SmpSettings();
        bool B(string key, bool fallback) => values.TryGetValue(key, out var v) && bool.TryParse(v?.Trim(), out var b) ? b : fallback;
        var host = values.TryGetValue(Keys.DirectoryHostName, out var h) && !string.IsNullOrEmpty(h) ? h : d.DirectoryHostName;
        return new SmpSettings
        {
            RestWritableApiDisabled = B(Keys.RestWritableApiDisabled, d.RestWritableApiDisabled),
            DirectoryIntegrationRequired = B(Keys.DirectoryIntegrationRequired, d.DirectoryIntegrationRequired),
            DirectoryIntegrationEnabled = B(Keys.DirectoryIntegrationEnabled, d.DirectoryIntegrationEnabled),
            DirectoryIntegrationAutoUpdate = B(Keys.DirectoryIntegrationAutoUpdate, d.DirectoryIntegrationAutoUpdate),
            DirectoryHostName = host,
            SmlRequired = B(Keys.SmlRequired, d.SmlRequired),
            SmlEnabled = B(Keys.SmlEnabled, d.SmlEnabled),
            SmlInfoId = values.TryGetValue(Keys.SmlInfoId, out var sml) ? sml : d.SmlInfoId,
            ExtendedHelpEnabled = B(Keys.ExtendedHelpEnabled, d.ExtendedHelpEnabled),
        };
    }

    private static string Bool(bool value) => value ? "true" : "false";
}
