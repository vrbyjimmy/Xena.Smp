// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Diagnostics;
using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xena.Smp.Data.Managers;
using Xena.Smp.Identifiers;
using Xena.Smp.Publishing;
using Xena.Smp.Server.Caching;
using Xena.Smp.Server.Sml;
using Xena.Smp.Sml;

namespace Xena.Smp.Server.Rest;

/// <summary>
/// Looks participants up that may be registered at any SMP: finds the SMP in the DNS of the selected SML and answers
/// what it publishes as JSON (<c>/smpquery/…</c> and <c>/businesscardquery/…</c>). Off unless
/// <see cref="SmpRestOptions.RemoteQueryEnabled"/>.
/// </summary>
public sealed partial class SmpRemoteQueryApi(
    SmpOutboundHttp http,
    INaptrResolver resolver,
    SmpPublicDataCache cache,
    SmlInfoManager smlInfos,
    SmpCertificateStores stores,
    TimeProvider time,
    IOptions<SmpServerOptions> options,
    ILogger<SmpRemoteQueryApi> logger)
{
    private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(10);

    private readonly SemaphoreSlim _slots = new(options.Value.Rest.RemoteQueryParallelism);
    private readonly SmpServerOptions _options = options.Value;
    private readonly SmpRestType _type = options.Value.GetRestType();
    private readonly SmpIdentifierFactory _identifiers = SmpIdentifierFactory.Of(options.Value.GetIdentifierType());

    /// <summary>The document types of a participant, and its business card when <paramref name="withBusinessCard"/>.</summary>
    /// <exception cref="SmpNotFoundException">The participant is not in the DNS, or its SMP knows nothing of it.</exception>
    public async Task<JsonObject> GetDocumentTypesAsync(string serviceGroupId, bool withBusinessCard, bool validateSchema, CancellationToken cancellationToken)
    {
        var (participantId, smp) = await FindAsync("getRemoteDocTypes", serviceGroupId, cancellationToken);
        return await MeasureAsync(async () =>
        {
            JsonObject? json = null;
            if (await GetXmlAsync(GetServiceGroupUrl(smp, participantId), validateSchema, cancellationToken) is var (group, _))
            {
                json = SmpQueryJson.ServiceGroup(_type, participantId, GetHrefs(group, smp, participantId), _identifiers);
            }

            if (withBusinessCard && await FindBusinessCardAsync(smp, participantId, cancellationToken) is { } card)
            {
                (json ??= [])["businessCard"] = card;
            }

            return json ?? throw NotFound(participantId, smp);
        }, cancellationToken);
    }

    /// <summary>The endpoints (or the redirect) of a document type of a participant. One redirect to another SMP is followed.</summary>
    /// <exception cref="SmpNotFoundException">The participant is not in the DNS, or its SMP does not know the document type.</exception>
    public async Task<JsonObject> GetServiceMetadataAsync(string serviceGroupId, string documentTypeId, bool validateSchema, bool verifySignature, CancellationToken cancellationToken)
    {
        var (participantId, smp) = await FindAsync("getRemoteServiceInformation", serviceGroupId, cancellationToken);
        var documentType = _identifiers.ParseDocumentTypeIdentifier(documentTypeId?.Trim())
            ?? throw new SmpBadRequestException($"Failed to parse Document Type ID '{documentTypeId}'");
        return await MeasureAsync(async () =>
        {
            var url = $"{GetServiceGroupUrl(smp, participantId)}/services/{Uri.EscapeDataString(documentType.UriEncoded)}";
            if (await GetXmlAsync(url, validateSchema, cancellationToken) is not var (document, bytes))
            {
                throw NotFound(participantId, smp);
            }

            var signer = verifySignature ? Verify(bytes, url) : null;
            var metadata = GetMetadata(document, url);
            if (GetRedirect(metadata) is var (href, isSigner))
            {
                LogRedirect(SmpPublicApiMiddleware.LogEscape(href));
                if (await GetXmlAsync(href, validateSchema, cancellationToken) is not var (target, targetBytes))
                {
                    throw NotFound(participantId, href);
                }

                signer = verifySignature ? Verify(targetBytes, href) : null;
                if (signer is not null && !isSigner(signer))
                {
                    throw Failed(href, "the certificate of its signature is not the one that the redirect names");
                }

                metadata = GetMetadata(target, href);

                // the redirect names the document at the other SMP
                CheckIdentifiers(metadata, participantId, null, href);
            }
            else
            {
                CheckIdentifiers(metadata, participantId, documentType, url);
            }

            try
            {
                var json = SmpQueryJson.ServiceMetadata(_type, participantId, documentType, metadata);
                if (signer is not null)
                {
                    json["signatureCertificateDetails"] = SmpQueryJson.CertificateDetails(signer, time.GetUtcNow());
                }

                return json;
            }
            catch (SmpBadRequestException ex)
            {
                // the answer is wrong, not the request
                throw Failed(url, ex.Message, ex);
            }
        }, cancellationToken);
    }

    /// <summary>The business card of a participant.</summary>
    /// <exception cref="SmpNotFoundException">The participant is not in the DNS or has no business card.</exception>
    public async Task<JsonObject> GetBusinessCardAsync(string serviceGroupId, CancellationToken cancellationToken)
    {
        var (participantId, smp) = await FindAsync("getRemoteBusinessCard", serviceGroupId, cancellationToken);
        return await MeasureAsync(async () => await FindBusinessCardAsync(smp, participantId, cancellationToken) ?? throw NotFound(participantId, smp), cancellationToken);
    }

    private async Task<(ParticipantIdentifier ParticipantId, string Smp)> FindAsync(string action, string serviceGroupId, CancellationToken cancellationToken)
    {
        if (!_options.Rest.RemoteQueryEnabled)
        {
            throw new SmpPreconditionFailedException($"The remote query API is disabled. {action} will not be executed");
        }

        var settings = await cache.GetSettingsAsync(cancellationToken);
        var sml = await smlInfos.GetAsync(settings.SmlInfoId, cancellationToken)
            ?? throw new SmpPreconditionFailedException("Currently no SML is available. Please select it in the settings");
        var participantId = _identifiers.ParseParticipantIdentifier(serviceGroupId?.Trim())
            ?? throw new SmpBadRequestException($"Failed to parse Service Group ID '{serviceGroupId}'");
        var name = BdxlLookup.GetDnsName(participantId, sml.DnsZone);
        try
        {
            var smp = BdxlLookup.GetSmpUrl(name, await resolver.ResolveAsync(name, cancellationToken))
                ?? throw new SmpNotFoundException($"The participant '{participantId.UriEncoded}' is not registered in the DNS zone '{sml.DnsZone}'");
            LogQuery(action, SmpPublicApiMiddleware.LogEscape(participantId.UriEncoded), SmpPublicApiMiddleware.LogEscape(smp));
            return (participantId, smp.TrimEnd('/'));
        }
        catch (IOException ex)
        {
            throw new SmpInternalErrorException($"The DNS can not be asked for '{name}': {ex.Message}", ex);
        }
    }

    private async Task<JsonObject> MeasureAsync(Func<Task<JsonObject>> query, CancellationToken cancellationToken)
    {
        if (!await _slots.WaitAsync(MaxWait, cancellationToken))
        {
            throw new SmpServiceUnavailableException("Too many queries of other SMPs run at the moment. Try again later");
        }

        try
        {
            return await MeasureAsync(query);
        }
        finally
        {
            _slots.Release();
        }
    }

    private async Task<JsonObject> MeasureAsync(Func<Task<JsonObject>> query)
    {
        var started = time.GetUtcNow();
        var watch = Stopwatch.StartNew();
        var json = await query();
        json["queryDateTime"] = started.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        json["queryDurationMillis"] = watch.ElapsedMilliseconds;
        return json;
    }

    private async Task<byte[]?> GetAsync(string url, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            throw Failed(url, "this is no http or https URL");
        }

        try
        {
            var (status, body) = await http.GetRemoteAsync(uri, cancellationToken);
            return status switch
            {
                StatusCodes.Status200OK => body,
                StatusCodes.Status404NotFound => null,
                _ => throw Failed(url, "HTTP status " + status.ToString(CultureInfo.InvariantCulture)),
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutException or IOException)
        {
            throw Failed(url, ex.Message, ex);
        }
    }

    private async Task<(XDocument Document, byte[] Bytes)?> GetXmlAsync(string url, bool validateSchema, CancellationToken cancellationToken)
    {
        if (await GetAsync(url, cancellationToken) is not { } bytes)
        {
            return null;
        }

        try
        {
            var document = SmpXmlReader.Parse(bytes);
            var errors = validateSchema ? SmpXmlSchemas.Validate(document) : [];
            return errors.Count == 0 ? (document, bytes) : throw Failed(url, "the answer is not valid: " + string.Join("; ", errors.Take(3)));
        }
        catch (SmpBadRequestException ex)
        {
            throw Failed(url, ex.InnerException?.Message ?? ex.Message, ex);
        }
    }

    private async Task<JsonObject?> FindBusinessCardAsync(string smp, ParticipantIdentifier participantId, CancellationToken cancellationToken)
    {
        var url = $"{smp}/businesscard/{Uri.EscapeDataString(participantId.UriEncoded)}";
        if (await GetAsync(url, cancellationToken) is not { } bytes)
        {
            return null;
        }

        try
        {
            return SmpQueryJson.BusinessCard(SmpXmlReader.ReadBusinessCard(SmpXmlReader.Parse(bytes)));
        }
        catch (SmpBadRequestException ex)
        {
            throw Failed(url, ex.Message, ex);
        }
    }

    private string GetServiceGroupUrl(string smp, ParticipantIdentifier participantId) => $"{smp}/{_type.GetQueryPathPrefix()}{Uri.EscapeDataString(participantId.UriEncoded)}";

    private IEnumerable<string> GetHrefs(XDocument group, string smp, ParticipantIdentifier participantId)
    {
        var root = group.Root!;
        if (_type == SmpRestType.Bdxr2)
        {
            // it has the document types themselves
            return root.Elements(SmpNamespaces.Bdxr2Aggregate + "ServiceReference").Elements(SmpNamespaces.Bdxr2Basic + "ID")
                .Select(id => $"{GetServiceGroupUrl(smp, participantId)}/services/{Uri.EscapeDataString(SmpIdentifierHelper.GetUriEncoded(id.Attribute("schemeID")?.Value, id.Value.Trim()))}");
        }

        var ns = _type == SmpRestType.Peppol ? SmpNamespaces.PeppolSmp : SmpNamespaces.Bdxr1;
        return root.Elements(ns + "ServiceMetadataReferenceCollection").Elements(ns + "ServiceMetadataReference").Attributes("href").Select(a => a.Value.Trim());
    }

    private XElement GetMetadata(XDocument document, string url)
    {
        var root = document.Root!;
        var metadata = _type switch
        {
            SmpRestType.Peppol when root.Name == SmpNamespaces.PeppolSmp + "SignedServiceMetadata" => root.Element(SmpNamespaces.PeppolSmp + "ServiceMetadata"),
            SmpRestType.Bdxr1 when root.Name == SmpNamespaces.Bdxr1 + "SignedServiceMetadata" => root.Element(SmpNamespaces.Bdxr1 + "ServiceMetadata"),
            SmpRestType.Bdxr2 when root.Name == SmpNamespaces.Bdxr2ServiceMetadata + "ServiceMetadata" => root,
            _ => null,
        };
        return metadata ?? throw Failed(url, $"the answer is a '{root.Name}' and no service metadata");
    }

    // else signed metadata of someone else could be passed off as that of the participant
    private void CheckIdentifiers(XElement metadata, ParticipantIdentifier participantId, DocumentTypeIdentifier? documentType, string url)
    {
        XElement? participant, document;
        if (_type == SmpRestType.Bdxr2)
        {
            (participant, document) = (metadata.Element(SmpNamespaces.Bdxr2Basic + "ParticipantID"), metadata.Element(SmpNamespaces.Bdxr2Basic + "ID"));
        }
        else
        {
            var (ns, ids) = _type == SmpRestType.Peppol ? (SmpNamespaces.PeppolSmp, SmpNamespaces.PeppolIds) : (SmpNamespaces.Bdxr1, SmpNamespaces.Bdxr1);
            if (metadata.Element(ns + "ServiceInformation") is not { } information)
            {
                // another redirect, which is told
                return;
            }

            (participant, document) = (information.Element(ids + "ParticipantIdentifier"), information.Element(ids + "DocumentIdentifier"));
        }

        if (!string.Equals(GetId(participant), participantId.UriEncoded, StringComparison.OrdinalIgnoreCase))
        {
            throw Failed(url, $"the answer is about the participant '{GetId(participant)}'");
        }

        // some schemes are case insensitive: both are then written the same way
        if (documentType is not null && (_identifiers.ParseDocumentTypeIdentifier(GetId(document))?.UriEncoded ?? GetId(document)) != documentType.UriEncoded)
        {
            throw Failed(url, $"the answer is about the document type '{GetId(document)}'");
        }

        string GetId(XElement? id) => SmpIdentifierHelper.GetUriEncoded(id?.Attribute(_type == SmpRestType.Bdxr2 ? "schemeID" : "scheme")?.Value, id?.Value.Trim() ?? string.Empty);
    }

    // OASIS BDXR SMP 2 has a redirect for each process: it is told, not followed
    private (string Href, Func<X509Certificate2, bool> IsSigner)? GetRedirect(XElement metadata)
    {
        var ns = _type == SmpRestType.Peppol ? SmpNamespaces.PeppolSmp : SmpNamespaces.Bdxr1;
        if (_type == SmpRestType.Bdxr2 || metadata.Element(ns + "Redirect") is not { } redirect)
        {
            return null;
        }

        var uid = redirect.Element(ns + "CertificateUID")?.Value.Trim();
        return (redirect.Attribute("href")?.Value.Trim() ?? string.Empty, c => string.IsNullOrEmpty(uid) || IsSubject(c, uid));
    }

    // a name can be written in many ways: what counts are its parts
    private static bool IsSubject(X509Certificate2 certificate, string uid)
    {
        if (uid == certificate.Subject || uid == SmpXmlSigner.GetRfc2253Name(certificate.SubjectName))
        {
            return true;
        }

        try
        {
            return Parts(new X500DistinguishedName(uid)).SetEquals(Parts(certificate.SubjectName));
        }
        catch (CryptographicException)
        {
            return false;
        }

        static HashSet<string> Parts(X500DistinguishedName name) => [.. name.EnumerateRelativeDistinguishedNames().Where(p => !p.HasMultipleElements).Select(p => p.GetSingleElementType().Value + "=" + Decode(p.GetSingleElementValue()))];

        // Java writes the value of a type that it does not know as its bytes
        static string? Decode(string? value)
        {
            if (value is not ['#', .. var hex] || hex.Length < 4 || hex.Length % 2 != 0 || !hex.All(char.IsAsciiHexDigit))
            {
                return value;
            }

            try
            {
                var bytes = Convert.FromHexString(hex);
                return AsnDecoder.ReadCharacterString(bytes, AsnEncodingRules.BER, (UniversalTagNumber)bytes[0], out _);
            }
            catch (Exception ex) when (ex is AsnContentException or ArgumentException)
            {
                return value;
            }
        }
    }

    /// <summary>
    /// The certificate that signed the answer. Its authority is checked when <c>Smp:Truststore</c> is configured; else
    /// the caller learns whose certificate it is.
    /// </summary>
    private X509Certificate2 Verify(byte[] bytes, string url)
    {
        X509Certificate2? signer;
        try
        {
            if (!SmpXmlSigner.Verify(bytes, out signer) || signer is null)
            {
                throw Failed(url, "its signature is not valid");
            }
        }
        catch (Exception ex) when (ex is CryptographicException or XmlException or FormatException)
        {
            throw Failed(url, "its signature can not be read: " + ex.Message, ex);
        }

        var truststore = stores.Truststore;
        if (truststore.Certificates.Count == 0)
        {
            return truststore.Error is null ? signer : throw new SmpInternalErrorException($"'{truststore.Path}' can not be loaded: {truststore.Error}");
        }

        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.CustomTrustStore.AddRange(truststore.Certificates.ToArray());
        chain.ChainPolicy.DisableCertificateDownloads = true;
        return chain.Build(signer) ? signer : throw Failed(url, $"the certificate of its signature, '{signer.Subject}', is not trusted: {string.Join(", ", chain.ChainStatus.Select(s => s.Status).Distinct())}");
    }

    private static SmpNotFoundException NotFound(ParticipantIdentifier participantId, string smp) => new($"The SMP at '{smp}' has nothing of this kind for '{participantId.UriEncoded}'");

    private static SmpInternalErrorException Failed(string url, string reason, Exception? inner = null) => new($"The query of '{url}' failed: {reason}", inner);

    [LoggerMessage(Level = LogLevel.Information, Message = "[QueryAPI] {Action} of '{ParticipantId}' at '{Smp}'")]
    private partial void LogQuery(string action, string participantId, string smp);

    [LoggerMessage(Level = LogLevel.Information, Message = "[QueryAPI] Following the redirect to '{Url}'")]
    private partial void LogRedirect(string url);
}
