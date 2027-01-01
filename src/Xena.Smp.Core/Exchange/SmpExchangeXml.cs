// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Xml.Linq;
using Xena.Smp.Domain;
using Xena.Smp.Extensions;
using Xena.Smp.Identifiers;

namespace Xena.Smp.Exchange;

/// <summary>A service group read from an exchange file, with its service information and redirects.</summary>
public sealed record SmpExchangeServiceGroup(SmpServiceGroup ServiceGroup, IReadOnlyList<SmpServiceInformation> ServiceInformation, IReadOnlyList<SmpRedirect> Redirects);

/// <summary>
/// The exchange XML version 1.0 of phoss-SMP (<c>ServiceGroupExport</c>, <c>ServiceGroupImport</c> and the micro type
/// converters of the domain objects): the file that moves service groups, their metadata, redirects and business
/// cards between SMPs. Files of phoss-SMP can be imported, and exports can be imported by phoss-SMP.
/// </summary>
public static class SmpExchangeXml
{
    /// <summary>The root element.</summary>
    public const string ElementSmpData = "smp-data";

    /// <summary>The version attribute of the root.</summary>
    public const string AttrVersion = "version";

    /// <summary>The only version.</summary>
    public const string Version10 = "1.0";

    /// <summary>The attribute of the root naming the version of the SMP that wrote it.</summary>
    public const string AttrSmpVersion = "smp-version";

    /// <summary>A service group.</summary>
    public const string ElementServiceGroup = "servicegroup";

    /// <summary>A service information.</summary>
    public const string ElementServiceInfo = "serviceinfo";

    /// <summary>A redirect.</summary>
    public const string ElementRedirect = "redirect";

    /// <summary>A business card.</summary>
    public const string ElementBusinessCard = "businesscard";

    /// <summary>The custom properties of a service group.</summary>
    public const string ElementCustomProperties = "customproperties";

    private const string BeginCertificate = "-----BEGIN CERTIFICATE-----";
    private const string EndCertificate = "-----END CERTIFICATE-----";

    /// <summary>The root element of an export.</summary>
    public static XElement CreateRoot(string smpVersion)
        => new(ElementSmpData, new XAttribute(AttrVersion, Version10), new XAttribute(AttrSmpVersion, smpVersion));

    // ---- writing

    /// <summary>
    /// A service group with its service information and redirects. Endpoints get no ID (it is not unique across
    /// installations) and the data of their Access Point inline, so that the file stands alone.
    /// </summary>
    public static XElement WriteServiceGroup(SmpServiceGroup serviceGroup, IEnumerable<SmpServiceInformation> serviceInformation, IEnumerable<SmpRedirect> redirects)
    {
        ArgumentNullException.ThrowIfNull(serviceGroup);
        var element = new XElement(ElementServiceGroup, new XAttribute("ownerid", serviceGroup.OwnerId));
        if (serviceGroup.LastModified is { } lastModified)
        {
            element.Add(new XAttribute("lastmoddt", FormatDateTime(lastModified)));
        }

        element.Add(WriteIdentifier("participant", serviceGroup.ParticipantId.Scheme, serviceGroup.ParticipantId.Value));
        AddExtension(element, serviceGroup.Extensions.ToJsonString());
        if (serviceGroup.CustomProperties is { IsEmpty: false } properties)
        {
            element.Add(new XElement(
                ElementCustomProperties,
                properties.Select(p => new XElement("customproperty", new XAttribute("type", p.Type.GetId()), new XAttribute("name", p.Name), new XAttribute("value", p.Value)))));
        }

        foreach (var info in serviceInformation.OrderBy(i => i.DocumentTypeId.UriEncoded, StringComparer.Ordinal))
        {
            element.Add(WriteServiceInformation(info));
        }

        foreach (var redirect in redirects.OrderBy(r => r.DocumentTypeId.UriEncoded, StringComparer.Ordinal))
        {
            element.Add(WriteRedirect(redirect));
        }

        return element;
    }

    /// <summary>A business card; the entities get no ID (a manual export, as phoss-SMP).</summary>
    public static XElement WriteBusinessCard(SmpBusinessCard businessCard)
    {
        ArgumentNullException.ThrowIfNull(businessCard);
        var element = new XElement(ElementBusinessCard, new XAttribute("servicegroupid", businessCard.Id));
        foreach (var entity in businessCard.Entities)
        {
            var e = new XElement("entity");
            foreach (var name in entity.Names)
            {
                e.Add(new XElement("name", new XAttribute("name", name.Name), name.LanguageCode is null ? null : new XAttribute("language", name.LanguageCode)));
            }

            e.Add(new XAttribute("country", entity.CountryCode));
            if (!string.IsNullOrEmpty(entity.GeographicalInformation))
            {
                e.Add(new XElement("geoinfo", entity.GeographicalInformation));
            }

            foreach (var id in entity.Identifiers)
            {
                e.Add(new XElement("identifier", new XAttribute("id", id.Id), new XAttribute("scheme", id.Scheme), new XAttribute("value", id.Value)));
            }

            foreach (var uri in entity.WebsiteUris)
            {
                e.Add(new XElement("website", uri));
            }

            foreach (var contact in entity.Contacts)
            {
                e.Add(new XElement(
                    "contact",
                    new XAttribute("id", contact.Id),
                    OptionalAttribute("type", contact.Type),
                    OptionalAttribute("name", contact.Name),
                    OptionalAttribute("phone", contact.PhoneNumber),
                    OptionalAttribute("email", contact.Email)));
            }

            if (!string.IsNullOrEmpty(entity.AdditionalInformation))
            {
                e.Add(new XElement("additional", entity.AdditionalInformation));
            }

            if (entity.RegistrationDate is { } date)
            {
                e.Add(new XAttribute("regdate", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            }

            element.Add(e);
        }

        return element;
    }

    private static XElement WriteServiceInformation(SmpServiceInformation info)
    {
        var element = new XElement(
            ElementServiceInfo,
            new XAttribute("servicegroupid", info.ServiceGroupId),
            WriteIdentifier("doctypeidentifier", info.DocumentTypeId.Scheme, info.DocumentTypeId.Value));
        foreach (var process in info.Processes)
        {
            var p = new XElement("process", WriteIdentifier("processidentifier", process.ProcessId.Scheme, process.ProcessId.Value));
            foreach (var endpoint in process.Endpoints)
            {
                p.Add(WriteEndpoint(endpoint));
            }

            AddExtension(p, process.Extensions.ToJsonString());
            element.Add(p);
        }

        AddExtension(element, info.Extensions.ToJsonString());
        return element;
    }

    private static XElement WriteEndpoint(SmpEndpoint endpoint)
    {
        // the effective URL and certificate: those of the Access Point when the endpoint uses one
        var element = new XElement("endpoint", new XAttribute("transportprofile", endpoint.TransportProfile));
        if (!string.IsNullOrEmpty(endpoint.EndpointReference))
        {
            element.Add(new XAttribute("endpointref", endpoint.EndpointReference));
        }

        if (!string.IsNullOrEmpty(endpoint.Certificate))
        {
            element.Add(new XElement("certificate", endpoint.Certificate));
        }

        element.Add(new XAttribute("reqblsig", endpoint.RequireBusinessLevelSignature ? "true" : "false"));
        element.Add(OptionalAttribute("minauthlevel", endpoint.MinimumAuthenticationLevel));
        if (endpoint.ServiceActivation is { } activation)
        {
            element.Add(new XAttribute("activation", FormatDateTime(activation)));
        }

        if (endpoint.ServiceExpiration is { } expiration)
        {
            element.Add(new XAttribute("expiration", FormatDateTime(expiration)));
        }

        if (!string.IsNullOrEmpty(endpoint.ServiceDescription))
        {
            element.Add(new XElement("svcdescription", endpoint.ServiceDescription));
        }

        element.Add(OptionalAttribute("techcontacturl", endpoint.TechnicalContactUrl));
        element.Add(OptionalAttribute("techinfourl", endpoint.TechnicalInformationUrl));
        AddExtension(element, endpoint.Extensions.ToJsonString());
        return element;
    }

    private static XElement WriteRedirect(SmpRedirect redirect)
    {
        var element = new XElement(
            ElementRedirect,
            new XAttribute("servicegroupid", redirect.ServiceGroupId),
            WriteIdentifier("doctypeidentifier", redirect.DocumentTypeId.Scheme, redirect.DocumentTypeId.Value),
            new XAttribute("targethref", redirect.TargetHref));
        if (!string.IsNullOrEmpty(redirect.SubjectUniqueIdentifier))
        {
            element.Add(new XElement("suid", redirect.SubjectUniqueIdentifier));
        }

        if (!string.IsNullOrEmpty(redirect.Certificate))
        {
            element.Add(new XElement("certificate", ToPem(redirect.Certificate)));
        }

        AddExtension(element, redirect.Extensions.ToJsonString());
        return element;
    }

    // ---- reading

    /// <summary>The owner ID stored with a service group.</summary>
    public static string? GetStoredOwnerId(XElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.Attribute("ownerid")?.Value;
    }

    /// <summary>
    /// Reads a service group. Every identifier is made by <paramref name="identifiers"/>; the owner is
    /// <paramref name="resolveOwner"/> of the stored owner ID.
    /// </summary>
    /// <exception cref="FormatException">The element is invalid.</exception>
    public static SmpExchangeServiceGroup ReadServiceGroup(XElement element, SmpIdentifierFactory identifiers, Func<string?, string> resolveOwner, SmpTimeZone? timeZone = null)
    {
        var zone = timeZone ?? SmpTimeZone.Utc;
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(identifiers);
        ArgumentNullException.ThrowIfNull(resolveOwner);
        var participant = element.Element("participant");
        var participantId = identifiers.CreateParticipantIdentifier(participant?.Attribute("scheme")?.Value, participant?.Attribute("value")?.Value)
            ?? throw new FormatException($"Failed to parse participant identifier '{participant?.Attribute("scheme")?.Value}::{participant?.Attribute("value")?.Value}'");
        SgCustomPropertyList? properties = null;
        if (element.Element(ElementCustomProperties) is { } e)
        {
            properties = new SgCustomPropertyList();
            foreach (var p in e.Elements("customproperty"))
            {
                var typeId = p.Attribute("type")?.Value;
                var type = SgCustomPropertyTypes.FromId(typeId) ?? throw new FormatException($"Failed to resolve SG custom property type '{typeId}'");
                var name = p.Attribute("name")?.Value ?? string.Empty;
                var value = p.Attribute("value")?.Value ?? string.Empty;
                if (!SgCustomProperty.IsValidName(name) || !SgCustomProperty.IsValidValue(value))
                {
                    throw new FormatException($"The custom property '{name}' is invalid");
                }

                if (!properties.Add(new SgCustomProperty(type, name, value)))
                {
                    throw new FormatException($"Another Custom Property with the name '{name}' is already contained in the list.");
                }
            }
        }

        var serviceGroup = new SmpServiceGroup(resolveOwner(element.Attribute("ownerid")?.Value), participantId, Extension(element), properties)
        {
            LastModified = ParseDateTime(element.Attribute("lastmoddt")?.Value, zone),
        };
        try
        {
            var infos = element.Elements(ElementServiceInfo).Select(i => ReadServiceInformation(i, participantId, identifiers, zone)).ToList();
            var redirects = element.Elements(ElementRedirect).Select(r => ReadRedirect(r, participantId, identifiers)).ToList();
            return new SmpExchangeServiceGroup(serviceGroup, infos, redirects);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            // a process twice, an empty ID and the like
            throw new FormatException(ex.Message, ex);
        }
    }

    /// <summary>Reads a business card; the participant is made by <paramref name="identifiers"/>.</summary>
    /// <exception cref="FormatException">The element is invalid.</exception>
    public static SmpBusinessCard ReadBusinessCard(XElement element, SmpIdentifierFactory identifiers)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(identifiers);
        var serviceGroupId = element.Attribute("servicegroupid")?.Value;
        var participantId = identifiers.ParseParticipantIdentifier(serviceGroupId)
            ?? throw new FormatException($"Failed to parse participant ID '{serviceGroupId}'");
        var entities = new List<SmpBusinessCardEntity>();
        foreach (var e in element.Elements("entity"))
        {
            // the IDs of a manual export are made anew, so that a second import does not clash with the first
            var entity = new SmpBusinessCardEntity
            {
                CountryCode = e.Attribute("country")?.Value ?? string.Empty,
                GeographicalInformation = ChildText(e, "geoinfo"),
                AdditionalInformation = ChildText(e, "additional"),
                RegistrationDate = e.Attribute("regdate") is { } regdate ? ParseDate(regdate.Value) : null,
            };
            if (e.Attribute("name")?.Value is { } oldName)
            {
                // the single name of old versions
                if (!string.IsNullOrWhiteSpace(oldName))
                {
                    entity.Names.Add(new SmpBusinessCardName(oldName, null));
                }
            }
            else
            {
                foreach (var name in e.Elements("name").Where(n => !string.IsNullOrWhiteSpace(n.Attribute("name")?.Value)))
                {
                    entity.Names.Add(new SmpBusinessCardName(name.Attribute("name")!.Value, name.Attribute("language")?.Value is { Length: > 0 } language ? language : null));
                }
            }

            foreach (var id in e.Elements("identifier"))
            {
                entity.Identifiers.Add(new SmpBusinessCardIdentifier(id.Attribute("scheme")?.Value ?? string.Empty, id.Attribute("value")?.Value ?? string.Empty));
            }

            entity.WebsiteUris.AddRange(e.Elements("website").Select(w => w.Value.Trim()));
            foreach (var contact in e.Elements("contact"))
            {
                entity.Contacts.Add(new SmpBusinessCardContact(
                    contact.Attribute("type")?.Value,
                    contact.Attribute("name")?.Value,
                    contact.Attribute("phone")?.Value,
                    contact.Attribute("email")?.Value));
            }

            entities.Add(entity);
        }

        return new SmpBusinessCard(participantId, entities);
    }

    private static SmpServiceInformation ReadServiceInformation(XElement element, ParticipantIdentifier participantId, SmpIdentifierFactory identifiers, SmpTimeZone zone)
    {
        var documentTypeId = ReadIdentifier(element.Element("doctypeidentifier"), identifiers.CreateDocumentTypeIdentifier, "document type");
        var processes = new List<SmpProcess>();
        foreach (var p in element.Elements("process"))
        {
            var processId = ReadIdentifier(p.Element("processidentifier"), identifiers.CreateProcessIdentifier, "process");
            processes.Add(new SmpProcess(processId, p.Elements("endpoint").Select(e => ReadEndpoint(e, zone)), Extension(p)));
        }

        return new SmpServiceInformation(participantId, documentTypeId, processes, Extension(element));
    }

    private static SmpEndpoint ReadEndpoint(XElement element, SmpTimeZone zone)
    {
        // the ID of the file is not used: it is not unique across installations
        var transportProfile = element.Attribute("transportprofile")?.Value;
        if (string.IsNullOrEmpty(transportProfile))
        {
            throw new FormatException("An endpoint has no transport profile");
        }

        var endpoint = new SmpEndpoint(SmpEndpoint.CreateUniqueId(), transportProfile, element.Attribute("endpointref")?.Value, ChildText(element, "certificate"))
        {
            RequireBusinessLevelSignature = string.Equals(element.Attribute("reqblsig")?.Value?.Trim(), "true", StringComparison.OrdinalIgnoreCase),
            MinimumAuthenticationLevel = element.Attribute("minauthlevel")?.Value,
            ServiceActivation = ParseDateTime(element.Attribute("activation")?.Value, zone),
            ServiceExpiration = ParseDateTime(element.Attribute("expiration")?.Value, zone),
            ServiceDescription = ChildText(element, "svcdescription"),
            TechnicalContactUrl = element.Attribute("techcontacturl")?.Value,
            TechnicalInformationUrl = element.Attribute("techinfourl")?.Value,
        };
        endpoint.Extensions.SetExtensionAsString(Extension(element));
        return endpoint;
    }

    private static SmpRedirect ReadRedirect(XElement element, ParticipantIdentifier participantId, SmpIdentifierFactory identifiers)
    {
        var documentTypeId = ReadIdentifier(element.Element("doctypeidentifier"), identifiers.CreateDocumentTypeIdentifier, "document type");
        var href = element.Attribute("targethref")?.Value;
        if (string.IsNullOrEmpty(href))
        {
            throw new FormatException("A redirect has no target URL");
        }

        var certificate = ChildText(element, "certificate");
        return new SmpRedirect(participantId, documentTypeId, href, ChildText(element, "suid"), certificate is null ? null : ToPem(certificate), Extension(element));
    }

    // ---- helpers

    /// <summary>
    /// A date and time as phoss-SMP writes it (<c>OffsetDateTime.toString</c> of Java): without seconds when they are zero,
    /// with a fraction of 3, 6 or 9 digits, and <c>Z</c> for UTC.
    /// </summary>
    public static string FormatDateTime(DateTimeOffset value)
    {
        var fraction = value.Ticks % TimeSpan.TicksPerSecond;
        var format = (fraction % TimeSpan.TicksPerMillisecond, fraction % TimeSpan.TicksPerMicrosecond) switch
        {
            _ when fraction == 0 => value.Second == 0 ? "yyyy-MM-dd'T'HH:mm" : "yyyy-MM-dd'T'HH:mm:ss",
            (0, _) => "yyyy-MM-dd'T'HH:mm:ss.fff",
            (_, 0) => "yyyy-MM-dd'T'HH:mm:ss.ffffff",
            _ => "yyyy-MM-dd'T'HH:mm:ss.fffffff'00'",
        };
        return value.ToString(format, CultureInfo.InvariantCulture) + (value.Offset == TimeSpan.Zero ? "Z" : value.ToString("zzz", CultureInfo.InvariantCulture));
    }

    /// <summary>Reads a date and time, as a time of the zone; a text without offset is a local time of it.</summary>
    /// <exception cref="FormatException">The text is no date and time.</exception>
    public static DateTimeOffset? ParseDateTime(string? text, SmpTimeZone zone)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return SmpXmlText.TryParseDateTime(text, out var value, zone)
            ? zone.Convert(value)
            : throw new FormatException($"'{text}' is not a valid date and time");
    }

    /// <summary>A certificate as PEM text, as phoss-SMP writes the certificate of a redirect.</summary>
    public static string ToPem(string certificate)
    {
        var base64 = SmpCertificateHelper.GetNormalizedCertificate(certificate);
        var lines = Enumerable.Range(0, (base64.Length + 63) / 64).Select(i => base64.Substring(i * 64, Math.Min(64, base64.Length - (i * 64))));
        return BeginCertificate + "\n" + string.Join("\n", lines) + "\n" + EndCertificate;
    }

    private static DateOnly? ParseDate(string text)
        => DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : !SmpXmlText.TryParseDateTime(text, out var time) ? throw new FormatException($"'{text}' is not a valid date")
            : DateOnly.FromDateTime(text.Contains('T', StringComparison.Ordinal) ? time.UtcDateTime : time.DateTime);

    private static T ReadIdentifier<T>(XElement? element, Func<string?, string?, T?> create, string kind)
        where T : class
        => create(element?.Attribute("scheme")?.Value, element?.Attribute("value")?.Value)
            ?? throw new FormatException($"Failed to parse {kind} identifier '{element?.Attribute("scheme")?.Value}::{element?.Attribute("value")?.Value}'");

    private static XElement WriteIdentifier(string name, string? scheme, string value)
        => new(name, string.IsNullOrEmpty(scheme) ? null : new XAttribute("scheme", scheme), new XAttribute("value", value));

    private static XAttribute? OptionalAttribute(string name, string? value) => string.IsNullOrEmpty(value) ? null : new XAttribute(name, value);

    private static void AddExtension(XElement element, string? json)
    {
        if (!string.IsNullOrEmpty(json))
        {
            element.Add(new XElement("extension", json));
        }
    }

    private static string? Extension(XElement element)
    {
        var text = ChildText(element, "extension");
        return SmpExtensionList.IsReadable(text) ? text : throw new FormatException($"The extension of a '{element.Name.LocalName}' is neither XML nor JSON of extensions");
    }

    private static string? ChildText(XElement element, string name)
    {
        var text = element.Element(name)?.Value.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }
}
