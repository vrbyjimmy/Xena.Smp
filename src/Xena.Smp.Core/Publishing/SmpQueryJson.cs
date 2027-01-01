// Xena.Smp - .NET port of phoss-SMP. Copyright 2026-2027 Jakub Vrbata.
// Ports SMPJsonResponse of peppol-smp-client and the JSON of peppol-directory-businesscard (https://github.com/phax/peppol-commons), Copyright Philip Helger.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xena.Smp.Identifiers;

namespace Xena.Smp.Publishing;

/// <summary>The JSON of what another SMP publishes, as the remote query API of phoss-SMP answers it.</summary>
public static partial class SmpQueryJson
{
    /// <summary>The document types of a service group, from the links of its service metadata.</summary>
    public static JsonObject ServiceGroup(SmpRestType type, ParticipantIdentifier participantId, IEnumerable<string> hrefs, SmpIdentifierFactory identifiers)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        ArgumentNullException.ThrowIfNull(hrefs);
        ArgumentNullException.ThrowIfNull(identifiers);
        var paths = new[] { $"/{participantId.UriEncoded}/services/", $"/{Uri.EscapeDataString(participantId.UriEncoded)}/services/" };
        var urls = new JsonArray();
        foreach (var (href, decoded) in hrefs.Select(h => (Href: h, Decoded: SmpUrlCoder.DecodePath(h) ?? h)).DistinctBy(h => h.Decoded).OrderBy(h => h.Decoded, StringComparer.Ordinal))
        {
            var entry = new JsonObject { ["href"] = href };
            var found = paths.Select(p => (Path: p, Index: decoded.IndexOf(p, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(p => p.Index >= 0);
            if (found.Path is null)
            {
                entry["error"] = $"Contained href does not match the rules. Expected path part: '{paths[0]}'";
            }
            else
            {
                var documentTypeId = decoded[(found.Index + found.Path.Length)..];
                entry["documentTypeID"] = documentTypeId;
                if (identifiers.ParseDocumentTypeIdentifier(documentTypeId) is null)
                {
                    entry["error"] = "The document type ID could not be interpreted as a structured document type!";
                }
            }

            urls.Add(entry);
        }

        return new JsonObject { ["smptype"] = GetId(type), ["participantID"] = participantId.UriEncoded, ["urls"] = urls };
    }

    /// <summary>Service metadata: its redirect or its endpoints.</summary>
    /// <param name="type">The specification of the document.</param>
    /// <param name="participantId">The participant.</param>
    /// <param name="documentTypeId">The document type.</param>
    /// <param name="metadata">The <c>ServiceMetadata</c> element.</param>
    /// <exception cref="SmpBadRequestException">An extension can not be read.</exception>
    public static JsonObject ServiceMetadata(SmpRestType type, ParticipantIdentifier participantId, DocumentTypeIdentifier documentTypeId, XElement metadata)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        ArgumentNullException.ThrowIfNull(documentTypeId);
        ArgumentNullException.ThrowIfNull(metadata);
        var result = new JsonObject { ["smptype"] = GetId(type), ["participantID"] = participantId.UriEncoded, ["documentTypeID"] = documentTypeId.UriEncoded };
        if (type == SmpRestType.Bdxr2)
        {
            // phoss-SMP forgets to add them to its answer
            result["processMetadata"] = Array(metadata.Elements(SmpNamespaces.Bdxr2Aggregate + "ProcessMetadata").Select(Bdxr2ProcessMetadata));
            AddExtension(result, type, metadata);
            return result;
        }

        var ns = type == SmpRestType.Peppol ? SmpNamespaces.PeppolSmp : SmpNamespaces.Bdxr1;
        var ids = type == SmpRestType.Peppol ? SmpNamespaces.PeppolIds : SmpNamespaces.Bdxr1;
        if (metadata.Element(ns + "Redirect") is { } redirect)
        {
            var json = new JsonObject { ["href"] = redirect.Attribute("href")?.Value, ["certificateUID"] = Text(redirect, ns + "CertificateUID") };
            AddExtension(json, type, redirect);
            result["redirect"] = json;
            return result;
        }

        var info = metadata.Element(ns + "ServiceInformation");
        var processes = new JsonArray();
        foreach (var process in info?.Element(ns + "ProcessList")?.Elements(ns + "Process") ?? [])
        {
            if (process.Element(ids + "ProcessIdentifier") is not { } id)
            {
                continue;
            }

            var json = new JsonObject
            {
                ["processID"] = Id(id, "scheme"),
                ["endpoints"] = Array((process.Element(ns + "ServiceEndpointList")?.Elements(ns + "Endpoint") ?? []).Select(e => Smp1Endpoint(type, ns, e))),
            };
            AddExtension(json, type, process);
            processes.Add(json);
        }

        var information = new JsonObject { ["processes"] = processes };
        if (info is not null)
        {
            AddExtension(information, type, info);
        }

        result["serviceinfo"] = information;
        return result;
    }

    /// <summary>A business card.</summary>
    public static JsonObject BusinessCard(SmpBusinessCardPayload businessCard)
    {
        ArgumentNullException.ThrowIfNull(businessCard);
        return new JsonObject
        {
            ["participant"] = new JsonObject { ["scheme"] = businessCard.ParticipantId?.Scheme, ["value"] = businessCard.ParticipantId?.Value },
            ["entity"] = Array(businessCard.Entities.Select(e =>
            {
                var json = new JsonObject
                {
                    ["name"] = Array(e.Names.Select(n => Compact(("name", n.Name), ("language", n.LanguageCode)))),
                    ["countrycode"] = e.CountryCode,
                };
                AddIfAny(json, "geoinfo", e.GeographicalInformation);
                AddIfAny(json, "id", Array(e.Identifiers.Select(i => new JsonObject { ["scheme"] = i.Scheme, ["value"] = i.Value })));
                AddIfAny(json, "website", new JsonArray([.. e.WebsiteUris.Select(w => (JsonNode)w)]));
                AddIfAny(json, "contact", Array(e.Contacts.Select(c => Compact(("type", c.Type), ("name", c.Name), ("phonenumber", c.PhoneNumber), ("email", c.Email)))));
                AddIfAny(json, "additionalinfo", e.AdditionalInformation);
                AddIfAny(json, "regdate", e.RegistrationDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                return json;
            })),
        };
    }

    /// <summary>What a certificate says: <c>parsable</c>, the names, the serial number and the validity.</summary>
    public static JsonObject CertificateDetails(X509Certificate2 certificate, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        var (from, to) = (certificate.NotBefore.ToUniversalTime(), certificate.NotAfter.ToUniversalTime());
        var serial = Convert.ToHexStringLower(certificate.SerialNumberBytes.Span).TrimStart('0');
        return new JsonObject
        {
            ["parsable"] = true,
            ["subject"] = Name(certificate.SubjectName),
            ["issuer"] = Name(certificate.IssuerName),
            ["serial10"] = JsonNode.Parse(new System.Numerics.BigInteger(certificate.SerialNumberBytes.Span, isUnsigned: true, isBigEndian: true).ToString(CultureInfo.InvariantCulture)),
            ["serial16"] = serial.Length == 0 ? "0" : serial,
            ["notBefore"] = from.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture),
            ["notAfter"] = to.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture),
            ["validByDate"] = now.UtcDateTime >= from && now.UtcDateTime <= to,
            ["sigAlgName"] = certificate.SignatureAlgorithm.Value switch
            {
                "1.2.840.113549.1.1.5" => "SHA1withRSA",
                "1.2.840.113549.1.1.10" => "RSASSA-PSS",
                "1.2.840.113549.1.1.11" => "SHA256withRSA",
                "1.2.840.113549.1.1.12" => "SHA384withRSA",
                "1.2.840.113549.1.1.13" => "SHA512withRSA",
                "1.2.840.10045.4.3.2" => "SHA256withECDSA",
                "1.2.840.10045.4.3.3" => "SHA384withECDSA",
                "1.2.840.10045.4.3.4" => "SHA512withECDSA",
                var oid => oid,
            },
        };
    }

    // the IDs of ESMPAPIType
    private static string GetId(SmpRestType type) => type switch
    {
        SmpRestType.Peppol => "peppol",
        SmpRestType.Bdxr1 => "bdxr1",
        _ => "bdxr2",
    };

    private static JsonObject Name(X500DistinguishedName name)
    {
        var json = new JsonObject { ["name"] = SmpXmlSigner.GetRfc2253Name(name) };
        foreach (var part in name.EnumerateRelativeDistinguishedNames(reversed: false).Where(p => !p.HasMultipleElements))
        {
            json[SmpXmlSigner.GetRfc2253Type(part.GetSingleElementType().Value ?? string.Empty)] = part.GetSingleElementValue();
        }

        return json;
    }

    private static void AddCertificate(JsonObject json, string? certificate)
    {
        json["certificate"] = certificate;
        try
        {
            using var x509 = X509CertificateLoader.LoadCertificate(Convert.FromBase64String(PemRegex().Replace(certificate ?? string.Empty, string.Empty)));
            json["certificateDetails"] = CertificateDetails(x509, DateTimeOffset.UtcNow);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            json["certificateDetails"] = new JsonObject { ["parsable"] = false };
        }
    }

    private static JsonObject Smp1Endpoint(SmpRestType type, XNamespace ns, XElement e)
    {
        var json = new JsonObject
        {
            ["transportProfile"] = e.Attribute("transportProfile")?.Value,
            ["endpointReference"] = type == SmpRestType.Peppol ? e.Element(SmpNamespaces.Wsa + "EndpointReference") is { } reference ? Text(reference, SmpNamespaces.Wsa + "Address") : null : Text(e, ns + "EndpointURI"),
            ["requireBusinessLevelSignature"] = Text(e, ns + "RequireBusinessLevelSignature") is "true" or "1",
            ["minimumAuthenticationLevel"] = Text(e, ns + "MinimumAuthenticationLevel"),
        };
        AddIfAny(json, "serviceActivationDate", LocalTime(Text(e, ns + "ServiceActivationDate")));
        AddIfAny(json, "serviceExpirationDate", LocalTime(Text(e, ns + "ServiceExpirationDate")));
        AddCertificate(json, Text(e, ns + "Certificate"));
        json["serviceDescription"] = Text(e, ns + "ServiceDescription");
        json["technicalContactUrl"] = Text(e, ns + "TechnicalContactUrl");
        json["technicalInformationUrl"] = Text(e, ns + "TechnicalInformationUrl");
        AddExtension(json, type, e);
        return json;
    }

    private static JsonObject Bdxr2ProcessMetadata(XElement e)
    {
        var (cac, cbc) = (SmpNamespaces.Bdxr2Aggregate, SmpNamespaces.Bdxr2Basic);
        var json = new JsonObject();
        AddExtension(json, SmpRestType.Bdxr2, e);
        json["processes"] = Array(e.Elements(cac + "Process").Select(p =>
        {
            var process = new JsonObject { ["id"] = p.Element(cbc + "ID") is { } id ? Id(id, "schemeID") : null };
            AddIfAny(process, "roleids", new JsonArray([.. p.Elements(cbc + "RoleID").Select(r => (JsonNode)Id(r, "schemeID"))]));
            AddExtension(process, SmpRestType.Bdxr2, p);
            return process;
        }));
        if (e.Element(cac + "Redirect") is { } redirect)
        {
            var target = new JsonObject { ["href"] = Text(redirect, cbc + "PublisherURI"), ["certificates"] = Certificates(redirect) };
            AddExtension(target, SmpRestType.Bdxr2, redirect);
            json["redirect"] = target;
            return json;
        }

        json["endpoints"] = Array(e.Elements(cac + "Endpoint").Select(p =>
        {
            var endpoint = Compact(
                ("transportProfile", Text(p, cbc + "TransportProfileID")),
                ("serviceDescription", Text(p, cbc + "Description")),
                ("technicalContactUrl", Text(p, cbc + "Contact")),
                ("endpointReference", Text(p, cbc + "AddressURI")),
                ("serviceActivationDate", LocalDate(Text(p, cbc + "ActivationDate"))),
                ("serviceExpirationDate", LocalDate(Text(p, cbc + "ExpirationDate"))));
            endpoint["certificates"] = Certificates(p);
            AddExtension(endpoint, SmpRestType.Bdxr2, p);
            return endpoint;
        }));
        return json;

        JsonArray Certificates(XElement parent) => Array(parent.Elements(cac + "Certificate").Select(c =>
        {
            var certificate = new JsonObject();
            AddCertificate(certificate, Text(c, cbc + "ContentBinaryObject"));
            return certificate;
        }));
    }

    // Peppol: the XML, or null; OASIS: the list of them as JSON in a text, or nothing
    private static void AddExtension(JsonObject json, SmpRestType type, XElement parent)
    {
        if (type == SmpRestType.Peppol)
        {
            json["extension"] = parent.Element(SmpNamespaces.PeppolSmp + "Extension")?.Elements().FirstOrDefault()?.ToString(SaveOptions.DisableFormatting);
            return;
        }

        AddIfAny(json, "extension", SmpXmlReader.ReadExtensions(type, parent));
    }

    private static string? Text(XElement parent, XName name) => parent.Element(name)?.Value.Trim();

    private static string Id(XElement id, string schemeAttribute) => SmpIdentifierHelper.GetUriEncoded(id.Attribute(schemeAttribute)?.Value, id.Value.Trim());

    // the time as written, without its zone
    private static string? LocalTime(string? text) => text is null ? null : LocalTimeRegex().Match(text) is { Success: true } match ? match.Value : text;

    private static string? LocalDate(string? text) => text is { Length: > 10 } ? text[..10] : text;

    private static JsonArray Array(IEnumerable<JsonObject> items) => new([.. items]);

    private static JsonObject Compact(params ReadOnlySpan<(string Name, string? Value)> values)
    {
        var json = new JsonObject();
        foreach (var (name, value) in values)
        {
            AddIfAny(json, name, value);
        }

        return json;
    }

    private static void AddIfAny(JsonObject json, string name, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            json[name] = value;
        }
    }

    private static void AddIfAny(JsonObject json, string name, JsonArray value)
    {
        if (value.Count > 0)
        {
            json[name] = value;
        }
    }

    [GeneratedRegex(@"^-?\d{4,}-\d\d-\d\dT\d\d:\d\d:\d\d(\.\d+)?")]
    private static partial Regex LocalTimeRegex();

    [GeneratedRegex(@"-----(BEGIN|END) CERTIFICATE-----|\s")]
    private static partial Regex PemRegex();
}
