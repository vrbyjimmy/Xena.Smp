// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Xena.Smp.Identifiers;
using Xena.Smp.Publishing;
using Xena.Smp.Server.Caching;
using Xena.Smp.Server.Telemetry;

namespace Xena.Smp.Server.Rest;

/// <summary>
/// The public read REST API of the SMP (the GET and HEAD queries of <c>SMPRestFilter</c> of phoss-SMP): service group,
/// service metadata (signed), complete service group and business card. Any other request goes on to the next
/// middleware.
/// </summary>
public sealed partial class SmpPublicApiMiddleware
{
    /// <summary>The content type of all XML responses.</summary>
    public const string XmlContentType = "text/xml; charset=UTF-8";

    /// <summary>First path segments that are never a service group (the other parts of the application).</summary>
    public static readonly IReadOnlySet<string> ReservedSegments = new HashSet<string>(StringComparer.Ordinal)
    {
        "admin", "ajax", "api", "favicon.ico", "go", "health", "logout", "openapi", "ping", "public", "scalar", "secure", "smp-ready",
        "smp-status", "smpquery", "businesscardquery", "smp-cspreporting", "stream", "user", "userupload", ".well-known",
    };

    private readonly RequestDelegate _next;
    private readonly SmpPublicDataCache _cache;
    private readonly SmpSigningKey _signingKey;
    private readonly SmpServerOptions _options;
    private readonly SmpRestType _restType;
    private readonly SmpIdentifierFactory _identifiers;
    private readonly SmpXmlOptions _xmlOptions;
    private readonly TimeProvider _time;
    private readonly DateTimeOffset _globalLastModified;
    private readonly ILogger<SmpPublicApiMiddleware> _logger;
    private volatile Variant? _variant;

    /// <summary>Creates the middleware.</summary>
    public SmpPublicApiMiddleware(
        RequestDelegate next,
        SmpPublicDataCache cache,
        SmpSigningKey signingKey,
        IOptions<SmpServerOptions> options,
        TimeProvider time,
        ILogger<SmpPublicApiMiddleware> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(time);
        _next = next;
        _cache = cache;
        _signingKey = signingKey;
        _options = options.Value;
        _restType = _options.GetRestType();
        _identifiers = SmpIdentifierFactory.Of(_options.GetIdentifierType());
        _xmlOptions = _options.GetXmlOptions();
        _time = time;

        // as phoss-SMP: nothing is older than the start of the server (its signing key may have changed)
        _globalLastModified = time.GetUtcNow();
        _logger = logger;
    }

    private enum Query
    {
        ServiceGroup,
        ServiceMetadata,
        CompleteServiceGroup,
        BusinessCard,
    }

    /// <summary>Answers a query of the API or calls the next middleware.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var isHead = HttpMethods.IsHead(context.Request.Method);
        if (!isHead && !HttpMethods.IsGet(context.Request.Method))
        {
            await _next(context);
            return;
        }

        var segments = GetPathSegments(context);
        if (segments is null || Match(segments, isHead) is not { } match)
        {
            await _next(context);
            return;
        }

        SmpTelemetry.SetRoute(context, GetRouteTemplate(match.Query));
        try
        {
            switch (match.Query)
            {
                case Query.ServiceGroup:
                    await ServiceGroupAsync(context, match.ServiceGroupId, isHead);
                    break;
                case Query.ServiceMetadata:
                    await ServiceMetadataAsync(context, match.ServiceGroupId, match.DocumentTypeId!, isHead);
                    break;
                case Query.CompleteServiceGroup:
                    await CompleteServiceGroupAsync(context, match.ServiceGroupId);
                    break;
                default:
                    await BusinessCardAsync(context, match.ServiceGroupId);
                    break;
            }
        }
        catch (SmpServerException ex)
        {
            await WriteErrorAsync(context, ex);
        }
    }

    /// <summary>
    /// The percent-decoded segments of the path below the path base, from the raw request target so that an encoded
    /// slash stays in its segment; <c>null</c> when the path can not be decoded.
    /// </summary>
    public static IReadOnlyList<string>? GetPathSegments(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var raw = context.Features.Get<IHttpRequestFeature>()?.RawTarget;
        if (string.IsNullOrEmpty(raw) || raw[0] != '/')
        {
            return GetDecodedPathSegments(context);
        }

        var query = raw.IndexOf('?', StringComparison.Ordinal);
        var path = query >= 0 ? raw[..query] : raw;
        var pathBase = context.Request.PathBase;
        if (pathBase.HasValue)
        {
            var encodedBase = pathBase.ToUriComponent();
            if (!path.StartsWith(encodedBase, StringComparison.OrdinalIgnoreCase))
            {
                return GetDecodedPathSegments(context);
            }

            path = path[encodedBase.Length..];
        }

        if (path.Length < 2 || path[0] != '/')
        {
            return null;
        }

        var parts = path[1..].Split('/');
        var result = new string[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            var decoded = SmpUrlCoder.DecodePath(parts[i]);
            if (decoded is null)
            {
                return null;
            }

            result[i] = decoded;
        }

        return result;
    }

    /// <summary>
    /// The segments of the path the server has decoded but for encoded slashes. Not by <c>ToUriComponent</c>: it takes a
    /// percent sign before two hexadecimal digits for an encoding, and a migration key may have one.
    /// </summary>
    private static string[]? GetDecodedPathSegments(HttpContext context)
    {
        var path = context.Request.Path.Value;
        return path is { Length: > 1 }
            ? [.. path[1..].Split('/').Select(s => s.Replace("%2F", "/", StringComparison.OrdinalIgnoreCase))]
            : null;
    }

    private string GetRouteTemplate(Query query)
    {
        var prefix = _restType.GetQueryPathPrefix().Trim('/');
        var root = prefix.Length == 0 ? string.Empty : "/" + prefix;
        return query switch
        {
            Query.ServiceGroup => root + "/{ServiceGroupId}",
            Query.ServiceMetadata => root + "/{ServiceGroupId}/services/{DocumentTypeId}",
            Query.CompleteServiceGroup => "/complete/{ServiceGroupId}",
            _ => "/businesscard/{ServiceGroupId}",
        };
    }

    private (Query Query, string ServiceGroupId, string? DocumentTypeId)? Match(IReadOnlyList<string> segments, bool isHead)
    {
        if (!isHead && segments.Count == 2 && segments[1].Length > 0)
        {
            if (segments[0] == "businesscard")
            {
                return (Query.BusinessCard, segments[1], null);
            }

            if (segments[0] == "complete")
            {
                return _restType.HasCompleteServiceGroup() ? (Query.CompleteServiceGroup, segments[1], null) : null;
            }
        }

        if (isHead && !_options.Rest.IsAnyHttpCachingEnabled)
        {
            return null;
        }

        var start = 0;
        var prefix = _restType.GetQueryPathPrefix().TrimEnd('/');
        if (prefix.Length > 0)
        {
            if (segments.Count < 2 || segments[0] != prefix)
            {
                return null;
            }

            start = 1;
        }

        var count = segments.Count - start;
        var serviceGroupId = segments[start];
        if (serviceGroupId.Length == 0 || (start == 0 && ReservedSegments.Contains(serviceGroupId)))
        {
            return null;
        }

        if (count == 1)
        {
            return (Query.ServiceGroup, serviceGroupId, null);
        }

        if (count == 3 && segments[start + 1] == "services" && segments[start + 2].Length > 0)
        {
            return (Query.ServiceMetadata, serviceGroupId, segments[start + 2]);
        }

        return null;
    }

    private async Task<SmpPublicParticipant> GetParticipantAsync(HttpContext context, string serviceGroupId)
    {
        var participantId = _identifiers.ParseParticipantIdentifier(serviceGroupId?.Trim())
            ?? throw new SmpBadRequestException($"Failed to parse Service Group ID '{serviceGroupId}'");
        return await _cache.GetParticipantAsync(participantId, context.RequestAborted)
            ?? throw new SmpNotFoundException($"Service Group '{serviceGroupId}' is not registered on this SMP");
    }

    private async Task ServiceGroupAsync(HttpContext context, string serviceGroupId, bool isHead)
    {
        var participant = await GetParticipantAsync(context, serviceGroupId);
        var url = new SmpPublicUrl(context.Request, _options);
        if (isHead)
        {
            await WriteHeadAsync(context, url, participant.LastModified);
            return;
        }

        LogQuery("GET", serviceGroupId);
        var document = SmpXmlWriter.ServiceGroup(_restType, participant, d => url.GetServiceMetadataHref(participant.ParticipantId, d));
        await WriteAsync(context, GetBytes(context, document), url, participant.LastModified, true);
    }

    private async Task ServiceMetadataAsync(HttpContext context, string serviceGroupId, string documentTypeId, bool isHead)
    {
        var participant = await GetParticipantAsync(context, serviceGroupId);
        var docTypeId = _identifiers.ParseDocumentTypeIdentifier(documentTypeId.Trim())
            ?? throw new SmpBadRequestException($"Failed to parse Document Type ID '{documentTypeId}'");
        var hasMetadata = participant.GetRedirect(docTypeId) is not null
            || participant.GetServiceInformation(docTypeId) is { TotalEndpointCount: > 0 };
        if (!hasMetadata)
        {
            throw new SmpNotFoundException($"Service Information for '{serviceGroupId}' and '{documentTypeId}' is not registered on this SMP");
        }

        var url = new SmpPublicUrl(context.Request, _options);
        if (isHead)
        {
            await WriteHeadAsync(context, url, participant.LastModified);
            return;
        }

        LogQuery("GET", serviceGroupId + "/services/" + documentTypeId);
        if (IsJson(context))
        {
            // a signature is one of XML: the JSON is what is signed there, without it
            var root = SmpXmlWriter.ServiceMetadata(_restType, participant, docTypeId, _xmlOptions)!.Root!;
            var metadata = root.Name == SmpXmlReader.GetServiceMetadataName(_restType) ? root : root.Element(SmpXmlReader.GetServiceMetadataName(_restType))!;
            await WriteAsync(context, SmpRestIo.ToBytes(SmpXmlJson.ToJson(metadata)), url, participant.LastModified, true);
            return;
        }

        var signer = _signingKey.Signer ?? throw new SmpInternalErrorException("The SMP has no key to sign the response");
        var bytes = await GetSignedAsync(participant, docTypeId, signer);
        await WriteAsync(context, bytes, url, participant.LastModified, true);
    }

    private Task<byte[]> GetSignedAsync(SmpPublicParticipant participant, DocumentTypeIdentifier documentTypeId, SmpXmlSigner signer)
        => _cache.GetSignedAsync(participant, documentTypeId, GetVariant(signer), () =>
        {
            var document = SmpXmlWriter.ServiceMetadata(_restType, participant, documentTypeId, _xmlOptions)
                ?? throw new SmpNotFoundException($"Service Information for '{participant.ParticipantId.UriEncoded}' and '{documentTypeId.UriEncoded}' is not registered on this SMP");
            using (SmpTelemetry.Source.StartActivity("smp.sign"))
            {
                return signer.SignToBytes(document, _restType);
            }
        });

    /// <summary>What a signed response depends on beside the data: nodes that differ in it never share one.</summary>
    private string GetVariant(SmpXmlSigner signer)
    {
        if (_variant is { } variant && ReferenceEquals(variant.Signer, signer))
        {
            return variant.Value;
        }

        var text = string.Join(
            '\n',
            SmpExchangeApi.SmpVersion,
            _restType,
            signer.Certificate.GetCertHashString(HashAlgorithmName.SHA256),
            _xmlOptions.Bdxr2CertificateMimeCode,
            _xmlOptions.Bdxr2CertificateTypeCode,
            _xmlOptions.TimeZone.Id,
            _xmlOptions.HrAccessPointOib);
        var value = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)).AsSpan(0, 16));
        _variant = new(signer, value);
        return value;
    }

    private sealed record Variant(SmpXmlSigner Signer, string Value);

    private async Task CompleteServiceGroupAsync(HttpContext context, string serviceGroupId)
    {
        var participant = await GetParticipantAsync(context, serviceGroupId);
        LogQuery("GET", "complete/" + serviceGroupId);
        var url = new SmpPublicUrl(context.Request, _options);
        var document = SmpXmlWriter.CompleteServiceGroup(_restType, participant, d => url.GetServiceMetadataHref(participant.ParticipantId, d));
        await WriteAsync(context, GetBytes(context, document), url, participant.LastModified, false);
    }

    private async Task BusinessCardAsync(HttpContext context, string serviceGroupId)
    {
        var settings = await _cache.GetSettingsAsync(context.RequestAborted);
        if (!settings.DirectoryIntegrationEnabled)
        {
            throw new SmpPreconditionFailedException("The Peppol Directory integration is disabled. getBusinessCard will not be executed");
        }

        var participant = await GetParticipantAsync(context, serviceGroupId);
        var businessCard = participant.BusinessCard
            ?? throw new SmpNotFoundException($"No Business Card assigned to Service Group '{serviceGroupId}'");
        LogQuery("GET", "businesscard/" + serviceGroupId);
        var bytes = GetBytes(context, SmpXmlWriter.BusinessCard(participant.ParticipantId, businessCard));
        context.Response.Headers.Append(HeaderNames.Vary, HeaderNames.Accept);
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = GetContentType(context);
        context.Response.ContentLength = bytes.Length;
        await context.Response.Body.WriteAsync(bytes, context.RequestAborted);
    }

    private static bool IsJson(HttpContext context) => SmpRestIo.GetFormat(context, SmpRestFormat.Xml) == SmpRestFormat.Json;

    private static byte[] GetBytes(HttpContext context, XDocument document)
        => IsJson(context) ? SmpRestIo.ToBytes(SmpXmlJson.ToJson(document.Root!)) : SmpXmlWriter.ToBytes(document);

    private static string GetContentType(HttpContext context) => IsJson(context) ? SmpRestIo.JsonContentType : XmlContentType;

    private async Task WriteAsync(HttpContext context, byte[] bytes, SmpPublicUrl url, DateTimeOffset? lastModified, bool withLastModified)
    {
        var response = context.Response;
        if (ApplyCachingHeaders(context, url, bytes, withLastModified ? lastModified : null, withLastModified))
        {
            return;
        }

        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = GetContentType(context);
        response.ContentLength = bytes.Length;
        await response.Body.WriteAsync(bytes, context.RequestAborted);
    }

    private Task WriteHeadAsync(HttpContext context, SmpPublicUrl url, DateTimeOffset? lastModified)
    {
        if (!ApplyCachingHeaders(context, url, null, lastModified, true))
        {
            context.Response.StatusCode = StatusCodes.Status200OK;
            context.Response.ContentType = GetContentType(context);
        }

        return Task.CompletedTask;
    }

    /// <summary>The HTTP caching headers as <c>SMPRestHttpCacheHelper</c> of phoss-SMP. Returns whether the answer is 304.</summary>
    private bool ApplyCachingHeaders(HttpContext context, SmpPublicUrl url, byte[]? bytes, DateTimeOffset? lastModified, bool withLastModified)
    {
        var rest = _options.Rest;
        var headers = context.Response.Headers;
        headers.Append(HeaderNames.Vary, HeaderNames.Accept);
        if (!rest.IsAnyHttpCachingEnabled)
        {
            return false;
        }

        headers.CacheControl = rest.HttpCacheMaxAge > TimeSpan.Zero
            ? "public, max-age=" + ((long)Math.Min(rest.HttpCacheMaxAge.TotalSeconds, int.MaxValue)).ToString(CultureInfo.InvariantCulture)
            : "no-cache";
        switch (url.Mode)
        {
            case SmpPublicUrlMode.XForwardedHeader:
                headers.Append(HeaderNames.Vary, "X-Forwarded-Proto, X-Forwarded-Host, X-Forwarded-Port");
                break;
            case SmpPublicUrlMode.ForwardedHeader:
                headers.Append(HeaderNames.Vary, "Forwarded");
                break;
        }

        headers.Append(HeaderNames.Vary, HeaderNames.AcceptEncoding);
        var ifNoneMatch = context.Request.Headers.IfNoneMatch.FirstOrDefault();
        var notModified = false;
        if (rest.HttpCacheETag && bytes is not null)
        {
            // weak: the same for the compressed and the plain body
            var etag = "W/\"" + Convert.ToHexStringLower(SHA256.HashData(bytes)) + "\"";
            headers.ETag = etag;
            notModified = IsIfNoneMatch(ifNoneMatch, etag);
        }

        if (rest.HttpCacheLastModified && withLastModified
            && GetLastModifiedHeaderValue(lastModified, _globalLastModified, _time.GetUtcNow()) is { } value)
        {
            headers.LastModified = value.ToString("R", CultureInfo.InvariantCulture);
            if (ifNoneMatch is null && IsNotModifiedSince(context.Request.Headers.IfModifiedSince.FirstOrDefault(), value))
            {
                notModified = true;
            }
        }

        if (notModified)
        {
            context.Response.StatusCode = StatusCodes.Status304NotModified;
        }

        return notModified;
    }

    /// <summary>Whether an <c>If-None-Match</c> header matches the ETag (weak comparison).</summary>
    public static bool IsIfNoneMatch(string? ifNoneMatch, string etag)
    {
        var value = ifNoneMatch?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        if (value == "*")
        {
            return true;
        }

        return value.Split(',').Any(part => StripWeak(part.Trim()) == StripWeak(etag));
    }

    private static string StripWeak(string etag) => etag.StartsWith("W/", StringComparison.Ordinal) ? etag[2..] : etag;

    /// <summary>Whether an <c>If-Modified-Since</c> header (IMF-fixdate) is not older than the last change.</summary>
    public static bool IsNotModifiedSince(string? ifModifiedSince, DateTimeOffset lastModified)
    {
        var value = ifModifiedSince?.Trim();
        return !string.IsNullOrEmpty(value)
            && DateTimeOffset.TryParseExact(value, "R", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var since)
            && lastModified <= since;
    }

    /// <summary>
    /// The <c>Last-Modified</c> value: the later of the last change of the participant and the start of the server,
    /// in whole seconds; <c>null</c> while it is in the current second (a change in the same second would be missed).
    /// </summary>
    public static DateTimeOffset? GetLastModifiedHeaderValue(DateTimeOffset? participantLastModified, DateTimeOffset globalLastModified, DateTimeOffset now)
    {
        var effective = participantLastModified is { } p && p > globalLastModified ? p : globalLastModified;
        var truncated = TruncateToSeconds(effective.ToUniversalTime());
        return truncated < TruncateToSeconds(now.ToUniversalTime()) ? truncated : null;
    }

    private static DateTimeOffset TruncateToSeconds(DateTimeOffset value)
        => new(value.Ticks - (value.Ticks % TimeSpan.TicksPerSecond), value.Offset);

    private async Task WriteErrorAsync(HttpContext context, SmpServerException ex)
    {
        var status = GetStatusCode(ex, context.Request.Method, _options.Rest.DeleteNotFoundOk);
        LogQueryFailed(GetLogLevel(status), context.Request.Method, LogEscape(context.Request.Path.Value), status, LogEscape(ex.Message), _options.Rest.LogExceptions ? ex : null);
        await WriteErrorAsync(context, ex, status, _options.Rest.PayloadOnError);
    }

    /// <summary>
    /// The HTTP status of an error, as the <c>SMPRestExceptionMapper</c> of phoss-SMP: 403 for failed authentication,
    /// 404 (or 204 for a DELETE when <paramref name="deleteNotFoundOk"/>), 400, 409, 412, 503 and else 500; besides 429 for too many wrong passwords.
    /// </summary>
    public static int GetStatusCode(SmpServerException exception, string method, bool deleteNotFoundOk) => exception switch
    {
        SmpUnauthorizedException => StatusCodes.Status403Forbidden,
        SmpTooManyAttemptsException => StatusCodes.Status429TooManyRequests,
        SmpNotFoundException when deleteNotFoundOk && HttpMethods.IsDelete(method) => StatusCodes.Status204NoContent,
        SmpNotFoundException => StatusCodes.Status404NotFound,
        SmpBadRequestException => StatusCodes.Status400BadRequest,
        SmpConflictException or SmpOutdatedException => StatusCodes.Status409Conflict,
        SmpPreconditionFailedException => StatusCodes.Status412PreconditionFailed,
        SmpServiceUnavailableException => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status500InternalServerError,
    };

    /// <summary>An answer 500 is an error of the server; the others tell what is wrong with the request, or to come again.</summary>
    public static LogLevel GetLogLevel(int status) => status == StatusCodes.Status500InternalServerError ? LogLevel.Error : LogLevel.Information;

    /// <summary>Writes an error response: the status and, when <paramref name="payloadOnError"/>, the message as text.</summary>
    public static async Task WriteErrorAsync(HttpContext context, SmpServerException exception, int status, bool payloadOnError)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(exception);
        var response = context.Response;
        response.Clear();
        response.StatusCode = status;
        response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
        if (status is StatusCodes.Status503ServiceUnavailable or StatusCodes.Status429TooManyRequests)
        {
            response.Headers.RetryAfter = "60";
        }

        if (payloadOnError && status != StatusCodes.Status204NoContent && !string.IsNullOrEmpty(exception.Message)
            && !HttpMethods.IsHead(context.Request.Method))
        {
            // a text as phoss-SMP, but for a client that asks for JSON
            response.Headers.Append(HeaderNames.Vary, HeaderNames.Accept);
            var isJson = IsJson(context) && !SmpRestIo.PrefersText(context);
            var bytes = isJson ? SmpRestIo.ToBytes(new JsonObject { ["status"] = status, ["message"] = exception.Message }) : Encoding.UTF8.GetBytes(exception.Message);
            response.ContentType = isJson ? SmpRestIo.JsonContentType : "text/plain; charset=UTF-8";
            response.ContentLength = bytes.Length;
            await response.Body.WriteAsync(bytes, context.RequestAborted);
        }
    }

    /// <summary>A value of the request made safe for a log line (CWE-117).</summary>
    public static string LogEscape(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            // control characters, and line and paragraph separators and formatting (bidi) characters that viewers may break on
            if (char.IsControl(c) || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.LineSeparator
                or System.Globalization.UnicodeCategory.ParagraphSeparator or System.Globalization.UnicodeCategory.Format)
            {
                builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    private void LogQuery(string method, string path) => LogQueryCore(method, LogEscape(path));

    [LoggerMessage(Level = LogLevel.Debug, Message = "[REST API] {Method} /{Path}")]
    private partial void LogQueryCore(string method, string path);

    [LoggerMessage(Message = "[REST API] {Method} {Path} answered {Status}: {Reason}")]
    private partial void LogQueryFailed(LogLevel level, string method, string path, int status, string reason, Exception? exception);
}
