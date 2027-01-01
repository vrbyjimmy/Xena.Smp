// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Xena.Smp.Domain;
using Xena.Smp.Extensions;

namespace Xena.Smp.Publishing;

/// <summary>An identifier as written in a request, not yet made by the identifier factory.</summary>
public sealed record SmpXmlIdentifier(string? Scheme, string? Value);

/// <summary>A service group of a request (PUT of a service group).</summary>
public sealed record SmpServiceGroupPayload(SmpXmlIdentifier? ParticipantId, string? Extension);

/// <summary>An endpoint of a request; the certificate is the text as stored (Base64, or PEM as sent).</summary>
public sealed class SmpEndpointPayload
{
    /// <summary>The transport profile.</summary>
    public string? TransportProfile { get; init; }

    /// <summary>The URL, or <c>accesspoint:name</c> for an Access Point.</summary>
    public string? EndpointReference { get; init; }

    /// <summary>Whether a business level signature is required.</summary>
    public bool RequireBusinessLevelSignature { get; init; }

    /// <summary>The minimum authentication level.</summary>
    public string? MinimumAuthenticationLevel { get; init; }

    /// <summary>The start of the validity.</summary>
    public DateTimeOffset? ServiceActivation { get; init; }

    /// <summary>The end of the validity.</summary>
    public DateTimeOffset? ServiceExpiration { get; init; }

    /// <summary>The certificate.</summary>
    public string? Certificate { get; init; }

    /// <summary>The service description.</summary>
    public string? ServiceDescription { get; init; }

    /// <summary>The technical contact URL.</summary>
    public string? TechnicalContactUrl { get; init; }

    /// <summary>The technical information URL.</summary>
    public string? TechnicalInformationUrl { get; init; }

    /// <summary>The extensions as stored (JSON), or <c>null</c>.</summary>
    public string? Extension { get; init; }
}

/// <summary>A process of a request with its endpoints.</summary>
public sealed record SmpProcessPayload(SmpXmlIdentifier? ProcessId, IReadOnlyList<SmpEndpointPayload> Endpoints, string? Extension);

/// <summary>A redirect of a request.</summary>
public sealed record SmpRedirectPayload(string? Href, string? CertificateUid, string? Certificate, string? Extension);

/// <summary>
/// The service metadata of a request (PUT of a document type): a redirect, or service information with its processes.
/// OASIS BDXR SMP 2 is flattened: a process metadata of several processes gives each of them its endpoints.
/// </summary>
public sealed class SmpServiceMetadataPayload
{
    /// <summary>The participant of the service information (OASIS BDXR SMP 2: of the service metadata).</summary>
    public SmpXmlIdentifier? ParticipantId { get; init; }

    /// <summary>The document type of the service information (OASIS BDXR SMP 2: of the service metadata).</summary>
    public SmpXmlIdentifier? DocumentTypeId { get; init; }

    /// <summary>The redirect, or <c>null</c>.</summary>
    public SmpRedirectPayload? Redirect { get; init; }

    /// <summary>Whether service information (or endpoints) was sent.</summary>
    public bool HasServiceInformation { get; init; }

    /// <summary>The processes.</summary>
    public IReadOnlyList<SmpProcessPayload> Processes { get; init; } = [];

    /// <summary>The extensions of the service information as stored (JSON), or <c>null</c>.</summary>
    public string? Extension { get; init; }
}

/// <summary>A business card of a request, of any of the three versions of the Peppol Directory.</summary>
public sealed record SmpBusinessCardPayload(SmpXmlIdentifier? ParticipantId, IReadOnlyList<SmpBusinessCardEntity> Entities);

/// <summary>
/// Reads the XML documents of the write REST API (Peppol SMP 1, OASIS BDXR SMP 1 and 2, Peppol Directory business
/// cards). The documents of service groups, service metadata, OASIS BDXR SMP 2 endpoints and business cards are
/// validated against their schemas first; every reader throws <see cref="SmpBadRequestException"/> for an invalid one.
/// </summary>
public static partial class SmpXmlReader
{
    /// <summary>The namespaces of the business cards (Peppol Directory 2016-01-12, 2016-11-23 and 2018-06-21).</summary>
    public static readonly IReadOnlyList<XNamespace> BusinessCardNamespaces =
    [
        "http://www.peppol.eu/schema/pd/businesscard/20160112/",
        "http://www.peppol.eu/schema/pd/businesscard/20161123/",
        SmpNamespaces.BusinessCard,
    ];

    private static readonly XmlReaderSettings Settings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreProcessingInstructions = true,
        IgnoreComments = true,
    };

    /// <summary>
    /// How deep the elements of a payload may be nested: with what the answers put around it, less than the 65 levels
    /// that <c>SignedXml</c> signs.
    /// </summary>
    public const int MaxDepth = 50;

    /// <summary>How deep the XML of an extension may be nested, in every payload and in an import.</summary>
    public const int MaxExtensionDepth = 40;

    // OASIS BDXR SMP 2 gives each process of a group all endpoints of the group: a small document could make millions
    private const int MaxBdxr2Endpoints = 10_000;

    // and so with the size of all that the processes of a group share; in characters
    private const int MaxBdxr2SharedSize = 50_000_000;

    // no real document comes near; each extension looks through those above it
    private const int MaxAttributesPerElement = 100;
    private const int MaxPrefixLength = 100;
    private const int MaxNamespaceLength = 256;

    // what all extensions of a document together may get of the declarations above them, in characters as stored: many
    // small ones must not become gigabytes
    private const int MaxAddedDeclarationsLength = 5_000_000;

    /// <summary>Parses XML securely (no DTD, nothing resolved).</summary>
    /// <exception cref="SmpBadRequestException">It is not well-formed XML.</exception>
    public static XDocument Parse(ReadOnlyMemory<byte> bytes)
    {
        try
        {
            // the validation recurses once per level: a deep document would end the process with a stack overflow
            var array = bytes.ToArray();
            using (var depthReader = XmlReader.Create(new MemoryStream(array, false), Settings))
            {
                while (depthReader.Read())
                {
                    if (depthReader.Depth > MaxDepth)
                    {
                        throw new SmpBadRequestException($"The provided payload is nested deeper than {MaxDepth} levels");
                    }

                    if (depthReader.AttributeCount > MaxAttributesPerElement && depthReader.NodeType == XmlNodeType.Element)
                    {
                        throw new SmpBadRequestException($"An element of the provided payload has more than {MaxAttributesPerElement} attributes");
                    }

                    CheckDeclarations(depthReader);
                }
            }

            using var stream = new MemoryStream(array, false);
            using var reader = XmlReader.Create(stream, Settings);
            return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException ex)
        {
            throw new SmpBadRequestException("Failed to parse provided payload as XML", ex);
        }
    }

    // each extension gets those it uses: long ones would make many small extensions large
    private static void CheckDeclarations(XmlReader reader)
    {
        if (reader.NodeType != XmlNodeType.Element)
        {
            return;
        }

        while (reader.MoveToNextAttribute())
        {
            if (reader.NamespaceURI == XNamespace.Xmlns.NamespaceName && (reader.LocalName.Length > MaxPrefixLength || reader.Value.Length > MaxNamespaceLength))
            {
                throw new SmpBadRequestException($"A namespace of the provided payload has a prefix of more than {MaxPrefixLength} or a URI of more than {MaxNamespaceLength} characters");
            }
        }

        reader.MoveToElement();
    }

    /// <summary>The root element of a service group.</summary>
    public static XName GetServiceGroupName(SmpRestType type) => type switch
    {
        SmpRestType.Peppol => SmpNamespaces.PeppolSmp + "ServiceGroup",
        SmpRestType.Bdxr1 => SmpNamespaces.Bdxr1 + "ServiceGroup",
        _ => SmpNamespaces.Bdxr2ServiceGroup + "ServiceGroup",
    };

    /// <summary>The root element of service metadata.</summary>
    public static XName GetServiceMetadataName(SmpRestType type) => type switch
    {
        SmpRestType.Peppol => SmpNamespaces.PeppolSmp + "ServiceMetadata",
        SmpRestType.Bdxr1 => SmpNamespaces.Bdxr1 + "ServiceMetadata",
        _ => SmpNamespaces.Bdxr2ServiceMetadata + "ServiceMetadata",
    };

    /// <summary>The root element of a single endpoint.</summary>
    public static XName GetEndpointName(SmpRestType type) => type switch
    {
        SmpRestType.Peppol => SmpNamespaces.PeppolSmp + "Endpoint",
        SmpRestType.Bdxr1 => SmpNamespaces.Bdxr1 + "Endpoint",
        _ => SmpNamespaces.Bdxr2Aggregate + "Endpoint",
    };

    /// <summary>Reads a service group of the REST type.</summary>
    public static SmpServiceGroupPayload ReadServiceGroup(SmpRestType type, XDocument document)
    {
        var root = CheckRoot(document, GetServiceGroupName(type));
        Validate(document, "ServiceGroup");
        return type switch
        {
            SmpRestType.Peppol => new(Id(root.Element(SmpNamespaces.PeppolIds + "ParticipantIdentifier"), "scheme"), PeppolExtension(root)),
            SmpRestType.Bdxr1 => new(Id(root.Element(SmpNamespaces.Bdxr1 + "ParticipantIdentifier"), "scheme"), Bdxr1Extensions(root)),
            _ => new(Id(root.Element(SmpNamespaces.Bdxr2Basic + "ParticipantID"), "schemeID"), Bdxr2Extensions(root)),
        };
    }

    /// <summary>Reads service metadata of the REST type.</summary>
    public static SmpServiceMetadataPayload ReadServiceMetadata(SmpRestType type, XDocument document, SmpTimeZone? timeZone = null)
    {
        var zone = timeZone ?? SmpTimeZone.Utc;
        var root = CheckRoot(document, GetServiceMetadataName(type));
        Validate(document, "ServiceMetadata");
        return type switch
        {
            SmpRestType.Peppol => Smp1ServiceMetadata(root, SmpNamespaces.PeppolSmp, SmpNamespaces.PeppolIds, e => PeppolEndpoint(e, zone), PeppolExtension),
            SmpRestType.Bdxr1 => Smp1ServiceMetadata(root, SmpNamespaces.Bdxr1, SmpNamespaces.Bdxr1, e => Bdxr1Endpoint(e, zone), Bdxr1Extensions),
            _ => Bdxr2ServiceMetadata(root, zone),
        };
    }

    /// <summary>Reads a single endpoint of the REST type (the PUT of one endpoint of a process).</summary>
    public static SmpEndpointPayload ReadEndpoint(SmpRestType type, XDocument document, SmpTimeZone? timeZone = null)
    {
        var zone = timeZone ?? SmpTimeZone.Utc;
        var root = CheckRoot(document, GetEndpointName(type));
        switch (type)
        {
            case SmpRestType.Peppol:
                return PeppolEndpoint(root, zone);
            case SmpRestType.Bdxr1:
                return Bdxr1Endpoint(root, zone);
            default:
                // only OASIS BDXR SMP 2 declares the endpoint as an element of its own (as phoss-SMP, which validates only it)
                Validate(document, "Endpoint");
                return Bdxr2Endpoint(root, zone);
        }
    }

    /// <summary>Reads a business card of any of the three versions.</summary>
    public static SmpBusinessCardPayload ReadBusinessCard(XDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var root = document.Root;
        if (root is null || root.Name.LocalName != "BusinessCard" || !BusinessCardNamespaces.Contains(root.Name.Namespace))
        {
            throw new SmpBadRequestException("Failed to parse XML payload as BusinessCard.");
        }

        Validate(document, "BusinessCard");
        var ns = root.Name.Namespace;
        var entities = new List<SmpBusinessCardEntity>();
        foreach (var e in root.Elements(ns + "BusinessEntity"))
        {
            var entity = new SmpBusinessCardEntity
            {
                CountryCode = Text(e.Element(ns + "CountryCode")) ?? string.Empty,
                GeographicalInformation = Text(e.Element(ns + "GeographicalInformation")),
                AdditionalInformation = Text(e.Element(ns + "AdditionalInformation")),
                RegistrationDate = e.Attribute("registrationDate") is { } date ? ParseDate(date.Value) : null,
            };
            foreach (var name in e.Elements(ns + "Name"))
            {
                if (Text(name) is { } text)
                {
                    entity.Names.Add(new SmpBusinessCardName(text, NullIfEmpty(name.Attribute("language")?.Value.Trim())));
                }
            }

            foreach (var id in e.Elements(ns + "Identifier"))
            {
                entity.Identifiers.Add(new SmpBusinessCardIdentifier(id.Attribute("scheme")?.Value.Trim() ?? string.Empty, id.Value.Trim()));
            }

            entity.WebsiteUris.AddRange(e.Elements(ns + "WebsiteURI").Select(Text).OfType<string>());
            foreach (var contact in e.Elements(ns + "Contact"))
            {
                entity.Contacts.Add(new SmpBusinessCardContact(
                    Text(contact.Element(ns + "Type")),
                    Text(contact.Element(ns + "Name")),
                    Text(contact.Element(ns + "PhoneNumber")),
                    Text(contact.Element(ns + "Email"))));
            }

            entities.Add(entity);
        }

        return new SmpBusinessCardPayload(Id(root.Element(ns + "ParticipantIdentifier"), "scheme"), entities);
    }

    /// <summary>The OASIS extensions of an element as stored (JSON), or <c>null</c>.</summary>
    public static string? ReadExtensions(SmpRestType type, XElement parent)
    {
        ArgumentNullException.ThrowIfNull(parent);
        return type switch
        {
            SmpRestType.Peppol => PeppolExtension(parent),
            SmpRestType.Bdxr1 => Bdxr1Extensions(parent),
            _ => Bdxr2Extensions(parent),
        };
    }

    /// <summary>
    /// Reads an <c>xs:dateTime</c>, as a time of the zone; a text without a zone is a local time of it.
    /// </summary>
    public static DateTimeOffset? ParseDateTime(string? text, SmpTimeZone zone)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return SmpXmlText.TryParseDateTime(text, out var value, zone)
            ? zone.Convert(value)
            : throw new SmpBadRequestException($"'{text}' is not a valid date and time");
    }

    // ---- common

    private static XElement CheckRoot(XDocument document, XName expected)
    {
        ArgumentNullException.ThrowIfNull(document);
        var root = document.Root;
        if (root is null || root.Name != expected)
        {
            throw new SmpBadRequestException($"The provided payload is not an '{expected.LocalName}' element of the namespace URI '{expected.NamespaceName}'");
        }

        return root;
    }

    private static void Validate(XDocument document, string what)
    {
        var errors = SmpXmlSchemas.Validate(document);
        if (errors.Count > 0)
        {
            throw new SmpBadRequestException($"Failed to parse provided payload as {what}: {string.Join("; ", errors.Take(5))}");
        }
    }

    private static SmpXmlIdentifier? Id(XElement? element, string schemeAttribute)
        => element is null ? null : new SmpXmlIdentifier(element.Attribute(schemeAttribute)?.Value, element.Value);

    private static string? Text(XElement? element) => element is null ? null : NullIfEmpty(element.Value.Trim());

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private static bool ParseBool(XElement? element, bool defaultValue)
    {
        if (Text(element) is not { } text)
        {
            return defaultValue;
        }

        try
        {
            return XmlConvert.ToBoolean(text);
        }
        catch (FormatException ex)
        {
            throw new SmpBadRequestException($"'{text}' is not a valid boolean", ex);
        }
    }

    private static DateOnly? ParseDate(string? text)
    {
        var value = text?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        // an xs:date may end with a time zone
        if (value.Length > 10)
        {
            value = value[..10];
        }

        return DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : throw new SmpBadRequestException($"'{text}' is not a valid date");
    }

    /// <summary>An <c>xs:date</c> as the start of its day in the time zone of the SMP.</summary>
    private static DateTimeOffset? ParseDateAsDateTime(string? text, SmpTimeZone timeZone)
    {
        if (ParseDate(text) is not { } date)
        {
            return null;
        }

        var zone = text!.Trim()[10..];
        if (zone.Length != 0 && zone != "Z" && !TimeSpan.TryParseExact(zone.TrimStart('+', '-'), @"hh\:mm", CultureInfo.InvariantCulture, out _))
        {
            throw new SmpBadRequestException($"'{text}' is not a valid date");
        }

        // the day that was sent, whatever its zone: the dates are written back as the day in the zone of the SMP
        return timeZone.StartOf(date);
    }

    private static string? Base64(XElement? element)
    {
        if (Text(element) is not { } text)
        {
            return null;
        }

        try
        {
            // normalized: the decoded bytes encoded again, without line breaks
            return Convert.ToBase64String(Convert.FromBase64String(text));
        }
        catch (FormatException ex)
        {
            throw new SmpBadRequestException("A certificate is not valid Base64", ex);
        }
    }

    // ---- Peppol SMP 1 and OASIS BDXR SMP 1

    private static SmpServiceMetadataPayload Smp1ServiceMetadata(
        XElement root,
        XNamespace ns,
        XNamespace ids,
        Func<XElement, SmpEndpointPayload> endpoint,
        Func<XElement, string?> extension)
    {
        if (root.Element(ns + "Redirect") is { } redirect)
        {
            return new SmpServiceMetadataPayload
            {
                Redirect = new SmpRedirectPayload(redirect.Attribute("href")?.Value.Trim(), Text(redirect.Element(ns + "CertificateUID")), null, extension(redirect)),
            };
        }

        var info = root.Element(ns + "ServiceInformation");
        if (info is null)
        {
            return new SmpServiceMetadataPayload();
        }

        var processes = info.Element(ns + "ProcessList")?.Elements(ns + "Process").Select(p => new SmpProcessPayload(
            Id(p.Element(ids + "ProcessIdentifier"), "scheme"),
            [.. p.Element(ns + "ServiceEndpointList")?.Elements(ns + "Endpoint").Select(endpoint) ?? []],
            extension(p))).ToList() ?? [];
        return new SmpServiceMetadataPayload
        {
            ParticipantId = Id(info.Element(ids + "ParticipantIdentifier"), "scheme"),
            DocumentTypeId = Id(info.Element(ids + "DocumentIdentifier"), "scheme"),
            HasServiceInformation = true,
            Processes = processes,
            Extension = extension(info),
        };
    }

    private static SmpEndpointPayload PeppolEndpoint(XElement e, SmpTimeZone zone)
    {
        var ns = SmpNamespaces.PeppolSmp;
        return new SmpEndpointPayload
        {
            TransportProfile = e.Attribute("transportProfile")?.Value.Trim(),
            EndpointReference = Text(e.Element(SmpNamespaces.Wsa + "EndpointReference")?.Element(SmpNamespaces.Wsa + "Address")),
            RequireBusinessLevelSignature = ParseBool(e.Element(ns + "RequireBusinessLevelSignature"), false),
            MinimumAuthenticationLevel = Text(e.Element(ns + "MinimumAuthenticationLevel")),
            ServiceActivation = ParseDateTime(e.Element(ns + "ServiceActivationDate")?.Value, zone),
            ServiceExpiration = ParseDateTime(e.Element(ns + "ServiceExpirationDate")?.Value, zone),

            // the text as sent (phoss-SMP keeps it so)
            Certificate = Text(e.Element(ns + "Certificate")),
            ServiceDescription = Text(e.Element(ns + "ServiceDescription")),
            TechnicalContactUrl = Text(e.Element(ns + "TechnicalContactUrl")),
            TechnicalInformationUrl = Text(e.Element(ns + "TechnicalInformationUrl")),
            Extension = PeppolExtension(e),
        };
    }

    /// <summary>
    /// A copy of the element that stands alone: with the prefixes declared above it that its values use, like that of
    /// <c>xsi:type="xs:string"</c>. A copy of LINQ to XML has only those of the names.
    /// </summary>
    private static XElement Detach(XElement element)
    {
        var copy = new XElement(element);

        // the nearest declaration of each prefix and of the default (xmlns); Parse limits their number
        var declared = new Dictionary<string, XAttribute>(StringComparer.Ordinal);
        foreach (var declaration in element.Ancestors().SelectMany(a => a.Attributes()).Where(a => a.IsNamespaceDeclaration))
        {
            declared.TryAdd(declaration.Name.LocalName, declaration);
        }

        if (declared.Count == 0)
        {
            return copy;
        }

        var used = new HashSet<string>(StringComparer.Ordinal);
        var namespaces = new HashSet<string>(StringComparer.Ordinal);
        var lookup = declared.GetAlternateLookup<ReadOnlySpan<char>>();
        foreach (var node in copy.DescendantNodesAndSelf())
        {
            if (node is XText text)
            {
                AddPrefixes(text.Value);
            }
            else if (node is XElement e)
            {
                namespaces.Add(e.Name.NamespaceName);
                foreach (var attribute in e.Attributes().Where(a => !a.IsNamespaceDeclaration))
                {
                    namespaces.Add(attribute.Name.NamespaceName);
                    AddPrefixes(attribute.Value);
                }
            }
        }

        // one of each namespace of the names too: a prefix the writer makes up could be one of the values, and it would
        // declare the namespace again on every element
        var declarations = declared.Values
            .Where(d => copy.Attribute(d.Name) is null)
            .Where(d => d.Name.LocalName == "xmlns" ? namespaces.Contains(d.Value) : used.Contains(d.Name.LocalName) || namespaces.Remove(d.Value))
            .Select(d => new XAttribute(d))
            .ToList();
        var added = GetAddedDeclarations(element);
        added.Length += declarations.Sum(d => (long)d.ToString().Length + 3);
        if (added.Length > MaxAddedDeclarationsLength)
        {
            throw new SmpBadRequestException("The extensions of the provided payload use too many namespaces that are declared outside of them");
        }

        if (declarations.Count > 0)
        {
            // before the attributes that use them
            copy.ReplaceAttributes(declarations, copy.Attributes().ToList());
        }

        return copy;

        void AddPrefixes(string value)
        {
            foreach (var match in PrefixRegex().EnumerateMatches(value))
            {
                // in an expression like a-xs:integer(b) the prefix may start inside the run; longer ones are not looked for
                var run = value.AsSpan(match.Index, match.Length - 1);
                for (var i = Math.Max(0, run.Length - MaxPrefixLength); i < run.Length; i++)
                {
                    if ((i == 0 || run[i - 1] is '-' or '.' || char.IsDigit(run[i - 1])) && lookup.TryGetValue(run[i..], out var prefix, out _))
                    {
                        used.Add(prefix);
                    }
                }
            }
        }
    }

    // the total of the document, kept at it
    private static AddedDeclarations GetAddedDeclarations(XElement element)
    {
        var root = element.AncestorsAndSelf().Last();
        if (root.Annotation<AddedDeclarations>() is not { } added)
        {
            root.AddAnnotation(added = new AddedDeclarations());
        }

        return added;
    }

    private sealed class AddedDeclarations
    {
        public long Length { get; set; }
    }

    [GeneratedRegex(@"[\w.\-\u00B7]+:")]
    private static partial Regex PrefixRegex();

    private static string? ToJson(SmpExtensionList list)
        => list.Depth <= MaxExtensionDepth
            ? list.ToJsonString()
            : throw new SmpBadRequestException($"An extension is nested deeper than {MaxExtensionDepth} levels");

    private static string? PeppolExtension(XElement parent)
    {
        var any = parent.Element(SmpNamespaces.PeppolSmp + "Extension")?.Elements().FirstOrDefault();
        if (any is null)
        {
            return null;
        }

        var list = new SmpExtensionList();
        list.Extensions.Add(new SmpExtension { Any = Detach(any) });
        return ToJson(list);
    }

    private static SmpEndpointPayload Bdxr1Endpoint(XElement e, SmpTimeZone zone)
    {
        var ns = SmpNamespaces.Bdxr1;
        return new SmpEndpointPayload
        {
            TransportProfile = e.Attribute("transportProfile")?.Value.Trim(),
            EndpointReference = Text(e.Element(ns + "EndpointURI")),
            RequireBusinessLevelSignature = ParseBool(e.Element(ns + "RequireBusinessLevelSignature"), false),
            MinimumAuthenticationLevel = Text(e.Element(ns + "MinimumAuthenticationLevel")),
            ServiceActivation = ParseDateTime(e.Element(ns + "ServiceActivationDate")?.Value, zone),
            ServiceExpiration = ParseDateTime(e.Element(ns + "ServiceExpirationDate")?.Value, zone),
            Certificate = Base64(e.Element(ns + "Certificate")),
            ServiceDescription = Text(e.Element(ns + "ServiceDescription")),
            TechnicalContactUrl = Text(e.Element(ns + "TechnicalContactUrl")),
            TechnicalInformationUrl = Text(e.Element(ns + "TechnicalInformationUrl")),
            Extension = Bdxr1Extensions(e),
        };
    }

    private static string? Bdxr1Extensions(XElement parent)
    {
        var ns = SmpNamespaces.Bdxr1;
        var list = new SmpExtensionList();
        foreach (var e in parent.Elements(ns + "Extension"))
        {
            list.Extensions.Add(new SmpExtension
            {
                ExtensionId = Text(e.Element(ns + "ExtensionID")),
                ExtensionName = Text(e.Element(ns + "ExtensionName")),
                ExtensionAgencyId = Text(e.Element(ns + "ExtensionAgencyID")),
                ExtensionAgencyName = Text(e.Element(ns + "ExtensionAgencyName")),
                ExtensionAgencyUri = Text(e.Element(ns + "ExtensionAgencyURI")),
                ExtensionVersionId = Text(e.Element(ns + "ExtensionVersionID")),
                ExtensionUri = Text(e.Element(ns + "ExtensionURI")),
                ExtensionReasonCode = Text(e.Element(ns + "ExtensionReasonCode")),
                ExtensionReason = Text(e.Element(ns + "ExtensionReason")),

                // the content is the element of another namespace
                Any = e.Elements().FirstOrDefault(c => c.Name.Namespace != ns) is { } any ? Detach(any) : null,
            });
        }

        return ToJson(list);
    }

    // ---- OASIS BDXR SMP 2

    private static SmpServiceMetadataPayload Bdxr2ServiceMetadata(XElement root, SmpTimeZone zone)
    {
        var cac = SmpNamespaces.Bdxr2Aggregate;
        var cbc = SmpNamespaces.Bdxr2Basic;
        SmpRedirectPayload? redirect = null;
        var processes = new List<SmpProcessPayload>();
        var hasEndpoints = false;
        var endpointCount = 0L;
        var sharedSize = 0L;
        foreach (var metadata in root.Elements(cac + "ProcessMetadata"))
        {
            var endpoints = metadata.Elements(cac + "Endpoint").Select(e => Bdxr2Endpoint(e, zone)).ToList();
            var extensions = Bdxr2ExtensionList(metadata);
            hasEndpoints |= endpoints.Count > 0;
            if (metadata.Element(cac + "Redirect") is { } r)
            {
                if (redirect is not null)
                {
                    throw new SmpBadRequestException("Save Service Metadata was called with more than one Redirect: only one per document type can be stored");
                }

                if (r.Elements(cac + "Certificate").Count() > 1)
                {
                    throw new SmpBadRequestException("A Redirect has more than one Certificate: only one can be stored");
                }

                redirect = new SmpRedirectPayload(
                    Text(r.Element(cbc + "PublisherURI")),
                    null,
                    Base64(r.Element(cac + "Certificate")?.Element(cbc + "ContentBinaryObject")),
                    Bdxr2Extensions(r, root));
                continue;
            }

            if (endpoints.Count == 0)
            {
                throw new SmpBadRequestException("Save Service Metadata was called with a ProcessMetadata with neither an Endpoint nor a Redirect");
            }

            var processElements = metadata.Elements(cac + "Process").ToList();
            if (processElements.Count == 0)
            {
                throw new SmpBadRequestException("Save Service Metadata was called with a ProcessMetadata without a Process");
            }

            endpointCount += (long)processElements.Count * endpoints.Count;
            if (endpointCount > MaxBdxr2Endpoints)
            {
                throw new SmpBadRequestException($"Save Service Metadata was called with more than {MaxBdxr2Endpoints} Endpoints of all processes");
            }

            // the copies for the processes after the first one, as they are stored; as objects, elements and attributes
            // take more than their text
            var objects = metadata.Elements().Where(e => e.Name != cac + "Process").DescendantsAndSelf().Sum(e => 1L + e.Attributes().Count());
            sharedSize += (processElements.Count - 1) * ((32 * objects) + (ToJson(extensions)?.Length ?? 0) + endpoints.Sum(e => (long)(e.Extension?.Length ?? 0)
                + (e.TransportProfile?.Length ?? 0) + (e.EndpointReference?.Length ?? 0) + (e.Certificate?.Length ?? 0)
                + (e.ServiceDescription?.Length ?? 0) + (e.TechnicalContactUrl?.Length ?? 0)));
            if (sharedSize > MaxBdxr2SharedSize)
            {
                throw new SmpBadRequestException("Save Service Metadata was called with too large Endpoints or extensions of a ProcessMetadata with many processes");
            }

            foreach (var process in processElements)
            {
                processes.Add(new SmpProcessPayload(Id(process.Element(cbc + "ID"), "schemeID"), endpoints, ToJson(Join(extensions, Bdxr2ExtensionList(process)))));
            }
        }

        if (redirect is not null && hasEndpoints)
        {
            throw new SmpBadRequestException("Save Service Metadata was called with a Redirect and Endpoints: only one of them is allowed");
        }

        return new SmpServiceMetadataPayload
        {
            ParticipantId = Id(root.Element(cbc + "ParticipantID"), "schemeID"),
            DocumentTypeId = Id(root.Element(cbc + "ID"), "schemeID"),
            Redirect = redirect,
            HasServiceInformation = hasEndpoints,
            Processes = processes,
            Extension = Bdxr2Extensions(root),
        };
    }

    private static SmpEndpointPayload Bdxr2Endpoint(XElement e, SmpTimeZone zone)
    {
        var cbc = SmpNamespaces.Bdxr2Basic;
        if (e.Elements(SmpNamespaces.Bdxr2Aggregate + "Certificate").Count() > 1)
        {
            throw new SmpBadRequestException("An Endpoint has more than one Certificate: only one can be stored");
        }

        return new SmpEndpointPayload
        {
            TransportProfile = Text(e.Element(cbc + "TransportProfileID")),
            EndpointReference = Text(e.Element(cbc + "AddressURI")),
            ServiceActivation = ParseDateAsDateTime(e.Element(cbc + "ActivationDate")?.Value, zone),
            ServiceExpiration = ParseDateAsDateTime(e.Element(cbc + "ExpirationDate")?.Value, zone),
            Certificate = Base64(e.Element(SmpNamespaces.Bdxr2Aggregate + "Certificate")?.Element(cbc + "ContentBinaryObject")),
            ServiceDescription = Text(e.Element(cbc + "Description")),
            TechnicalContactUrl = Text(e.Element(cbc + "Contact")),
            Extension = Bdxr2Extensions(e),
        };
    }

    private static SmpExtensionList Join(SmpExtensionList first, SmpExtensionList second)
    {
        var joined = new SmpExtensionList();
        joined.Extensions.AddRange(first.Extensions);
        joined.Extensions.AddRange(second.Extensions);
        return joined;
    }

    private static string? Bdxr2Extensions(params XElement[] parents) => ToJson(Bdxr2ExtensionList(parents));

    private static SmpExtensionList Bdxr2ExtensionList(params XElement[] parents)
    {
        var ext = SmpNamespaces.Bdxr2Extension;
        var list = new SmpExtensionList();
        foreach (var e in parents.Elements(ext + "SMPExtensions").Elements(ext + "SMPExtension"))
        {
            list.Extensions.Add(new SmpExtension
            {
                ExtensionId = Text(e.Element(SmpNamespaces.Bdxr2Basic + "ID")),
                ExtensionName = Text(e.Element(ext + "Name")),
                ExtensionAgencyId = Text(e.Element(ext + "ExtensionAgencyID")),
                ExtensionAgencyName = Text(e.Element(ext + "ExtensionAgencyName")),
                ExtensionVersionId = Text(e.Element(ext + "ExtensionVersionID")),
                ExtensionAgencyUri = Text(e.Element(ext + "ExtensionAgencyURI")),
                ExtensionUri = Text(e.Element(ext + "ExtensionURI")),
                ExtensionReasonCode = Text(e.Element(ext + "ExtensionReasonCode")),
                ExtensionReason = Text(e.Element(ext + "ExtensionReason")),
                Any = e.Element(ext + "ExtensionContent")?.Elements().FirstOrDefault() is { } any ? Detach(any) : null,
            });
        }

        return list;
    }
}
