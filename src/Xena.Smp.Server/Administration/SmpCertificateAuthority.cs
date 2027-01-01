// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Security.Cryptography.X509Certificates;

namespace Xena.Smp.Server.Administration;

/// <summary>An authority that issues certificates for SMPs (<c>EPredefinedCA</c> of phoss-SMP).</summary>
/// <param name="Name">Its name.</param>
/// <param name="Subject">Its distinguished name.</param>
/// <param name="ChainLength">How many certificates a keystore should have: that of the SMP, and those of the authorities.</param>
/// <param name="IsDeprecated">Whether its certificates should not be used any more.</param>
public sealed record SmpCertificateAuthority(string Name, string Subject, int ChainLength, bool IsDeprecated)
{
    private const string Dbna = "O=Digital Business Network Alliance,STREET=3 River Way Suite 920,PostalCode=77056,L=Houston,ST=Texas,C=US";

    /// <summary>The known ones.</summary>
    public static IReadOnlyList<SmpCertificateAuthority> All { get; } =
    [
        new("Peppol Pilot CA G1 (2010)", "CN=PEPPOL SERVICE METADATA PUBLISHER TEST CA,OU=FOR TEST PURPOSES ONLY,O=NATIONAL IT AND TELECOM AGENCY,C=DK", 3, true),
        new("Peppol Production CA G1 (2010)", "CN=PEPPOL SERVICE METADATA PUBLISHER CA,O=NATIONAL IT AND TELECOM AGENCY,C=DK", 3, true),
        new("Peppol Pilot CA G2 (2018)", "CN=PEPPOL SERVICE METADATA PUBLISHER TEST CA - G2,OU=FOR TEST ONLY,O=OpenPEPPOL AISBL,C=BE", 3, true),
        new("Peppol Production CA G2 (2018)", "CN=PEPPOL SERVICE METADATA PUBLISHER CA - G2,O=OpenPEPPOL AISBL,C=BE", 3, true),
        new("Peppol Pilot CA G3 (2025)", "CN=PEPPOL SERVICE METADATA PUBLISHER TEST CA - G3,OU=FOR TEST ONLY,O=OpenPEPPOL AISBL,C=BE", 3, false),
        new("Peppol Production CA G3 (2025)", "CN=PEPPOL SERVICE METADATA PUBLISHER CA - G3,O=OpenPEPPOL AISBL,C=BE", 3, false),
        new("TOOP Pilot CA", "CN=TOOP PILOTS TEST SMP CA,OU=CCTF,O=TOOP,ST=Belgium,C=EU", 3, true),
        new("DE4A Test CA", "E=CEF-EDELIVERY-SUPPORT@ec.europa.eu,CN=DE4A_TEST_SMP_CA,OU=CEF,O=DE4A,ST=Brussels-Capital,C=BE", 4, true),
        new("DE4A Telesec CA [1]", "CN=TeleSec Business CA 1,OU=T-Systems Trust Center,O=T-Systems International GmbH,C=DE", 3, true),
        new("DE4A Telesec CA [2]", "CN=TeleSec Business CA 21,O=Deutsche Telekom Security GmbH,C=DE", 3, true),
        new("DE4A CommisSign", "CN=CommisSign - 2,O=European Commission", 3, true),
        new("DBNA Production CA", "CN=Digital Business Networks Alliance Intermediate CA,O=Digital Business Networks Alliance,C=US", 3, false),
        new("DBNA Test CA", "CN=DBNAlliance Demo Intermediate Test," + Dbna, 3, false),
        new("DBNA Pilot CA", "CN=DBNAlliance Demo Intermediate Pilot," + Dbna, 3, false),
        new("HR eDelivery Demo CA", "CN=Fina Demo CA 2020,O=Financijska agencija,C=HR", 1, false),
        new("HR eDelivery Production CA", "CN=Fina RDC 2020,O=Financijska agencija,C=HR", 1, false),
    ];

    // their parts can be in any order, and the case does not count
    private static readonly Dictionary<string, SmpCertificateAuthority> BySubject = All.ToDictionary(a => Normalize(a.Subject.Split(',')));

    /// <summary>The known authority of the issuer of a certificate, or <c>null</c>.</summary>
    public static SmpCertificateAuthority? Find(X500DistinguishedName issuer)
    {
        ArgumentNullException.ThrowIfNull(issuer);
        return BySubject.GetValueOrDefault(Normalize(issuer.EnumerateRelativeDistinguishedNames().Where(r => !r.HasMultipleElements).Select(r => GetName(r.GetSingleElementType().Value) + "=" + r.GetSingleElementValue())));
    }

    private static string Normalize(IEnumerable<string> parts) => string.Join(',', parts.Select(p => p.Trim().ToUpperInvariant()).Order(StringComparer.Ordinal));

    private static string? GetName(string? oid) => oid switch
    {
        "2.5.4.3" => "CN",
        "2.5.4.6" => "C",
        "2.5.4.7" => "L",
        "2.5.4.8" => "ST",
        "2.5.4.9" => "STREET",
        "2.5.4.10" => "O",
        "2.5.4.11" => "OU",
        "2.5.4.17" => "POSTALCODE",
        "1.2.840.113549.1.9.1" => "E",
        _ => oid,
    };
}
