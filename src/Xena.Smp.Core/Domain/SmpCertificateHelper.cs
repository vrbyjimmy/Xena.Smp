// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Xena.Smp.Domain;

/// <summary>Helpers of certificates kept as text.</summary>
public static class SmpCertificateHelper
{
    private const string BeginCertificate = "-----BEGIN CERTIFICATE-----";
    private const string EndCertificate = "-----END CERTIFICATE-----";

    /// <summary>
    /// The form certificates are compared in: the base64 text without the PEM header and footer and without white
    /// space. Empty for <c>null</c> and empty text.
    /// </summary>
    public static string GetNormalizedCertificate(string? certificate)
    {
        if (string.IsNullOrEmpty(certificate))
        {
            return string.Empty;
        }

        var bare = certificate
            .Replace(BeginCertificate, string.Empty, StringComparison.Ordinal)
            .Replace(EndCertificate, string.Empty, StringComparison.Ordinal);
        return string.Concat(bare.Where(c => !char.IsWhiteSpace(c)));
    }
}

/// <summary>How many endpoints of how many service groups use one value (a URL, a certificate, …).</summary>
public sealed record EndpointUsageInfo(int EndpointCount, IReadOnlySet<string> ServiceGroupIds)
{
    /// <summary>The number of service groups.</summary>
    public int ServiceGroupCount => ServiceGroupIds.Count;
}

/// <summary>Restricts a list of service groups.</summary>
public enum SmpServiceGroupFilter
{
    /// <summary>All service groups.</summary>
    All,

    /// <summary>Only those without a business card.</summary>
    NoBusinessCard,

    /// <summary>Only those without an outbound migration that prevents a new one.</summary>
    NoBlockingMigration,
}
