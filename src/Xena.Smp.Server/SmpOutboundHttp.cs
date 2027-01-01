// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace Xena.Smp.Server;

/// <summary>
/// The HTTP connections to the SML and to the Peppol Directory. Over HTTPS the SMP identifies itself with the
/// certificate that signs its responses, sent with its issuers; for the Directory it can have another one.
/// </summary>
public sealed class SmpOutboundHttp : IDisposable
{
    private const long MaxResponseSize = 256L * 1024 * 1024;

    private readonly SmpSigningKey _signingKey;
    private readonly SmpCertificateStores? _stores;
    private readonly SmpServerOptions _options = new();

    // the SML, and the Directory
    private volatile HttpClient[] _clients;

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
        _clients = [client, client];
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

    private HttpClient[] CreateClients()
    {
        var proxy = CreateProxy(_options.HttpProxy);
        var own = _signingKey.CreateClientCertificateContext();
        var directory = _stores!.DirectoryClientContext ?? own;
        return
        [
            CreateClient(CreateHandler(own, _stores.Truststore.Certificates, proxy, _options.Sml.ConnectTimeout)),
            CreateClient(CreateHandler(directory, _stores.DirectoryTruststore.Path is null ? _stores.Truststore.Certificates : _stores.DirectoryTruststore.Certificates, proxy, _options.Directory.ConnectTimeout)),
        ];
    }

    private string? GetError(bool isDirectory)
    {
        // never the system's authorities or the other key instead of what is configured
        var stores = _stores is null ? [] : !isDirectory ? new[] { _stores.Truststore }
            : [_stores.DirectoryKeystore, _stores.DirectoryTruststore.Path is null ? _stores.Truststore : _stores.DirectoryTruststore];
        return stores.FirstOrDefault(s => s.Error is not null) is { } broken ? $"'{broken.Path}' can not be loaded: {broken.Error}"
            : _signingKey.Signer is null && !(isDirectory && _stores?.DirectoryKeystore.Path is not null) ? "The SMP has no certificate (Smp:Keystore:Path)"
            : null;
    }

    /// <summary>Sends a request and reads the whole answer.</summary>
    /// <exception cref="HttpRequestException">The server can not be reached, or the SMP has no certificate for HTTPS.</exception>
    /// <exception cref="TimeoutException">It took longer than <paramref name="timeout"/>.</exception>
    public async Task<(int Status, byte[] Body)> SendAsync(HttpRequestMessage request, TimeSpan timeout, CancellationToken cancellationToken, bool isDirectory = false)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.RequestUri?.Scheme == Uri.UriSchemeHttps && GetError(isDirectory) is { } error)
        {
            throw new HttpRequestException(error);
        }

        using var limited = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (timeout > TimeSpan.Zero)
        {
            limited.CancelAfter(timeout);
        }

        try
        {
            using var response = await _clients[isDirectory ? 1 : 0].SendAsync(request, limited.Token);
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
        foreach (var client in _clients)
        {
            client.Dispose();
        }
    }
}
