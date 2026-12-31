// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Net.Security;

namespace Xena.Smp.Server;

/// <summary>
/// The HTTP connections to the SML and to the Peppol Directory. Over HTTPS the SMP identifies itself with the
/// certificate that signs its responses, sent with its issuers.
/// </summary>
public sealed class SmpOutboundHttp : IDisposable
{
    private const long MaxResponseSize = 256L * 1024 * 1024;

    private readonly SmpSigningKey _signingKey;
    private readonly HttpClient _client;

    /// <summary>Uses the certificate of the SMP.</summary>
    public SmpOutboundHttp(SmpSigningKey signingKey)
        : this(signingKey, CreateHandler(signingKey))
    {
    }

    /// <summary>Uses another handler (tests).</summary>
    public SmpOutboundHttp(SmpSigningKey signingKey, HttpMessageHandler handler)
    {
        ArgumentNullException.ThrowIfNull(signingKey);
        _signingKey = signingKey;
        _client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = MaxResponseSize };
    }

    /// <summary>The handler with the certificate of the SMP. The proxy is that of the system (<c>HTTPS_PROXY</c>, <c>NO_PROXY</c>).</summary>
    public static SocketsHttpHandler CreateHandler(SmpSigningKey signingKey)
    {
        ArgumentNullException.ThrowIfNull(signingKey);
        return new SocketsHttpHandler
        {
            // a redirect would send the change somewhere else, or as a GET
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(15),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),

            // the trace is nobody else's business
            ActivityHeadersPropagator = null,
            SslOptions = new SslClientAuthenticationOptions { ClientCertificateContext = signingKey.CreateClientCertificateContext() },
        };
    }

    /// <summary>Sends a request and reads the whole answer.</summary>
    /// <exception cref="HttpRequestException">The server can not be reached, or the SMP has no certificate for HTTPS.</exception>
    /// <exception cref="TimeoutException">It took longer than <paramref name="timeout"/>.</exception>
    public async Task<(int Status, byte[] Body)> SendAsync(HttpRequestMessage request, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.RequestUri?.Scheme == Uri.UriSchemeHttps && _signingKey.Signer is null)
        {
            throw new HttpRequestException("The SMP has no certificate (Smp:Keystore:Path)");
        }

        using var limited = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (timeout > TimeSpan.Zero)
        {
            limited.CancelAfter(timeout);
        }

        try
        {
            using var response = await _client.SendAsync(request, limited.Token);
            return ((int)response.StatusCode, await response.Content.ReadAsByteArrayAsync(limited.Token));
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"No answer of '{request.RequestUri?.Host}' within {timeout.TotalSeconds:0.#} seconds", ex);
        }
    }

    /// <inheritdoc/>
    public void Dispose() => _client.Dispose();
}
