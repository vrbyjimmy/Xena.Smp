// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Http;
using Xena.Smp.Server.Rest;

namespace Xena.Smp.Server;

/// <summary>The address of the client of a request that may come through reverse proxies.</summary>
public static class SmpClientAddress
{
    /// <summary>Whether the headers of the address are believed: this machine or <see cref="SmpServerOptions.TrustedProxies"/>.</summary>
    public static bool IsTrustedProxy(IPAddress? address, IReadOnlyList<IPNetwork> trustedProxies)
    {
        ArgumentNullException.ThrowIfNull(trustedProxies);

        // no address: a socket of this machine
        if (address is null || IPAddress.IsLoopback(address))
        {
            return true;
        }

        address = Normalize(address);
        return trustedProxies.Any(n => n.Contains(address));
    }

    /// <summary>
    /// The address of the client: the last one in <c>X-Forwarded-For</c> or <c>Forwarded</c> that is no trusted proxy.
    /// When the headers can not be read or contradict each other, that of the proxy: a proxy writes one of them and may
    /// pass the other one on from the client.
    /// </summary>
    public static IPAddress? Get(HttpContext context, IReadOnlyList<IPNetwork> trustedProxies)
    {
        ArgumentNullException.ThrowIfNull(context);
        var remote = context.Connection.RemoteIpAddress is { } address ? Normalize(address) : null;
        if (!IsTrustedProxy(remote, trustedProxies))
        {
            return remote;
        }

        var headers = context.Request.Headers;
        string[] xForwardedFor = [.. headers["X-Forwarded-For"].SelectMany(v => (v ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))];
        if (SmpPublicUrl.GetForwardedHops(context.Request) is not { } hops)
        {
            return remote;
        }

        // a proxy may tell only the protocol by Forwarded, and the address by X-Forwarded-For
        string[] forwarded = hops.Count > 0 && hops[^1].ContainsKey("for") ? [.. hops.Select(h => h.GetValueOrDefault("for") ?? string.Empty)] : [];
        IPAddress?[] clients = [.. new[] { xForwardedFor, forwarded }.Where(h => h.Length > 0).Select(h => FindClient(h, trustedProxies)).Distinct()];
        return clients is [{ } client] ? client : remote;
    }

    /// <summary>The key for limits per client: the address, for IPv6 its network, as one client has all addresses of a /64.</summary>
    public static string GetPartition(IPAddress? address)
        => address is null ? string.Empty
            : address.AddressFamily == AddressFamily.InterNetworkV6 ? Convert.ToHexString(address.GetAddressBytes().AsSpan(0, 8))
            : address.ToString();

    private static IPAddress? FindClient(string[] hops, IReadOnlyList<IPNetwork> trustedProxies)
    {
        IPAddress? client = null;
        for (var i = hops.Length - 1; i >= 0; i--)
        {
            if (!IPAddress.TryParse(hops[i], out var address))
            {
                // with a port
                if (!IPEndPoint.TryParse(hops[i], out var endPoint))
                {
                    return client;
                }

                address = endPoint.Address;
            }

            client = Normalize(address);
            if (!IsTrustedProxy(client, trustedProxies))
            {
                break;
            }
        }

        return client;
    }

    private static IPAddress Normalize(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
