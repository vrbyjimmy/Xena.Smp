// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace Xena.Smp.Server;

/// <summary>As which server another one is called.</summary>
public enum SmpHttpProbeKind
{
    /// <summary>As the SML: with the certificate of the SMP and its truststore.</summary>
    Sml,

    /// <summary>As the Peppol Directory.</summary>
    Directory,

    /// <summary>As another SMP: without a certificate, and only at public addresses unless the option allows others.</summary>
    OtherSmp,
}

/// <summary>An answer of another server.</summary>
/// <param name="Status">The status.</param>
/// <param name="HttpVersion">The version of HTTP.</param>
/// <param name="Headers">The headers.</param>
/// <param name="Body">The start of the body.</param>
/// <param name="IsCut">Whether the body is longer.</param>
public sealed record SmpHttpProbe(int Status, string HttpVersion, IReadOnlyList<KeyValuePair<string, string>> Headers, byte[] Body, bool IsCut);

/// <summary>
/// The HTTP connections to the SML and to the Peppol Directory. Over HTTPS the SMP identifies itself with the
/// certificate that signs its responses, sent with its issuers; for the Directory it can have another one.
/// </summary>
public sealed class SmpOutboundHttp : IDisposable
{
    private const long MaxResponseSize = 256L * 1024 * 1024;

    private const long MaxRemoteResponseSize = 2L * 1024 * 1024;

    private static readonly IPNetwork[] SpecialNetworks =
    [
        .. new[]
        {
            "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12", "192.0.0.0/24", "192.0.2.0/24", "192.168.0.0/16", "198.18.0.0/15",
            "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/3",

            // all of IPv6 but 2000::/3, and in it the ranges that hold IPv4 addresses, and the documentation
            "::/3", "4000::/2", "8000::/1", "2001::/32", "2001:db8::/32", "2002::/16",
        }.Select(IPNetwork.Parse),
    ];

    // where clouds tell the secrets of a machine to everything that runs on it
    private static readonly IPNetwork[] MachineNetworks = [IPNetwork.Parse("169.254.0.0/16"), IPNetwork.Parse("fe80::/10"), IPNetwork.Parse("fd00:ec2::/32")];

    private readonly SmpSigningKey _signingKey;
    private readonly SmpCertificateStores? _stores;
    private readonly SmpServerOptions _options = new();

    private volatile Clients _clients;

    /// <summary>Uses the certificate of the SMP.</summary>
    public SmpOutboundHttp(SmpSigningKey signingKey)
        : this(signingKey, CreateHandler(signingKey))
    {
    }

    /// <summary>Uses the certificates, the trusted authorities and the proxy of the configuration.</summary>
    public SmpOutboundHttp(SmpSigningKey signingKey, SmpCertificateStores stores, IOptions<SmpServerOptions> options)
    {
        ArgumentNullException.ThrowIfNull(signingKey);
        ArgumentNullException.ThrowIfNull(stores);
        ArgumentNullException.ThrowIfNull(options);
        (_signingKey, _stores, _options) = (signingKey, stores, options.Value);
        _clients = CreateClients();

        // the old ones are not disposed, as calls may use them
        stores.Reloaded += () => _clients = CreateClients();
    }

    /// <summary>Uses another handler (tests).</summary>
    public SmpOutboundHttp(SmpSigningKey signingKey, HttpMessageHandler handler)
    {
        ArgumentNullException.ThrowIfNull(signingKey);
        _signingKey = signingKey;
        var client = CreateClient(handler);
        _clients = new Clients(client, client, client, null, null);
    }

    /// <summary>The handler with the certificate of the SMP. The proxy is that of the system (<c>HTTPS_PROXY</c>, <c>NO_PROXY</c>).</summary>
    public static SocketsHttpHandler CreateHandler(SmpSigningKey signingKey)
    {
        ArgumentNullException.ThrowIfNull(signingKey);
        return CreateHandler(signingKey.CreateClientCertificateContext(), [], null, TimeSpan.FromSeconds(15));
    }

    /// <summary>The proxy of the configuration, or <c>null</c> for that of the system.</summary>
    public static IWebProxy? CreateProxy(SmpHttpProxyOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.Address))
        {
            return null;
        }

        // the patterns are matched with scheme, host and port
        return new WebProxy(new Uri(options.Address), BypassOnLocal: false, [.. options.Bypass.Select(h => "^[a-z]+://" + Regex.Escape(h.Trim()).Replace("\\*", ".*", StringComparison.Ordinal) + "(:[0-9]+)?$")])
        {
            Credentials = string.IsNullOrEmpty(options.UserName) ? null : new NetworkCredential(options.UserName, options.Password),
        };
    }

    private static HttpClient CreateClient(HttpMessageHandler handler) => new(handler) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = MaxResponseSize };

    private static SocketsHttpHandler CreateHandler(SslStreamCertificateContext? certificate, IReadOnlyList<X509Certificate2> trusted, IWebProxy? proxy, TimeSpan connectTimeout)
    {
        var ssl = new SslClientAuthenticationOptions { ClientCertificateContext = certificate };
        if (trusted.Count > 0)
        {
            ssl.CertificateChainPolicy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck };
            ssl.CertificateChainPolicy.CustomTrustStore.AddRange(trusted.ToArray());
        }

        var handler = new SocketsHttpHandler
        {
            // a redirect would send the change somewhere else, or as a GET
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = connectTimeout,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),

            // the trace is nobody else's business
            ActivityHeadersPropagator = null,
            SslOptions = ssl,
        };
        if (proxy is not null)
        {
            handler.Proxy = proxy;
        }

        return handler;
    }

    private Clients CreateClients()
    {
        var proxy = CreateProxy(_options.HttpProxy);
        var own = _signingKey.CreateClientCertificateContext();
        var directory = _stores!.DirectoryClientContext ?? own;
        var directoryTruststore = _stores.DirectoryTruststore.Path is null ? _stores.Truststore : _stores.DirectoryTruststore;
        return new Clients(
            CreateClient(CreateHandler(own, _stores.Truststore.Certificates, proxy, _options.Sml.ConnectTimeout)),
            CreateClient(CreateHandler(directory, directoryTruststore.Certificates, proxy, _options.Directory.ConnectTimeout)),
            CreateRemoteClient(proxy),
            GetError(_stores.Truststore),
            GetError(_stores.DirectoryKeystore) ?? GetError(directoryTruststore));
    }

    // never the authorities of the system or the other key instead of what is configured
    private static string? GetError(SmpCertificateStore store)
        => store.Error is not null && store.Certificates.Count == 0 ? $"'{store.Path}' can not be loaded: {store.Error}" : null;

    /// <summary>
    /// For other SMPs, which have public certificates like any web site. Their addresses come from the DNS and from
    /// their answers: without the option only public ones are called.
    /// </summary>
    private HttpClient CreateRemoteClient(IWebProxy? proxy)
    {
        var handler = CreateHandler(null, [], proxy, TimeSpan.FromSeconds(15));
        if (_options.HrEDelivery.Enabled)
        {
            // as phoss-SMP: the certificates of the Croatian SMPs do not have the names of the hosts
            handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, errors) => (errors & ~SslPolicyErrors.RemoteCertificateNameMismatch) == SslPolicyErrors.None;
        }

        if (!_options.Rest.RemoteQueryPrivateNetworks)
        {
            handler.ConnectCallback = ConnectToPublicAddressAsync;
        }

        return new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = MaxRemoteResponseSize };
    }

    private static async ValueTask<Stream> ConnectToPublicAddressAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var target = context.DnsEndPoint;
        var addresses = await Dns.GetHostAddressesAsync(target.Host, cancellationToken);

        // the host of a proxy is configured, not found. For HTTPS it gets a request of its own to open the tunnel.
        var request = context.InitialRequestMessage;
        var isProxy = request.Method == HttpMethod.Connect || request.RequestUri is { } url && !string.Equals(url.IdnHost.Trim('[', ']'), target.Host.Trim('[', ']'), StringComparison.OrdinalIgnoreCase);
        var allowed = isProxy ? addresses : [.. addresses.Where(IsPublic)];
        if (allowed.Length == 0)
        {
            throw NotPublic(target.Host);
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(allowed, target.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static HttpRequestException NotPublic(string host) => new($"'{host}' has no public address (Smp:Rest:RemoteQueryPrivateNetworks)");

    // a proxy makes the connection itself: what can be told here is checked before
    private async Task CheckProxyTargetAsync(Uri url, CancellationToken cancellationToken)
    {
        var proxy = CreateProxy(_options.HttpProxy) ?? HttpClient.DefaultProxy;
        if (proxy.IsBypassed(url) || proxy.GetProxy(url) is null)
        {
            return;
        }

        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(url.IdnHost.Trim('[', ']'), cancellationToken);
        }
        catch (SocketException)
        {
            // perhaps only the proxy knows the hosts of the internet
            return;
        }

        if (!addresses.All(IsPublic))
        {
            throw NotPublic(url.Host);
        }
    }

    /// <summary>Whether an address is one of the internet: not of this machine, a private network or a special range.</summary>
    public static bool IsPublic(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var ip = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        return !SpecialNetworks.Any(n => n.Contains(ip));
    }

    /// <summary>Reads an address of another SMP.</summary>
    /// <exception cref="HttpRequestException">The server can not be reached.</exception>
    /// <exception cref="TimeoutException">It took too long.</exception>
    public async Task<(int Status, byte[] Body)> GetRemoteAsync(Uri url, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (_stores is not null && !_options.Rest.RemoteQueryPrivateNetworks)
        {
            await CheckProxyTargetAsync(url, cancellationToken);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        return await SendAsync(_clients.Remote, request, _options.Rest.RemoteQueryTimeout, cancellationToken);
    }

    /// <summary>
    /// Reads the start of an answer as an administrator asks for it, with the certificates of the calls to the SML or the
    /// Peppol Directory, or as other SMPs are called.
    /// </summary>
    /// <exception cref="HttpRequestException">The server can not be reached.</exception>
    /// <exception cref="TimeoutException">It took too long.</exception>
    public async Task<SmpHttpProbe> ProbeAsync(Uri url, SmpHttpProbeKind kind, int maxLength, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        var clients = _clients;
        if (kind == SmpHttpProbeKind.OtherSmp)
        {
            if (_stores is not null && !_options.Rest.RemoteQueryPrivateNetworks)
            {
                await CheckProxyTargetAsync(url, cancellationToken);
            }
        }
        else if (url.Scheme == Uri.UriSchemeHttps && GetError(clients, kind == SmpHttpProbeKind.Directory) is { } error)
        {
            throw new HttpRequestException(error);
        }

        var client = kind switch { SmpHttpProbeKind.Sml => clients.Sml, SmpHttpProbeKind.Directory => clients.Directory, _ => clients.Remote };
        using var limited = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limited.CancelAfter(timeout);
        try
        {
            if (kind != SmpHttpProbeKind.OtherSmp && await IsOfMachineAsync(url, limited.Token))
            {
                throw new HttpRequestException($"'{url.Host}' is an address of this machine's network alone");
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limited.Token);
            await using var stream = await response.Content.ReadAsStreamAsync(limited.Token);
            var buffer = new byte[maxLength + 1];
            var length = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, limited.Token);
            return new SmpHttpProbe(
                (int)response.StatusCode, response.Version.ToString(), [.. response.Headers.Concat(response.Content.Headers).SelectMany(h => h.Value.Select(v => KeyValuePair.Create(h.Key, v)))],
                buffer[..Math.Min(length, maxLength)], length > maxLength);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"No answer of '{url.Host}' within {timeout.TotalSeconds:0.#} seconds", ex);
        }
    }

    private static async Task<bool> IsOfMachineAsync(Uri url, CancellationToken cancellationToken)
    {
        try
        {
            return (await Dns.GetHostAddressesAsync(url.IdnHost.Trim('[', ']'), cancellationToken))
                .Select(a => a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a).Any(a => MachineNetworks.Any(n => n.Contains(a)));
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException)
        {
            // the call itself tells it
            return false;
        }
    }

    private string? GetError(Clients clients, bool isDirectory)
    {
        return (isDirectory ? clients.DirectoryError : clients.SmlError) is { } error ? error
            : _signingKey.Signer is null && !(isDirectory && _stores?.DirectoryKeystore.Path is not null) ? "The SMP has no certificate (Smp:Keystore:Path)"
            : null;
    }

    /// <summary>Sends a request and reads the whole answer.</summary>
    /// <exception cref="HttpRequestException">The server can not be reached, or the SMP has no certificate for HTTPS.</exception>
    /// <exception cref="TimeoutException">It took longer than <paramref name="timeout"/>.</exception>
    public async Task<(int Status, byte[] Body)> SendAsync(HttpRequestMessage request, TimeSpan timeout, CancellationToken cancellationToken, bool isDirectory = false)
    {
        ArgumentNullException.ThrowIfNull(request);
        var clients = _clients;
        if (request.RequestUri?.Scheme == Uri.UriSchemeHttps && GetError(clients, isDirectory) is { } error)
        {
            throw new HttpRequestException(error);
        }

        return await SendAsync(isDirectory ? clients.Directory : clients.Sml, request, timeout, cancellationToken);
    }

    private static async Task<(int Status, byte[] Body)> SendAsync(HttpClient client, HttpRequestMessage request, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var limited = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (timeout > TimeSpan.Zero)
        {
            limited.CancelAfter(timeout);
        }

        try
        {
            using var response = await client.SendAsync(request, limited.Token);
            return ((int)response.StatusCode, await response.Content.ReadAsByteArrayAsync(limited.Token));
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"No answer of '{request.RequestUri?.Host}' within {timeout.TotalSeconds:0.#} seconds", ex);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _clients.Sml.Dispose();
        _clients.Directory.Dispose();
        _clients.Remote.Dispose();
    }

    // together with what was wrong when they were made
    private sealed record Clients(HttpClient Sml, HttpClient Directory, HttpClient Remote, string? SmlError, string? DirectoryError);
}
