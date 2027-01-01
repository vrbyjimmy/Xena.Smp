// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Xena.Smp.Audit;

namespace Xena.Smp.Server.Administration;

/// <summary>A call of an address from the server.</summary>
public sealed record HttpToolRequest(string Url, SmpHttpProbeKind As);

/// <summary>A header.</summary>
public sealed record HttpToolHeader(string Name, string Value);

/// <summary>Its answer, or why there is none.</summary>
public sealed record HttpToolResponse(string Node, long Milliseconds, string? Error, int? Status, string? HttpVersion, IReadOnlyList<HttpToolHeader> Headers, string? Body, bool IsCut);

/// <summary>Ports to try: numbers with commas.</summary>
public sealed record PortToolRequest(string Host, string Ports);

/// <summary>A port. <c>Error</c>: why it can not be reached.</summary>
public sealed record PortToolPort(int Port, bool IsOpen, long Milliseconds, string? Error);

/// <summary>The ports of a host, as this node sees them.</summary>
public sealed record PortToolResponse(string Node, IReadOnlyList<string> Addresses, IReadOnlyList<PortToolPort> Ports);

/// <summary>Tools to find out what the server can reach (the HTTP client and the port checker of phoss-SMP), for administrators.</summary>
internal static class SmpNetworkToolEndpoints
{
    private const int MaxPorts = 20;
    private const int MaxBody = 64 * 1024;
    private static readonly TimeSpan HttpTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan PortTimeout = TimeSpan.FromSeconds(5);

    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapPost("/tools/http", async (HttpToolRequest request, SmpOutboundHttp http, ISmpAuditor auditor, IOptions<SmpServerOptions> options, CancellationToken cancellationToken) =>
        {
            Check(options);
            if (!Uri.TryCreate(request.Url.Trim(), UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https"))
            {
                throw Invalid("InvalidUrl", "This is no http or https URL", "url");
            }

            await auditor.AuditAsync(AuditActionType.Execute, true, "http-tool", url.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped), request.As.ToString());
            var watch = Stopwatch.StartNew();
            try
            {
                var answer = await http.ProbeAsync(url, request.As, MaxBody, HttpTimeout, cancellationToken);
                return new HttpToolResponse(
                    Environment.MachineName, watch.ElapsedMilliseconds, null, answer.Status, answer.HttpVersion, [.. answer.Headers.Select(h => new HttpToolHeader(h.Key, h.Value))], Encoding.UTF8.GetString(answer.Body), answer.IsCut);
            }
            catch (Exception ex) when (ex is HttpRequestException or TimeoutException or IOException)
            {
                var reason = ex.InnerException is { } inner && !ex.Message.Contains(inner.Message, StringComparison.Ordinal) ? $"{ex.Message} ({inner.Message})" : ex.Message;
                return new HttpToolResponse(Environment.MachineName, watch.ElapsedMilliseconds, reason, null, null, [], null, false);
            }
        });
        api.MapPost("/tools/ports", async (PortToolRequest request, ISmpAuditor auditor, IOptions<SmpServerOptions> options, CancellationToken cancellationToken) =>
        {
            Check(options);
            var host = request.Host.Trim();
            if (Uri.CheckHostName(host) == UriHostNameType.Unknown)
            {
                throw Invalid("InvalidHost", "This is no host name and no IP address", "host");
            }

            var ports = request.Ports.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal)
                .Select(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is >= 1 and <= 65535 ? port : throw Invalid("InvalidPorts", $"'{p}' is no port", "ports")).ToList();
            if (ports.Count is 0 or > MaxPorts)
            {
                throw Invalid("InvalidPorts", $"Enter 1 to {MaxPorts} ports", "ports");
            }

            await auditor.AuditAsync(AuditActionType.Execute, true, "port-tool", host, string.Join(',', ports));
            IPAddress[] addresses;
            try
            {
                addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
            }
            catch (Exception ex) when (ex is SocketException or ArgumentException)
            {
                throw Invalid("UnknownHost", $"The host was not found: {ex.Message}", "host");
            }

            return new PortToolResponse(Environment.MachineName, [.. addresses.Select(a => a.ToString())], await Task.WhenAll(ports.Select(p => TryPortAsync(addresses, p, cancellationToken))));
        });
    }

    private static void Check(IOptions<SmpServerOptions> options)
    {
        if (!options.Value.Administration.NetworkTools)
        {
            throw new SmpNotFoundException("The network tools are switched off (Smp:Administration:NetworkTools)");
        }
    }

    private static SmpAdminException Invalid(string code, string message, string field) => new(StatusCodes.Status400BadRequest, [new SmpAdminError(code, message) { Field = field }]);

    private static async Task<PortToolPort> TryPortAsync(IPAddress[] addresses, int port, CancellationToken cancellationToken)
    {
        using var limited = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limited.CancelAfter(PortTimeout);
        var watch = Stopwatch.StartNew();
        using var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
        try
        {
            await socket.ConnectAsync(addresses, port, limited.Token);
            return new PortToolPort(port, true, watch.ElapsedMilliseconds, null);
        }
        catch (SocketException ex)
        {
            return new PortToolPort(port, false, watch.ElapsedMilliseconds, ex.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new PortToolPort(port, false, watch.ElapsedMilliseconds, $"no answer within {PortTimeout.TotalSeconds:0} seconds");
        }
    }
}
