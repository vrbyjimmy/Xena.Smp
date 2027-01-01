// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Options;
using Xena.Smp.Domain;
using Xena.Smp.Extensions;
using Xena.Smp.Identifiers;
using Xena.Smp.Server.Rest;

namespace Xena.Smp.Server.Administration;

/// <summary>An identifier as it is entered: scheme and value apart.</summary>
public sealed record IdentifierRequest(string? Scheme, string Value);

/// <summary>An identifier. <c>Id</c> is <c>scheme::value</c>, by which the calls of the API name it.</summary>
public sealed record IdentifierResponse(string Id, string Scheme, string Value)
{
    /// <summary>The response of an identifier.</summary>
    public static IdentifierResponse Of(ISmpIdentifier identifier)
    {
        ArgumentNullException.ThrowIfNull(identifier);
        return new IdentifierResponse(identifier.UriEncoded, identifier.Scheme, identifier.Value);
    }
}

/// <summary>What is in a certificate. <c>IsValid</c>: whether it can be read at all.</summary>
public sealed record CertificateResponse(bool IsValid, string? Subject, string? Issuer, string? SerialNumber, DateTimeOffset? NotBefore, DateTimeOffset? NotAfter)
{
    /// <summary>The response of a PEM or base64 text, <c>null</c> without one.</summary>
    public static CertificateResponse? Of(string? certificate)
    {
        if (string.IsNullOrWhiteSpace(certificate))
        {
            return null;
        }

        try
        {
            using var x509 = X509CertificateLoader.LoadCertificate(Convert.FromBase64String(SmpCertificateHelper.GetNormalizedCertificate(certificate)));
            return Of(x509);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return new CertificateResponse(false, null, null, null, null, null);
        }
    }

    /// <summary>The response of a certificate.</summary>
    public static CertificateResponse Of(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        return new CertificateResponse(true, certificate.Subject, certificate.Issuer, certificate.SerialNumber, certificate.NotBefore.ToUniversalTime(), certificate.NotAfter.ToUniversalTime());
    }
}

/// <summary>What the forms of service groups, endpoints, redirects and business cards have in common: the identifiers of the configuration, and the checks of their fields.</summary>
public sealed class SmpFormReader(IOptions<SmpServerOptions> options)
{
    /// <summary>The identifiers of the configuration.</summary>
    public SmpIdentifierFactory Identifiers { get; } = SmpIdentifierFactory.Of(options.Value.GetIdentifierType());

    /// <summary>The time zone of the dates.</summary>
    public SmpTimeZone TimeZone { get; } = options.Value.GetTimeZone();

    /// <summary>The participant of a parameter of the address, as it is stored: the configuration may have become stricter since.</summary>
    public ParticipantIdentifier ParseParticipant(string id)
        => SimpleIdentifierFactory.Instance.ParseParticipantIdentifier(id) ?? throw new SmpBadRequestException($"'{id}' is no valid participant ID");

    /// <summary>The document type of a parameter of the address, as it is stored: the configuration may have become stricter since.</summary>
    public DocumentTypeIdentifier ParseDocumentType(string id)
        => SimpleIdentifierFactory.Instance.ParseDocumentTypeIdentifier(id) ?? throw new SmpBadRequestException($"'{id}' is no valid document type ID");

    /// <summary>The process of a parameter of the address, as it is stored: the configuration may have become stricter since.</summary>
    public ProcessIdentifier ParseProcess(string id)
        => SimpleIdentifierFactory.Instance.ParseProcessIdentifier(id) ?? throw new SmpBadRequestException($"'{id}' is no valid process ID");

    internal ParticipantIdentifier? ReadParticipant(IdentifierRequest request, string field, SmpFormErrors errors)
        => Read(request, field, "participant ID", Identifiers.IsParticipantIdentifierSchemeMandatory, Identifiers.CreateParticipantIdentifier, errors);

    internal DocumentTypeIdentifier? ReadDocumentType(IdentifierRequest request, string field, SmpFormErrors errors)
        => Read(request, field, "document type ID", Identifiers.IsDocumentTypeIdentifierSchemeMandatory, Identifiers.CreateDocumentTypeIdentifier, errors);

    internal ProcessIdentifier? ReadProcess(IdentifierRequest request, string field, SmpFormErrors errors)
        => Read(request, field, "process ID", Identifiers.IsProcessIdentifierSchemeMandatory, Identifiers.CreateProcessIdentifier, errors);

    internal static string? Trim(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>The trimmed text, which must not be empty.</summary>
    internal static string ReadRequired(string? text, string field, string name, SmpFormErrors errors)
    {
        if (Trim(text) is { } value)
        {
            return value;
        }

        errors.Add(field, "Required", $"{name} is missing");
        return string.Empty;
    }

    internal static string? ReadExtension(string? extension, string field, SmpFormErrors errors)
    {
        // JSON with other members than those of an extension would be stored as nothing
        if (!SmpExtensionList.IsReadable(extension) || (Trim(extension) is { } text && SmpExtensionList.Of(text).Extensions.All(e => e.ToJson() is null)))
        {
            errors.Add(field, "InvalidExtension", "The extension must be XML, or the JSON of a list of extensions");
        }

        return Trim(extension);
    }

    internal static string ReadUrl(string? url, string field, string name, int maxLength, SmpFormErrors errors)
    {
        var count = errors.Count;
        var value = ReadRequired(url, field, name, errors);
        if (errors.Count == count && !SmpBulkChangeApi.IsValidUrl(value))
        {
            errors.Add(field, "InvalidUrl", $"{name} must be an http or https URL");
        }
        else if (value.Length > maxLength)
        {
            errors.Add(field, "TooLong", $"{name} may have at most {maxLength} characters");
        }

        return value;
    }

    internal static string ReadCertificate(string? certificate, string field, SmpFormErrors errors)
    {
        var count = errors.Count;
        var value = ReadRequired(certificate, field, "The certificate", errors);
        if (errors.Count == count && SmpBulkChangeApi.GetCertificateError(value) is { } error)
        {
            errors.Add(field, "InvalidCertificate", "This is no X.509 certificate in PEM format: " + error);
        }

        return value;
    }

    /// <summary>The extensions as they are edited: the XML when there is one with nothing else, else the JSON of all.</summary>
    internal static string? GetExtensionText(SmpExtensionList extensions)
        => extensions.FirstExtensionXml is { } xml && extensions.Equals(SmpExtensionList.Of(xml)) ? xml : extensions.ToJsonString();

    private static T? Read<T>(IdentifierRequest request, string field, string name, bool isSchemeMandatory, Func<string?, string?, T?> create, SmpFormErrors errors)
        where T : class
    {
        var scheme = Trim(request.Scheme);
        var value = Trim(request.Value);
        if (scheme is null && isSchemeMandatory)
        {
            errors.Add(field + ".scheme", "Required", $"The scheme of the {name} is missing");
        }

        if (value is null)
        {
            errors.Add(field + ".value", "Required", $"The {name} is missing");
        }

        if (value is null || (scheme is null && isSchemeMandatory))
        {
            return null;
        }

        if (scheme is not null && value.StartsWith(scheme + SmpIdentifierHelper.UrlSchemeValueSeparator, StringComparison.Ordinal))
        {
            errors.Add(field + ".value", "SchemeInValue", $"The {name} must be entered without its scheme, which has a field of its own");
            return null;
        }

        var identifier = create(scheme, value);
        if (identifier is null)
        {
            errors.Add(field + ".value", "InvalidIdentifier", $"The {name} is not valid");
        }

        return identifier;
    }
}
