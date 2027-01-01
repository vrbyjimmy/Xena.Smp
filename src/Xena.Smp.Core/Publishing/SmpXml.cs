// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Xena.Smp.Extensions;
using Xena.Smp.Identifiers;

namespace Xena.Smp.Publishing;

/// <summary>The SMP specification the REST API speaks (<c>smp.rest.type</c> of phoss-SMP).</summary>
public enum SmpRestType
{
    /// <summary>Peppol SMP 1 (ID <c>peppol</c>, the default).</summary>
    Peppol,

    /// <summary>OASIS BDXR SMP 1 (ID <c>bdxr</c>).</summary>
    Bdxr1,

    /// <summary>OASIS BDXR SMP 2 (ID <c>bdxr2</c>); its query paths start with <c>bdxr-smp-2/</c>.</summary>
    Bdxr2,
}

/// <summary>IDs and properties of <see cref="SmpRestType"/>.</summary>
public static class SmpRestTypes
{
    /// <summary>The ID of the type, as in the configuration of phoss-SMP.</summary>
    public static string GetId(this SmpRestType type) => type switch
    {
        SmpRestType.Peppol => "peppol",
        SmpRestType.Bdxr1 => "bdxr",
        SmpRestType.Bdxr2 => "bdxr2",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    /// <summary>The type of the ID (ignoring case), or <c>null</c>.</summary>
    public static SmpRestType? FromId(string? id)
    {
        foreach (var type in Enum.GetValues<SmpRestType>())
        {
            if (string.Equals(type.GetId(), id?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return type;
            }
        }

        return null;
    }

    /// <summary>The prefix of the query paths: <c>bdxr-smp-2/</c> for OASIS BDXR SMP 2, else empty.</summary>
    public static string GetQueryPathPrefix(this SmpRestType type) => type == SmpRestType.Bdxr2 ? "bdxr-smp-2/" : string.Empty;

    /// <summary>Whether the type has the CompleteServiceGroup query (not OASIS BDXR SMP 2).</summary>
    public static bool HasCompleteServiceGroup(this SmpRestType type) => type != SmpRestType.Bdxr2;
}

/// <summary>Options of the XML of the responses.</summary>
public sealed record SmpXmlOptions
{
    /// <summary>The default of <see cref="Bdxr2CertificateMimeCode"/>.</summary>
    public const string DefaultBdxr2CertificateMimeCode = "application/base64";

    /// <summary>The default of <see cref="Bdxr2CertificateTypeCode"/>.</summary>
    public const string DefaultBdxr2CertificateTypeCode = "bdxr-as4-signing-encryption";

    /// <summary>The <c>mimeCode</c> of certificates in OASIS BDXR SMP 2 (<c>smp.bdxr2.certificate.mimecode</c>).</summary>
    public string Bdxr2CertificateMimeCode { get; init; } = DefaultBdxr2CertificateMimeCode;

    /// <summary>The <c>TypeCode</c> of certificates in OASIS BDXR SMP 2 (<c>smp.bdxr2.certificate.typecode</c>).</summary>
    public string Bdxr2CertificateTypeCode { get; init; } = DefaultBdxr2CertificateTypeCode;

    /// <summary>The time zone of the days of certificates in OASIS BDXR SMP 2.</summary>
    public SmpTimeZone TimeZone { get; init; } = SmpTimeZone.Utc;

    /// <summary>
    /// The OIB number of the Access Point (<c>smp.hredelivery.accesspointoib</c>) for the extension of the Croatian
    /// eDelivery, which then replaces those of the service metadata of OASIS BDXR SMP 1; <c>null</c> = not used.
    /// </summary>
    public string? HrAccessPointOib { get; init; }
}

/// <summary>Namespaces of the SMP specifications.</summary>
public static class SmpNamespaces
{
    /// <summary>Peppol SMP 1.</summary>
    public static readonly XNamespace PeppolSmp = "http://busdox.org/serviceMetadata/publishing/1.0/";

    /// <summary>The extension of the Croatian eDelivery.</summary>
    public static readonly XNamespace HrExtension = "http://porezna-uprava.hr/mps/extension";

    /// <summary>Peppol identifiers 1.</summary>
    public static readonly XNamespace PeppolIds = "http://busdox.org/transport/identifiers/1.0/";

    /// <summary>WS-Addressing.</summary>
    public static readonly XNamespace Wsa = "http://www.w3.org/2005/08/addressing";

    /// <summary>XML digital signature.</summary>
    public static readonly XNamespace Ds = "http://www.w3.org/2000/09/xmldsig#";

    /// <summary>OASIS BDXR SMP 1.</summary>
    public static readonly XNamespace Bdxr1 = "http://docs.oasis-open.org/bdxr/ns/SMP/2016/05";

    /// <summary>OASIS BDXR SMP 2 ServiceGroup.</summary>
    public static readonly XNamespace Bdxr2ServiceGroup = "http://docs.oasis-open.org/bdxr/ns/SMP/2/ServiceGroup";

    /// <summary>OASIS BDXR SMP 2 ServiceMetadata.</summary>
    public static readonly XNamespace Bdxr2ServiceMetadata = "http://docs.oasis-open.org/bdxr/ns/SMP/2/ServiceMetadata";

    /// <summary>OASIS BDXR SMP 2 aggregate components.</summary>
    public static readonly XNamespace Bdxr2Aggregate = "http://docs.oasis-open.org/bdxr/ns/SMP/2/AggregateComponents";

    /// <summary>OASIS BDXR SMP 2 basic components.</summary>
    public static readonly XNamespace Bdxr2Basic = "http://docs.oasis-open.org/bdxr/ns/SMP/2/BasicComponents";

    /// <summary>OASIS BDXR SMP 2 extension components.</summary>
    public static readonly XNamespace Bdxr2Extension = "http://docs.oasis-open.org/bdxr/ns/SMP/2/ExtensionComponents";

    /// <summary>Peppol Directory business card version 3 (2018-06-21).</summary>
    public static readonly XNamespace BusinessCard = "http://www.peppol.eu/schema/pd/businesscard/20180621/";
}

/// <summary>
/// Writes the XML documents of the public REST API of the three SMP specifications from <see cref="SmpPublicParticipant"/>,
/// element by element as phoss-SMP writes them.
/// </summary>
public static partial class SmpXmlWriter
{
    /// <summary>The ServiceGroup with the references to all document types with endpoints and all redirects.</summary>
    /// <param name="type">The specification.</param>
    /// <param name="participant">The participant.</param>
    /// <param name="serviceMetadataHref">The URL of the ServiceMetadata of a document type (not used by OASIS BDXR SMP 2).</param>
    public static XDocument ServiceGroup(SmpRestType type, SmpPublicParticipant participant, Func<DocumentTypeIdentifier, string> serviceMetadataHref)
    {
        ArgumentNullException.ThrowIfNull(participant);
        ArgumentNullException.ThrowIfNull(serviceMetadataHref);

        // first the document types with endpoints, then all redirects (as phoss-SMP)
        var referenced = participant.ServiceInformation.Where(x => x.TotalEndpointCount > 0).Select(x => x.DocumentTypeId)
            .Concat(participant.Redirects.Select(x => x.DocumentTypeId)).ToList();
        return type switch
        {
            SmpRestType.Peppol => new XDocument(PeppolServiceGroup(participant, referenced, serviceMetadataHref)),
            SmpRestType.Bdxr1 => new XDocument(Bdxr1ServiceGroup(participant, referenced, serviceMetadataHref)),
            SmpRestType.Bdxr2 => new XDocument(Bdxr2ServiceGroup(participant, referenced)),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
        };
    }

    /// <summary>
    /// The unsigned SignedServiceMetadata (Peppol, OASIS BDXR SMP 1) or ServiceMetadata (OASIS BDXR SMP 2) of the
    /// document type: its redirect, else its service information. <c>null</c> when there is neither or no endpoint.
    /// </summary>
    public static XDocument? ServiceMetadata(SmpRestType type, SmpPublicParticipant participant, DocumentTypeIdentifier documentTypeId, SmpXmlOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(participant);
        ArgumentNullException.ThrowIfNull(documentTypeId);
        options ??= new SmpXmlOptions();

        // first the redirect, then the service information (as phoss-SMP)
        XElement? metadata;
        if (participant.GetRedirect(documentTypeId) is { } redirect)
        {
            metadata = type switch
            {
                SmpRestType.Peppol => PeppolRedirect(redirect),
                SmpRestType.Bdxr1 => Bdxr1Redirect(participant, redirect, options),
                SmpRestType.Bdxr2 => Bdxr2Redirect(participant, redirect, options),
                _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
            };
        }
        else
        {
            var info = participant.GetServiceInformation(documentTypeId);
            metadata = info is null ? null : type switch
            {
                SmpRestType.Peppol => PeppolServiceInformation(participant, info),
                SmpRestType.Bdxr1 => Bdxr1ServiceInformation(participant, info, options),
                SmpRestType.Bdxr2 => Bdxr2ServiceMetadata(participant, info, options),
                _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
            };
        }

        if (metadata is null)
        {
            return null;
        }

        return type switch
        {
            SmpRestType.Peppol => new XDocument(new XElement(
                SmpNamespaces.PeppolSmp + "SignedServiceMetadata", PeppolNamespaceDeclarations(), metadata)),
            SmpRestType.Bdxr1 => new XDocument(new XElement(SmpNamespaces.Bdxr1 + "SignedServiceMetadata", Bdxr1NamespaceDeclarations(), metadata)),
            _ => new XDocument(metadata),
        };
    }

    /// <summary>
    /// The CompleteServiceGroup: the ServiceGroup and the ServiceMetadata of every document type with endpoints (Peppol
    /// and OASIS BDXR SMP 1 only).
    /// </summary>
    public static XDocument CompleteServiceGroup(SmpRestType type, SmpPublicParticipant participant, Func<DocumentTypeIdentifier, string> serviceMetadataHref)
    {
        ArgumentNullException.ThrowIfNull(participant);
        if (!type.HasCompleteServiceGroup())
        {
            throw new NotSupportedException("OASIS BDXR SMP 2 has no CompleteServiceGroup");
        }

        var serviceGroup = ServiceGroup(type, participant, serviceMetadataHref).Root!;
        var ns = type == SmpRestType.Peppol ? SmpNamespaces.PeppolSmp : SmpNamespaces.Bdxr1;
        serviceGroup.Attributes().Where(a => a.IsNamespaceDeclaration).Remove();
        var metadata = participant.ServiceInformation
            .Select(info => type == SmpRestType.Peppol ? PeppolServiceInformation(participant, info) : Bdxr1ServiceInformation(participant, info))
            .OfType<XElement>();
        return new XDocument(new XElement(
            ns + "CompleteServiceGroup",
            type == SmpRestType.Peppol ? PeppolNamespaceDeclarations() : Bdxr1NamespaceDeclarations(),
            serviceGroup,
            metadata));
    }

    /// <summary>The business card in the Peppol Directory format version 3.</summary>
    public static XDocument BusinessCard(ParticipantIdentifier participantId, SmpPublicBusinessCard businessCard)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        ArgumentNullException.ThrowIfNull(businessCard);
        var ns = SmpNamespaces.BusinessCard;
        return new XDocument(new XElement(
            ns + "BusinessCard",
            new XElement(ns + "ParticipantIdentifier", new XAttribute("scheme", participantId.Scheme), participantId.Value),
            businessCard.Entities.Select(e => new XElement(
                ns + "BusinessEntity",
                e.RegistrationDate is { } date ? new XAttribute("registrationDate", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) : null,
                e.Names.Select(n => new XElement(ns + "Name", n.LanguageCode is null ? null : new XAttribute("language", n.LanguageCode), n.Name)),
                new XElement(ns + "CountryCode", e.CountryCode),
                string.IsNullOrEmpty(e.GeographicalInformation) ? null : new XElement(ns + "GeographicalInformation", e.GeographicalInformation),
                e.Identifiers.Select(i => new XElement(ns + "Identifier", new XAttribute("scheme", i.Scheme), i.Value)),
                e.WebsiteUris.Select(u => new XElement(ns + "WebsiteURI", u)),
                e.Contacts.Select(c => new XElement(
                    ns + "Contact",
                    Optional(ns + "Type", c.Type),
                    Optional(ns + "Name", c.Name),
                    Optional(ns + "PhoneNumber", c.PhoneNumber),
                    Optional(ns + "Email", c.Email))),
                string.IsNullOrEmpty(e.AdditionalInformation) ? null : new XElement(ns + "AdditionalInformation", e.AdditionalInformation)))));
    }

    /// <summary>The ServiceGroupReferenceList with the URLs of the service groups (Peppol and OASIS BDXR SMP 1).</summary>
    public static XDocument ServiceGroupReferenceList(SmpRestType type, IEnumerable<string> serviceGroupHrefs)
    {
        ArgumentNullException.ThrowIfNull(serviceGroupHrefs);
        var ns = type switch
        {
            SmpRestType.Peppol => SmpNamespaces.PeppolSmp,
            SmpRestType.Bdxr1 => SmpNamespaces.Bdxr1,
            _ => throw new NotSupportedException("OASIS BDXR SMP 2 has no ServiceGroupReferenceList"),
        };
        return new XDocument(new XElement(
            ns + "ServiceGroupReferenceList",
            type == SmpRestType.Peppol ? PeppolNamespaceDeclarations() : Bdxr1NamespaceDeclarations(),
            serviceGroupHrefs.Select(h => new XElement(ns + "ServiceGroupReference", new XAttribute("href", h)))));
    }

    /// <summary>The UTF-8 bytes of the document with XML declaration and without indentation.</summary>
    public static byte[] ToBytes(XDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            Indent = false,
            NewLineHandling = NewLineHandling.Entitize,
        }))
        {
            document.Save(writer);
        }

        return stream.ToArray();
    }

    // ---- Peppol SMP 1

    private static object[] PeppolNamespaceDeclarations() =>
    [
        new XAttribute(XNamespace.Xmlns + "smp", SmpNamespaces.PeppolSmp),
        new XAttribute(XNamespace.Xmlns + "id", SmpNamespaces.PeppolIds),
        new XAttribute(XNamespace.Xmlns + "wsa", SmpNamespaces.Wsa),
    ];

    private static XElement PeppolId(string name, ISmpIdentifier id)
        => new(SmpNamespaces.PeppolIds + name, string.IsNullOrEmpty(id.Scheme) ? null : new XAttribute("scheme", id.Scheme), id.Value);

    private static XElement? PeppolExtension(string? extension)
        => SmpExtensionList.Of(extension) is { IsEmpty: false } list && list.Extensions[0].Any is { } any
            ? new XElement(SmpNamespaces.PeppolSmp + "Extension", new XElement(any))
            : null;

    private static XElement PeppolServiceGroup(SmpPublicParticipant participant, List<DocumentTypeIdentifier> referenced, Func<DocumentTypeIdentifier, string> href)
    {
        var ns = SmpNamespaces.PeppolSmp;
        return new XElement(
            ns + "ServiceGroup",
            PeppolNamespaceDeclarations(),
            PeppolId("ParticipantIdentifier", participant.ParticipantId),
            new XElement(ns + "ServiceMetadataReferenceCollection", referenced.Select(d => new XElement(ns + "ServiceMetadataReference", new XAttribute("href", href(d))))),
            PeppolExtension(participant.Extension));
    }

    private static XElement? PeppolServiceInformation(SmpPublicParticipant participant, SmpPublicServiceInformation info)
    {
        var ns = SmpNamespaces.PeppolSmp;

        // ProcessList needs at least one process, a ServiceEndpointList at least one endpoint
        var processes = info.Processes.Where(p => p.Endpoints.Count > 0).Select(p => new XElement(
            ns + "Process",
            PeppolId("ProcessIdentifier", p.ProcessId),
            new XElement(ns + "ServiceEndpointList", p.Endpoints.Select(PeppolEndpoint)),
            PeppolExtension(p.Extension))).ToList();
        if (processes.Count == 0)
        {
            return null;
        }

        return new XElement(
            ns + "ServiceMetadata",
            new XElement(
                ns + "ServiceInformation",
                PeppolId("ParticipantIdentifier", participant.ParticipantId),
                PeppolId("DocumentIdentifier", info.DocumentTypeId),
                new XElement(ns + "ProcessList", processes),
                PeppolExtension(info.Extension)));
    }

    private static XElement PeppolEndpoint(SmpPublicEndpoint endpoint)
    {
        var ns = SmpNamespaces.PeppolSmp;
        return new XElement(
            ns + "Endpoint",
            new XAttribute("transportProfile", endpoint.TransportProfile),
            new XElement(SmpNamespaces.Wsa + "EndpointReference", new XElement(SmpNamespaces.Wsa + "Address", endpoint.EndpointReference ?? string.Empty)),
            new XElement(ns + "RequireBusinessLevelSignature", endpoint.RequireBusinessLevelSignature ? "true" : "false"),
            Optional(ns + "MinimumAuthenticationLevel", endpoint.MinimumAuthenticationLevel),
            endpoint.ServiceActivation is { } from ? new XElement(ns + "ServiceActivationDate", FormatDateTime(from)) : null,
            endpoint.ServiceExpiration is { } to ? new XElement(ns + "ServiceExpirationDate", FormatDateTime(to)) : null,

            // without BEGIN/END lines, lines split with \n only (for .NET clients, as phoss-SMP)
            // mandatory in the schema: empty when not set
            new XElement(ns + "Certificate", GetRfc1421CompliantString(endpoint.Certificate) ?? string.Empty),
            new XElement(ns + "ServiceDescription", endpoint.ServiceDescription ?? string.Empty),
            new XElement(ns + "TechnicalContactUrl", endpoint.TechnicalContactUrl ?? string.Empty),
            string.IsNullOrEmpty(endpoint.TechnicalInformationUrl) ? null : new XElement(ns + "TechnicalInformationUrl", endpoint.TechnicalInformationUrl),
            PeppolExtension(endpoint.Extension));
    }

    private static XElement PeppolRedirect(SmpPublicRedirect redirect)
    {
        var ns = SmpNamespaces.PeppolSmp;
        return new XElement(
            ns + "ServiceMetadata",
            new XElement(
                ns + "Redirect",
                new XAttribute("href", GetPercentEncodedUrl(redirect.TargetHref)),
                new XElement(ns + "CertificateUID", redirect.SubjectUniqueIdentifier ?? string.Empty),
                PeppolExtension(redirect.Extension)));
    }

    // ---- OASIS BDXR SMP 1

    private static object[] Bdxr1NamespaceDeclarations() => [new XAttribute(XNamespace.Xmlns + "bdxr", SmpNamespaces.Bdxr1)];

    private static XElement Bdxr1Id(string name, ISmpIdentifier id)
        => new(SmpNamespaces.Bdxr1 + name, string.IsNullOrEmpty(id.Scheme) ? null : new XAttribute("scheme", id.Scheme), id.Value);

    private static IEnumerable<XElement> Bdxr1Extensions(string? extension)
    {
        // the schema requires the content: an extension without it is left out
        var ns = SmpNamespaces.Bdxr1;
        return SmpExtensionList.Of(extension).Extensions.Where(e => e.Any is not null).Select(e => new XElement(
            ns + "Extension",
            Optional(ns + "ExtensionID", e.ExtensionId),
            Optional(ns + "ExtensionName", e.ExtensionName),
            Optional(ns + "ExtensionAgencyID", e.ExtensionAgencyId),
            Optional(ns + "ExtensionAgencyName", e.ExtensionAgencyName),
            Optional(ns + "ExtensionAgencyURI", e.ExtensionAgencyUri),
            Optional(ns + "ExtensionVersionID", e.ExtensionVersionId),
            Optional(ns + "ExtensionURI", e.ExtensionUri),
            Optional(ns + "ExtensionReasonCode", e.ExtensionReasonCode),
            Optional(ns + "ExtensionReason", e.ExtensionReason),
            new XElement(e.Any!)));
    }

    private static XElement Bdxr1ServiceGroup(SmpPublicParticipant participant, List<DocumentTypeIdentifier> referenced, Func<DocumentTypeIdentifier, string> href)
    {
        var ns = SmpNamespaces.Bdxr1;
        return new XElement(
            ns + "ServiceGroup",
            Bdxr1NamespaceDeclarations(),
            Bdxr1Id("ParticipantIdentifier", participant.ParticipantId),
            new XElement(ns + "ServiceMetadataReferenceCollection", referenced.Select(d => new XElement(ns + "ServiceMetadataReference", new XAttribute("href", href(d))))),
            Bdxr1Extensions(participant.Extension));
    }

    // as phoss-SMP: instead of what is saved, and nothing for a participant without an OIB number
    private static IEnumerable<XElement> HrExtension(SmpPublicParticipant participant, string accessPointOib)
    {
        const string Prefix = "9934:";
        var oib = participant.HrOib ?? (participant.ParticipantValue.StartsWith(Prefix, StringComparison.Ordinal) ? participant.ParticipantValue[Prefix.Length..] : null);
        if (oib is null)
        {
            return [];
        }

        var ns = SmpNamespaces.Bdxr1;
        var hr = SmpNamespaces.HrExtension;
        return
        [
            new XElement(
                ns + "Extension",
                new XElement(ns + "ExtensionID", "eRacunParticipantData"),
                new XElement(hr + "HRMPS", new XAttribute(XNamespace.Xmlns + "hrext", hr), new XElement(hr + "ParticipantOIB", oib), new XElement(hr + "AccessPointOIB", accessPointOib))),
        ];
    }

    private static XElement? Bdxr1ServiceInformation(SmpPublicParticipant participant, SmpPublicServiceInformation info, SmpXmlOptions? options = null)
    {
        var ns = SmpNamespaces.Bdxr1;
        var processes = info.Processes.Where(p => p.Endpoints.Count > 0).Select(p => new XElement(
            ns + "Process",
            Bdxr1Id("ProcessIdentifier", p.ProcessId),
            new XElement(ns + "ServiceEndpointList", p.Endpoints.Select(Bdxr1Endpoint)),
            Bdxr1Extensions(p.Extension))).ToList();
        if (processes.Count == 0)
        {
            return null;
        }

        return new XElement(
            ns + "ServiceMetadata",
            new XElement(
                ns + "ServiceInformation",
                Bdxr1Id("ParticipantIdentifier", participant.ParticipantId),
                Bdxr1Id("DocumentIdentifier", info.DocumentTypeId),
                new XElement(ns + "ProcessList", processes),
                options?.HrAccessPointOib is { } oib ? HrExtension(participant, oib) : Bdxr1Extensions(info.Extension)));
    }

    private static XElement Bdxr1Endpoint(SmpPublicEndpoint endpoint)
    {
        var ns = SmpNamespaces.Bdxr1;
        var certificate = DecodeCertificateBytes(endpoint.Certificate);
        return new XElement(
            ns + "Endpoint",
            new XAttribute("transportProfile", endpoint.TransportProfile),
            new XElement(ns + "EndpointURI", endpoint.EndpointReference ?? string.Empty),
            new XElement(ns + "RequireBusinessLevelSignature", endpoint.RequireBusinessLevelSignature ? "true" : "false"),
            Optional(ns + "MinimumAuthenticationLevel", endpoint.MinimumAuthenticationLevel),
            endpoint.ServiceActivation is { } from ? new XElement(ns + "ServiceActivationDate", FormatDateTime(from)) : null,
            endpoint.ServiceExpiration is { } to ? new XElement(ns + "ServiceExpirationDate", FormatDateTime(to)) : null,
            // mandatory in the schema: empty when not set
            new XElement(ns + "Certificate", certificate is null ? string.Empty : Convert.ToBase64String(certificate)),
            new XElement(ns + "ServiceDescription", endpoint.ServiceDescription ?? string.Empty),
            new XElement(ns + "TechnicalContactUrl", endpoint.TechnicalContactUrl ?? string.Empty),
            Optional(ns + "TechnicalInformationUrl", endpoint.TechnicalInformationUrl),
            Bdxr1Extensions(endpoint.Extension));
    }

    private static XElement Bdxr1Redirect(SmpPublicParticipant participant, SmpPublicRedirect redirect, SmpXmlOptions options)
    {
        var ns = SmpNamespaces.Bdxr1;
        return new XElement(
            ns + "ServiceMetadata",
            new XElement(
                ns + "Redirect",
                new XAttribute("href", GetPercentEncodedUrl(redirect.TargetHref)),
                new XElement(ns + "CertificateUID", redirect.SubjectUniqueIdentifier ?? string.Empty),
                options.HrAccessPointOib is { } oib ? HrExtension(participant, oib) : Bdxr1Extensions(redirect.Extension)));
    }

    // ---- OASIS BDXR SMP 2

    private static object[] Bdxr2NamespaceDeclarations() =>
    [
        new XAttribute(XNamespace.Xmlns + "cac", SmpNamespaces.Bdxr2Aggregate),
        new XAttribute(XNamespace.Xmlns + "cbc", SmpNamespaces.Bdxr2Basic),
        new XAttribute(XNamespace.Xmlns + "ext", SmpNamespaces.Bdxr2Extension),
    ];

    private static XElement Bdxr2Id(string name, ISmpIdentifier id)
        => new(SmpNamespaces.Bdxr2Basic + name, string.IsNullOrEmpty(id.Scheme) ? null : new XAttribute("schemeID", id.Scheme), id.Value);

    private static XElement? Bdxr2Extensions(string? extension)
    {
        // the schema requires the content: an extension without it is left out
        var extensions = SmpExtensionList.Of(extension).Extensions.Where(e => e.Any is not null).ToList();
        if (extensions.Count == 0)
        {
            return null;
        }

        var ext = SmpNamespaces.Bdxr2Extension;
        return new XElement(
            ext + "SMPExtensions",
            extensions.Select(e => new XElement(
                ext + "SMPExtension",
                Optional(SmpNamespaces.Bdxr2Basic + "ID", e.ExtensionId),
                Optional(ext + "Name", e.ExtensionName),
                Optional(ext + "ExtensionAgencyID", e.ExtensionAgencyId),
                Optional(ext + "ExtensionAgencyName", e.ExtensionAgencyName),
                Optional(ext + "ExtensionVersionID", e.ExtensionVersionId),
                Optional(ext + "ExtensionAgencyURI", e.ExtensionAgencyUri),
                Optional(ext + "ExtensionURI", e.ExtensionUri),
                Optional(ext + "ExtensionReasonCode", e.ExtensionReasonCode),
                Optional(ext + "ExtensionReason", e.ExtensionReason),
                new XElement(ext + "ExtensionContent", new XElement(e.Any!)))));
    }

    private static XElement Bdxr2ServiceGroup(SmpPublicParticipant participant, List<DocumentTypeIdentifier> referenced)
    {
        var cbc = SmpNamespaces.Bdxr2Basic;
        return new XElement(
            SmpNamespaces.Bdxr2ServiceGroup + "ServiceGroup",
            new XAttribute("xmlns", SmpNamespaces.Bdxr2ServiceGroup.NamespaceName),
            Bdxr2NamespaceDeclarations(),
            Bdxr2Extensions(participant.Extension),
            new XElement(cbc + "SMPVersionID", "2.0"),
            Bdxr2Id("ParticipantID", participant.ParticipantId),
            referenced.Select(d => new XElement(SmpNamespaces.Bdxr2Aggregate + "ServiceReference", Bdxr2Id("ID", d))));
    }

    private static XElement Bdxr2MetadataRoot(SmpPublicParticipant participant, DocumentTypeIdentifier documentTypeId, string? extension, IEnumerable<XElement> processMetadata)
        => new(
            SmpNamespaces.Bdxr2ServiceMetadata + "ServiceMetadata",
            new XAttribute("xmlns", SmpNamespaces.Bdxr2ServiceMetadata.NamespaceName),
            Bdxr2NamespaceDeclarations(),
            Bdxr2Extensions(extension),
            new XElement(SmpNamespaces.Bdxr2Basic + "SMPVersionID", "2.0"),
            Bdxr2Id("ID", documentTypeId),
            Bdxr2Id("ParticipantID", participant.ParticipantId),
            processMetadata);

    private static XElement? Bdxr2ServiceMetadata(SmpPublicParticipant participant, SmpPublicServiceInformation info, SmpXmlOptions options)
    {
        var cac = SmpNamespaces.Bdxr2Aggregate;
        var processes = info.Processes.Where(p => p.Endpoints.Count > 0).Select(p => new XElement(
            cac + "ProcessMetadata",
            Bdxr2Extensions(p.Extension),
            new XElement(cac + "Process", Bdxr2Id("ID", p.ProcessId)),
            p.Endpoints.Select(e => Bdxr2Endpoint(e, options)))).ToList();
        return processes.Count == 0 ? null : Bdxr2MetadataRoot(participant, info.DocumentTypeId, info.Extension, processes);
    }

    private static XElement Bdxr2Endpoint(SmpPublicEndpoint endpoint, SmpXmlOptions options)
    {
        var cbc = SmpNamespaces.Bdxr2Basic;
        return new XElement(
            SmpNamespaces.Bdxr2Aggregate + "Endpoint",
            Bdxr2Extensions(endpoint.Extension),
            new XElement(cbc + "TransportProfileID", endpoint.TransportProfile),
            string.IsNullOrEmpty(endpoint.ServiceDescription) ? null : new XElement(cbc + "Description", endpoint.ServiceDescription),
            string.IsNullOrEmpty(endpoint.TechnicalContactUrl) ? null : new XElement(cbc + "Contact", endpoint.TechnicalContactUrl),
            string.IsNullOrEmpty(endpoint.EndpointReference) ? null : new XElement(cbc + "AddressURI", endpoint.EndpointReference),
            endpoint.ServiceActivation is { } from ? new XElement(cbc + "ActivationDate", FormatLocalDate(from)) : null,
            endpoint.ServiceExpiration is { } to ? new XElement(cbc + "ExpirationDate", FormatLocalDate(to)) : null,
            Bdxr2Certificate(endpoint.Certificate, options));
    }

    private static XElement? Bdxr2Certificate(string? certificate, SmpXmlOptions options)
    {
        var bytes = DecodeCertificateBytes(certificate);
        if (bytes is null)
        {
            return null;
        }

        X509Certificate2 x509;
        try
        {
            x509 = X509CertificateLoader.LoadCertificate(bytes);
        }
        catch (CryptographicException)
        {
            return null;
        }

        using (x509)
        {
            var cbc = SmpNamespaces.Bdxr2Basic;
            return new XElement(
                SmpNamespaces.Bdxr2Aggregate + "Certificate",
                new XElement(cbc + "TypeCode", options.Bdxr2CertificateTypeCode),
                new XElement(cbc + "ActivationDate", FormatDateOfCertificate(x509.NotBefore, options.TimeZone)),
                new XElement(cbc + "ExpirationDate", FormatDateOfCertificate(x509.NotAfter, options.TimeZone)),
                new XElement(cbc + "ContentBinaryObject", new XAttribute("mimeCode", options.Bdxr2CertificateMimeCode), Convert.ToBase64String(x509.RawData)));
        }
    }

    private static XElement Bdxr2Redirect(SmpPublicParticipant participant, SmpPublicRedirect redirect, SmpXmlOptions options)
    {
        var cac = SmpNamespaces.Bdxr2Aggregate;
        return Bdxr2MetadataRoot(
            participant,
            redirect.DocumentTypeId,
            redirect.Extension,
            [new XElement(
                cac + "ProcessMetadata",
                new XElement(
                    cac + "Redirect",
                    new XElement(SmpNamespaces.Bdxr2Basic + "PublisherURI", redirect.TargetHref),
                    Bdxr2Certificate(redirect.Certificate, options)))]);
    }

    // ---- helpers

    private static XElement? Optional(XName name, string? value) => value is null ? null : new XElement(name, value);

    /// <summary>An <c>xs:dateTime</c> as JAXB writes an offset date time: <c>Z</c> for UTC, fractions only when set.</summary>
    public static string FormatDateTime(DateTimeOffset value)
    {
        var text = value.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture).TrimEnd('.');
        return text + (value.Offset == TimeSpan.Zero ? "Z" : value.ToString("zzz", CultureInfo.InvariantCulture));
    }

    // the local date of the offset date time, as phoss-SMP takes it for OASIS BDXR SMP 2
    private static string FormatLocalDate(DateTimeOffset value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string FormatDateOfCertificate(DateTime value, SmpTimeZone zone)
    {
        var time = zone.Convert(value.ToUniversalTime());
        return time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + (time.Offset == TimeSpan.Zero ? "Z" : time.ToString("zzz", CultureInfo.InvariantCulture));
    }

    /// <summary>The Base64 of a certificate (PEM or plain) without BEGIN/END lines and whitespace, or <c>null</c> when empty.</summary>
    public static string? GetWithoutPemHeader(string? certificate)
    {
        if (string.IsNullOrWhiteSpace(certificate))
        {
            return null;
        }

        var text = certificate.Trim();
        const string Begin = "-----BEGIN CERTIFICATE-----";
        const string End = "-----END CERTIFICATE-----";
        if (text.StartsWith(Begin, StringComparison.Ordinal))
        {
            text = text[Begin.Length..];
        }

        if (text.EndsWith(End, StringComparison.Ordinal))
        {
            text = text[..^End.Length];
        }

        var ret = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (!char.IsWhiteSpace(c))
            {
                ret.Append(c);
            }
        }

        return ret.Length == 0 ? null : ret.ToString();
    }

    /// <summary>The certificate in lines of 64 characters separated by <c>\n</c>, without BEGIN/END lines, or <c>null</c>.</summary>
    public static string? GetRfc1421CompliantString(string? certificate)
    {
        var plain = GetWithoutPemHeader(certificate);
        if (plain is null)
        {
            return null;
        }

        return string.Join('\n', plain.Chunk(64).Select(c => new string(c)));
    }

    /// <summary>The DER bytes of a certificate (PEM or plain Base64), or <c>null</c> when empty or not Base64.</summary>
    public static byte[]? DecodeCertificateBytes(string? certificate)
    {
        var plain = GetWithoutPemHeader(certificate);
        if (plain is null)
        {
            return null;
        }

        try
        {
            return Convert.FromBase64String(plain);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// The URL with each path segment after the host percent encoded (decoded first, so that nothing is encoded twice),
    /// the query kept, as phoss-SMP writes the <c>href</c> of a redirect. A URL without <c>scheme://</c> stays as it is.
    /// </summary>
    public static string GetPercentEncodedUrl(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        var match = ProtocolRegex().Match(url);
        if (!match.Success)
        {
            return url;
        }

        var protocol = match.Value;
        var pathRest = url[protocol.Length..];
        var query = string.Empty;
        var queryIndex = pathRest.IndexOf('?');
        if (queryIndex >= 0)
        {
            query = pathRest[queryIndex..];
            pathRest = pathRest[..queryIndex];
        }

        var ret = new StringBuilder(pathRest.Length * 2);
        var first = true;
        foreach (var part in pathRest.Split('/'))
        {
            if (first)
            {
                // the host, with or without port, is never encoded
                ret.Append(part).Append('/');
                first = false;
            }
            else if (part.Length > 0)
            {
                // a plus in a path is a plus, so it becomes %2B
                var decoded = SmpUrlCoder.DecodePath(part);
                ret.Append(SmpUrlCoder.Encode(decoded ?? part)).Append('/');
            }
        }

        if (!pathRest.EndsWith('/'))
        {
            ret.Length--;
        }

        return protocol + ret + query;
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9+.-]*://")]
    private static partial Regex ProtocolRegex();
}
