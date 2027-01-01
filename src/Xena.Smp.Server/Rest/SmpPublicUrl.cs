// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Http;
using Xena.Smp.Identifiers;
using Xena.Smp.Publishing;

namespace Xena.Smp.Server.Rest;

/// <summary>The URLs in the responses, as <c>SMPRestDataProvider</c> of phoss-SMP finds them.</summary>
public sealed class SmpPublicUrl
{
    private readonly string _base;
    private readonly string _prefix;

    /// <summary>The URLs of the request.</summary>
    public SmpPublicUrl(HttpRequest request, SmpServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(options);
        Mode = GetEffectiveMode(options);
        var contextPath = options.ForceRoot ? string.Empty : request.PathBase.ToUriComponent();
        // a configured public URL is the whole base URL, path included; the others are completed by the path base
        _base = Mode switch
        {
            SmpPublicUrlMode.Default => options.PublicUrl!.TrimEnd('/'),
            SmpPublicUrlMode.XForwardedHeader => GetXForwardedServer(request) + contextPath,
            SmpPublicUrlMode.ForwardedHeader => GetForwardedServer(request) + contextPath,
            _ => GetFullServerName(request.Scheme, request.Host.Host, request.Host.Port ?? -1) + contextPath,
        };

        // only HTTPS is answered, also when a header of the proxy tells otherwise
        if (_base.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            _base = string.Concat("https://", _base.AsSpan("http://".Length));
        }

        _prefix = options.GetRestType().GetQueryPathPrefix();
    }

    /// <summary>The mode in effect: <see cref="SmpPublicUrlMode.Default"/> without a public URL is <see cref="SmpPublicUrlMode.Request"/>.</summary>
    public SmpPublicUrlMode Mode { get; }

    /// <summary>The URL of the application, without a trailing slash.</summary>
    public string BaseUrl => _base;

    /// <summary>The mode in effect of the options.</summary>
    public static SmpPublicUrlMode GetEffectiveMode(SmpServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var mode = options.GetPublicUrlMode();
        return mode == SmpPublicUrlMode.Default && string.IsNullOrWhiteSpace(options.PublicUrl) ? SmpPublicUrlMode.Request : mode;
    }

    /// <summary>The URL of the service group.</summary>
    public string GetServiceGroupHref(ParticipantIdentifier participantId)
        => _base + "/" + _prefix + SmpUrlCoder.EncodeIdentifier(participantId);

    /// <summary>The URL of the service metadata of a document type.</summary>
    public string GetServiceMetadataHref(ParticipantIdentifier participantId, DocumentTypeIdentifier documentTypeId)
        => GetServiceGroupHref(participantId) + "/services/" + SmpUrlCoder.EncodeIdentifier(documentTypeId);

    /// <summary>scheme://host[:port], without the default port of the scheme.</summary>
    public static string GetFullServerName(string scheme, string host, int port)
    {
        var builder = new StringBuilder(scheme).Append("://").Append(host);
        var isDefault = (port == 80 && string.Equals(scheme, "http", StringComparison.OrdinalIgnoreCase))
            || (port == 443 && string.Equals(scheme, "https", StringComparison.OrdinalIgnoreCase));
        if (port > 0 && !isDefault)
        {
            builder.Append(':').Append(port.ToString(CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    /// <summary>
    /// Whether the proxy next to this server says that the request came by HTTPS, <c>null</c> when it says nothing. A
    /// proxy sends one of the headers and may pass the other on from the client, so every one that is there must say so;
    /// one that can not be read does not.
    /// </summary>
    public static bool? IsForwardedHttps(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (GetForwardedHops(request) is not { } hops)
        {
            return false;
        }

        string?[] schemes = [Nearest(request, "X-Forwarded-Proto"), hops.Count > 0 ? hops[^1].GetValueOrDefault("proto") : null];
        return schemes.All(s => s is null) ? null : schemes.All(s => s is null || s.Equals("https", StringComparison.OrdinalIgnoreCase));
    }

    private static string? Nearest(HttpRequest request, string header)
    {
        // each proxy appends its value: the last one is the proxy next to this server, the first could be the client's
        var values = string.Join(',', request.Headers[header].Where(v => !string.IsNullOrWhiteSpace(v)));
        if (values.Length == 0)
        {
            return null;
        }

        var comma = values.LastIndexOf(',');
        var value = (comma >= 0 ? values[(comma + 1)..] : values).Trim();
        return value.Length == 0 ? null : value;
    }

    private static string GetXForwardedServer(HttpRequest request)
    {
        var fallbackToLocalPort = true;
        var scheme = Nearest(request, "X-Forwarded-Proto");
        if (!string.IsNullOrEmpty(scheme))
        {
            fallbackToLocalPort = false;
        }
        else
        {
            scheme = request.Scheme;
        }

        var host = Nearest(request, "X-Forwarded-Host");
        var hostPort = -1;
        if (!string.IsNullOrEmpty(host))
        {
            fallbackToLocalPort = false;
            (host, hostPort) = SplitHostPort(host, -1);
        }
        else
        {
            host = request.Host.Host;
        }

        var port = int.TryParse(Nearest(request, "X-Forwarded-Port"), NumberStyles.None, CultureInfo.InvariantCulture, out var p) ? p : -1;
        if (port < 0)
        {
            port = hostPort;
        }

        if (port < 0 && fallbackToLocalPort)
        {
            port = request.Host.Port ?? -1;
        }

        return GetFullServerName(scheme, host, port);
    }

    private static string GetForwardedServer(HttpRequest request)
    {
        // RFC 7239: only the last hop is the one of the proxy next to this server; an earlier one may be the client's
        var hops = GetForwardedHops(request);
        var nearest = hops is { Count: > 0 } ? hops[^1] : [];
        var scheme = nearest.GetValueOrDefault("proto") is { Length: > 0 } proto ? proto : request.Scheme;
        var fullHost = nearest.GetValueOrDefault("host") is { Length: > 0 } forwardedHost ? forwardedHost : null;
        string host;
        int port;
        if (fullHost is not null && SplitHostPort(fullHost, -1) is var (h, hp) && h.Length > 0)
        {
            (host, port) = (h, hp);
        }
        else
        {
            (host, port) = (request.Host.Host, request.Host.Port ?? -1);
        }

        return GetFullServerName(scheme, host, port);
    }

    private static (string Host, int Port) SplitHostPort(string value, int defaultPort)
    {
        var bracketEnd = value.LastIndexOf(']');
        var separator = value.LastIndexOf(':');
        if (separator > 0 && separator > bracketEnd)
        {
            var port = int.TryParse(value.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var p) ? p : -1;
            return (value[..separator], port);
        }

        return (value, defaultPort);
    }

    /// <summary>The hops of the <c>Forwarded</c> headers of the request, <c>null</c> when they can not be read.</summary>
    public static List<Dictionary<string, string>>? GetForwardedHops(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ParseForwarded(string.Join(',', request.Headers["Forwarded"].Where(v => !string.IsNullOrWhiteSpace(v))));
    }

    /// <summary>
    /// The hops of a <c>Forwarded</c> header, each with its lower-case parameter names. <c>null</c> when a quote is not
    /// closed or stands in the wrong place: a client could else hide in it what the proxy has appended.
    /// </summary>
    public static List<Dictionary<string, string>>? ParseForwarded(string? header)
    {
        var hops = new List<Dictionary<string, string>>();
        if (string.IsNullOrWhiteSpace(header))
        {
            return hops;
        }

        var current = new Dictionary<string, string>(StringComparer.Ordinal);
        var i = 0;
        while (i < header.Length)
        {
            // name
            while (i < header.Length && header[i] is ' ' or '\t' or ';')
            {
                i++;
            }

            if (i < header.Length && header[i] == ',')
            {
                hops.Add(current);
                current = new Dictionary<string, string>(StringComparer.Ordinal);
                i++;
                continue;
            }

            var nameStart = i;
            while (i < header.Length && header[i] is not ('=' or ';' or ','))
            {
                i++;
            }

            var name = header[nameStart..i].Trim().ToLowerInvariant();
            var value = string.Empty;
            if (i < header.Length && header[i] == '=')
            {
                i++;
                if (i < header.Length && header[i] == '"')
                {
                    i++;
                    var builder = new StringBuilder();
                    while (i < header.Length && header[i] != '"')
                    {
                        if (header[i] == '\\' && i + 1 < header.Length)
                        {
                            i++;
                        }

                        builder.Append(header[i]);
                        i++;
                    }

                    i++;
                    while (i < header.Length && header[i] is ' ' or '\t')
                    {
                        i++;
                    }

                    if (i > header.Length || (i < header.Length && header[i] is not (';' or ',')))
                    {
                        return null;
                    }

                    value = builder.ToString();
                }
                else
                {
                    var valueStart = i;
                    while (i < header.Length && header[i] is not (';' or ','))
                    {
                        i++;
                    }

                    value = header[valueStart..i].Trim();
                    if (value.Contains('"', StringComparison.Ordinal))
                    {
                        return null;
                    }
                }
            }

            if (name.Contains('"', StringComparison.Ordinal))
            {
                return null;
            }

            if (name.Length > 0)
            {
                current[name] = value;
            }
        }

        hops.Add(current);
        return hops;
    }
}
