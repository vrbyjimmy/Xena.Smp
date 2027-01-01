// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;
using Xena.Smp.Publishing;

namespace Xena.Smp.Server.Rest;

/// <summary>The two formats of the REST API.</summary>
public enum SmpRestFormat
{
    /// <summary>XML.</summary>
    Xml,

    /// <summary>JSON.</summary>
    Json,
}

/// <summary>Reading requests and writing responses of the management REST API.</summary>
public static class SmpRestIo
{
    /// <summary>The content type of JSON responses.</summary>
    public const string JsonContentType = "application/json; charset=UTF-8";

    /// <summary>The content type of XML responses but those of the public queries.</summary>
    public const string XmlContentType = "application/xml; charset=UTF-8";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>
    /// The format that the <c>Accept</c> header asks for. <paramref name="usual"/> when it prefers neither; a format that it names goes
    /// before one that only a wildcard allows. A page of a browser (<c>text/html</c>) gets the usual one.
    /// </summary>
    public static SmpRestFormat GetFormat(HttpContext context, SmpRestFormat usual)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (GetAccepted(context) is not { } types)
        {
            return usual;
        }

        var json = Weigh(types, "application/json");
        return Weigh(types, "text/html") is { Exactness: 2 } page && page.CompareTo(json) > 0 ? usual : Weigh(types, "application/xml", "text/xml").CompareTo(json) switch
        {
            > 0 => SmpRestFormat.Xml,
            < 0 => SmpRestFormat.Json,
            _ => usual,
        };
    }

    /// <summary>Whether the <c>Accept</c> header names a plain text and prefers it to XML and JSON.</summary>
    public static bool PrefersText(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return GetAccepted(context) is { } types && Weigh(types, "text/plain") is { Exactness: 2 } text
            && text.CompareTo(Weigh(types, "application/xml", "text/xml", "application/json")) > 0;
    }

    private static IList<MediaTypeHeaderValue>? GetAccepted(HttpContext context)
        => context.Request.Headers.Accept is { Count: > 0 } accept && MediaTypeHeaderValue.TryParseList([.. accept.OfType<string>()], out var types) ? types : null;

    // the quality of the most exact range that has one of the types, and how exact it is; parameters as the charset do not matter
    private static (double Quality, int Exactness) Weigh(IList<MediaTypeHeaderValue> accepted, params ReadOnlySpan<string> names)
    {
        var best = (Quality: 0.0, Exactness: 0);
        foreach (var name in names)
        {
            var type = new MediaTypeHeaderValue(name);
            var found = accepted.Where(t => type.IsSubsetOf(new MediaTypeHeaderValue(t.MediaType)))
                .Select(t => (Quality: t.Quality ?? 1.0, Exactness: t.MatchesAllTypes ? 0 : t.MatchesAllSubTypes ? 1 : 2))
                .OrderByDescending(t => t.Exactness).ThenByDescending(t => t.Quality).FirstOrDefault();
            best = found.Quality > 0 && found.CompareTo(best) > 0 ? found : best;
        }

        return best;
    }

    /// <summary>The format of the body by its <c>Content-Type</c>; <paramref name="usual"/> when that is neither.</summary>
    public static SmpRestFormat GetBodyFormat(HttpContext context, SmpRestFormat usual)
    {
        ArgumentNullException.ThrowIfNull(context);
        return !MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var type) ? usual
            : type.MediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase) || type.Suffix.Equals("json", StringComparison.OrdinalIgnoreCase) ? SmpRestFormat.Json
            : type.SubType.Equals("xml", StringComparison.OrdinalIgnoreCase) || type.Suffix.Equals("xml", StringComparison.OrdinalIgnoreCase) ? SmpRestFormat.Xml
            : usual;
    }

    /// <summary>Reads the whole body, at most <paramref name="maxSize"/> bytes.</summary>
    /// <exception cref="SmpBadRequestException">The body is larger.</exception>
    public static async Task<byte[]> ReadBodyAsync(HttpContext context, long maxSize)
    {
        ArgumentNullException.ThrowIfNull(context);
        var request = context.Request;
        if (request.ContentLength > maxSize)
        {
            throw new SmpBadRequestException($"The request body is larger than {maxSize} bytes");
        }

        // the server's own limit (about 28.6 MB on Kestrel) would cut a large import short
        if (context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = maxSize;
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
        {
            if (buffer.Length + read > maxSize)
            {
                throw new SmpBadRequestException($"The request body is larger than {maxSize} bytes");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    /// <summary>Reads the body as XML (no DTD, no external entities).</summary>
    public static async Task<XDocument> ReadXmlAsync(HttpContext context, long maxSize)
    {
        var bytes = await ReadBodyAsync(context, maxSize);
        if (bytes.Length == 0)
        {
            throw new SmpBadRequestException("No request body provided");
        }

        return SmpXmlReader.Parse(bytes);
    }

    /// <summary>Reads a document of the schemas that was sent as XML or as JSON.</summary>
    /// <param name="context">The request.</param>
    /// <param name="root">The name of the document, which JSON does not have.</param>
    /// <param name="maxSize">The largest body.</param>
    /// <param name="format">The format; <c>null</c> = by the content type, else XML.</param>
    public static async Task<XDocument> ReadDocumentAsync(HttpContext context, XName root, long maxSize, SmpRestFormat? format = null)
        => (format ?? GetBodyFormat(context, SmpRestFormat.Xml)) == SmpRestFormat.Json
            ? SmpXmlJson.ToXml(root, await ReadJsonObjectAsync(context, maxSize))
            : await ReadXmlAsync(context, maxSize);

    /// <summary>Reads an object of simple values that was sent as JSON or as XML.</summary>
    /// <param name="context">The request.</param>
    /// <param name="root">The name of the root element in XML.</param>
    /// <param name="maxSize">The largest body.</param>
    public static async Task<JsonObject> ReadObjectAsync(HttpContext context, string root, long maxSize)
        => GetBodyFormat(context, SmpRestFormat.Json) == SmpRestFormat.Xml
            ? SmpXmlJson.ToPlainJson(root, await ReadXmlAsync(context, maxSize))
            : await ReadJsonObjectAsync(context, maxSize);

    /// <summary>Reads the body as a JSON object.</summary>
    public static async Task<JsonObject> ReadJsonObjectAsync(HttpContext context, long maxSize)
    {
        var bytes = await ReadBodyAsync(context, maxSize);
        if (bytes.Length == 0)
        {
            throw new SmpBadRequestException("No request body provided");
        }

        JsonNode? node;
        try
        {
            node = JsonNode.Parse(bytes, null, new JsonDocumentOptions { AllowDuplicateProperties = false });
            CheckTexts(node);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            throw new SmpBadRequestException("Failed to parse request body as JSON", ex);
        }

        return node as JsonObject ?? throw new SmpBadRequestException("Failed to parse request body as JSON object");
    }

    // half of a surrogate pair is well-formed JSON, but can not be read: found now, not where the text is used
    private static void CheckTexts(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var (_, value) in o)
                {
                    CheckTexts(value);
                }

                break;
            case JsonArray a:
                foreach (var value in a)
                {
                    CheckTexts(value);
                }

                break;
            case JsonValue v:
                _ = v.TryGetValue<string>(out _);
                break;
        }
    }

    /// <summary>A string field of a JSON object, trimmed; <c>null</c> when missing, empty or not a string.</summary>
    public static string? GetString(JsonObject json, string name)
    {
        ArgumentNullException.ThrowIfNull(json);
        return json[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;
    }

    /// <summary>
    /// A boolean query parameter: <c>true</c>, <c>1</c>, <c>yes</c> or only its name, <c>false</c>, <c>0</c> or <c>no</c>
    /// (any case); <paramref name="defaultValue"/> when it is not there.
    /// </summary>
    /// <exception cref="SmpBadRequestException">It has another value: a mistyped <c>dry-run</c> must not import.</exception>
    public static bool GetBoolParameter(HttpContext context, string name, bool defaultValue)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.Request.Query.TryGetValue(name, out var values))
        {
            return defaultValue;
        }

        var value = values.ToString().Trim();
        return value.ToLowerInvariant() switch
        {
            "true" or "1" or "yes" or "" => true,
            "false" or "0" or "no" => false,
            _ => throw new SmpBadRequestException($"The query parameter '{name}' must be 'true' or 'false' but is '{value}'"),
        };
    }

    /// <summary>Answers with a status and no body.</summary>
    public static void WriteStatus(HttpContext context, int status)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Response.StatusCode = status;
        context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
    }

    /// <summary>Answers with XML.</summary>
    public static Task WriteXmlAsync(HttpContext context, XDocument document, int status = StatusCodes.Status200OK, string contentType = XmlContentType)
        => WriteBytesAsync(context, SmpXmlWriter.ToBytes(document), contentType, status);

    /// <summary>Answers with a document of the schemas in the format that the client asks for, XML when it does not say.</summary>
    /// <param name="context">The request.</param>
    /// <param name="document">The document.</param>
    /// <param name="contentType">The content type of its XML.</param>
    /// <param name="format">The format, whatever the client says.</param>
    public static Task WriteDocumentAsync(HttpContext context, XDocument document, string contentType = XmlContentType, SmpRestFormat? format = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(document);
        if (format is null)
        {
            context.Response.Headers.Append(HeaderNames.Vary, HeaderNames.Accept);
        }

        return (format ?? GetFormat(context, SmpRestFormat.Xml)) == SmpRestFormat.Json
            ? WriteJsonAsync(context, SmpXmlJson.ToJson(document.Root!))
            : WriteXmlAsync(context, document, contentType: contentType);
    }

    /// <summary>Answers with an object that has no schema in the format that the client asks for, JSON when it does not say.</summary>
    /// <param name="context">The request.</param>
    /// <param name="root">The name of the root element in XML.</param>
    /// <param name="json">The object.</param>
    /// <param name="status">The HTTP status.</param>
    /// <param name="cacheControl">How long it may be kept.</param>
    public static Task WriteObjectAsync(HttpContext context, string root, JsonObject json, int status = StatusCodes.Status200OK, string? cacheControl = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Response.Headers.Append(HeaderNames.Vary, HeaderNames.Accept);
        return GetFormat(context, SmpRestFormat.Json) == SmpRestFormat.Json
            ? WriteJsonAsync(context, json, status, cacheControl)
            : WriteBytesAsync(context, SmpXmlWriter.ToBytes(SmpXmlJson.ToPlainXml(root, json)), XmlContentType, status, cacheControl);
    }

    /// <summary>Answers with text.</summary>
    public static Task WriteTextAsync(HttpContext context, string text, int status = StatusCodes.Status200OK)
        => WriteBytesAsync(context, Encoding.UTF8.GetBytes(text), "text/plain; charset=UTF-8", status);

    /// <summary>The bytes of JSON.</summary>
    public static byte[] ToBytes(JsonNode json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return Encoding.UTF8.GetBytes(json.ToJsonString(Indented));
    }

    /// <summary>Answers with JSON.</summary>
    public static Task WriteJsonAsync(HttpContext context, JsonNode json, int status = StatusCodes.Status200OK, string? cacheControl = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        return WriteBytesAsync(context, ToBytes(json), JsonContentType, status, cacheControl);
    }

    /// <summary>Answers with bytes of a content type.</summary>
    public static async Task WriteBytesAsync(HttpContext context, byte[] bytes, string contentType, int status = StatusCodes.Status200OK, string? cacheControl = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(bytes);
        WriteStatus(context, status);
        if (cacheControl is not null)
        {
            context.Response.Headers.CacheControl = cacheControl;
        }

        context.Response.ContentType = contentType;
        context.Response.ContentLength = bytes.Length;
        await context.Response.Body.WriteAsync(bytes, context.RequestAborted);
    }
}
