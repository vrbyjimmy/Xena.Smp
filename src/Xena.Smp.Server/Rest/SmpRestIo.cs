// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;
using Xena.Smp.Publishing;

namespace Xena.Smp.Server.Rest;

/// <summary>Reading requests and writing responses of the management REST API.</summary>
public static class SmpRestIo
{
    /// <summary>The content type of JSON responses.</summary>
    public const string JsonContentType = "application/json; charset=UTF-8";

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
            node = JsonNode.Parse(bytes);
        }
        catch (JsonException ex)
        {
            throw new SmpBadRequestException("Failed to parse request body as JSON", ex);
        }

        return node as JsonObject ?? throw new SmpBadRequestException("Failed to parse request body as JSON object");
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
    public static Task WriteXmlAsync(HttpContext context, XDocument document, int status = StatusCodes.Status200OK, string contentType = "application/xml; charset=UTF-8")
        => WriteBytesAsync(context, SmpXmlWriter.ToBytes(document), contentType, status);

    /// <summary>Answers with text.</summary>
    public static Task WriteTextAsync(HttpContext context, string text, int status = StatusCodes.Status200OK)
        => WriteBytesAsync(context, Encoding.UTF8.GetBytes(text), "text/plain; charset=UTF-8", status);

    /// <summary>Answers with JSON.</summary>
    public static Task WriteJsonAsync(HttpContext context, JsonNode json, int status = StatusCodes.Status200OK, string? cacheControl = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        return WriteBytesAsync(context, Encoding.UTF8.GetBytes(json.ToJsonString(new JsonSerializerOptions { WriteIndented = true })), JsonContentType, status, cacheControl);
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
