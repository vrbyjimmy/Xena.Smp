// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Xena.Smp.Server;

/// <summary>A keystore or truststore as it was loaded.</summary>
/// <param name="Path">Its path, or <c>null</c> when none is configured.</param>
/// <param name="Error">Why it could not be loaded. When it has certificates nevertheless, they are those of before, which stay in use.</param>
/// <param name="Certificates">What it has; of a keystore the certificate of the key with its issuers.</param>
public sealed record SmpCertificateStore(string? Path, string? Error, IReadOnlyList<X509Certificate2> Certificates)
{
    /// <summary>The certificate, its issuer, the issuer of that, and so on, as far as the candidates have them.</summary>
    internal static IReadOnlyList<X509Certificate2> Sort(X509Certificate2 certificate, X509Certificate2Collection candidates)
    {
        var chain = new List<X509Certificate2> { certificate };
        while (chain[^1].IssuerName.RawData is var issuer
            && candidates.FirstOrDefault(c => c.SubjectName.RawData.AsSpan().SequenceEqual(issuer) && !chain.Exists(x => x.Thumbprint == c.Thumbprint)) is { } next)
        {
            chain.Add(next);
        }

        return chain;
    }
}

/// <summary>
/// The truststore of the SMP, and the keystore and truststore for the Peppol Directory. Unlike a wrong signing key, a
/// wrong one does not keep the SMP from starting: the administration tells it (<c>SMPTrustManager</c> and
/// <c>PDClientConfiguration</c> of phoss-SMP).
/// </summary>
public sealed partial class SmpCertificateStores
{
    private const string FormerIsUsed = "It could not be loaded again, the one before is still used: ";

    private readonly SmpSigningKey _signingKey;
    private readonly SmpServerOptions _options;
    private readonly ILogger<SmpCertificateStores> _logger;
    private readonly Lock _lock = new();
    private string _files;

    /// <summary>Loads them.</summary>
    public SmpCertificateStores(SmpSigningKey signingKey, IOptions<SmpServerOptions> options, ILogger<SmpCertificateStores> logger)
    {
        ArgumentNullException.ThrowIfNull(signingKey);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);
        (_signingKey, _options, _logger) = (signingKey, options.Value, logger);
        _files = GetFiles();
        Load();
    }

    /// <summary>They were loaded again.</summary>
    public event Action? Reloaded;

    /// <summary>The keystore with the key that signs the responses.</summary>
    public SmpCertificateStore Keystore { get; private set; } = null!;

    /// <summary>The truststore.</summary>
    public SmpCertificateStore Truststore { get; private set; } = null!;

    /// <summary>The keystore for the Peppol Directory; without one the SMP uses <see cref="Keystore"/>.</summary>
    public SmpCertificateStore DirectoryKeystore { get; private set; } = null!;

    /// <summary>The truststore for the Peppol Directory; without one the SMP uses <see cref="Truststore"/>.</summary>
    public SmpCertificateStore DirectoryTruststore { get; private set; } = null!;

    /// <summary>The certificate of <see cref="DirectoryKeystore"/> with its issuers for TLS, or <c>null</c> without it.</summary>
    public SslStreamCertificateContext? DirectoryClientContext { get; private set; }

    /// <summary>Loads all of them again, the signing key too.</summary>
    public void Reload()
    {
        lock (_lock)
        {
            _files = GetFiles();
            string? error = null;
            try
            {
                _signingKey.Reload();
            }
            catch (Exception ex) when (IsLoadFailure(ex))
            {
                LogFailed(ex, _options.Keystore.Path);
                error = FormerIsUsed + ex.Message;
            }

            Load(error);

            // within the lock, so that the last reload is also the last one that the listeners see
            Reloaded?.Invoke();
        }
    }

    /// <summary>Loads them again when one of the files has changed.</summary>
    public void ReloadIfChanged()
    {
        if (GetFiles() != _files)
        {
            Reload();
        }
    }

    private void Load(string? keystoreError = null)
    {
        Keystore = new SmpCertificateStore(NullIfEmpty(_options.Keystore.Path), keystoreError, Try(_options.Keystore.Path, null, () => _signingKey.Chain).Certificates);
        Truststore = Load(_options.Truststore, Truststore);
        DirectoryTruststore = Load(_options.Directory.Truststore, DirectoryTruststore);
        var keystore = _options.Directory.Keystore;
        var context = DirectoryClientContext;
        DirectoryKeystore = Try(keystore.Path, DirectoryKeystore, () =>
        {
            var certificate = SmpSigningKey.Load(keystore);
            var chain = SmpCertificateStore.Sort(certificate, SmpSigningKey.LoadIssuers(keystore));
            context = SmpSigningKey.CreateClientCertificateContext(certificate, keystore);
            return chain;
        });
        DirectoryClientContext = context;
    }

    private SmpCertificateStore Load(SmpTruststoreOptions truststore, SmpCertificateStore? former) => Try(truststore.Path, former, () =>
    {
        var certificates = new X509Certificate2Collection();
        if (X509Certificate2.GetCertContentType(truststore.Path!) == X509ContentType.Pkcs12)
        {
            certificates = X509CertificateLoader.LoadPkcs12CollectionFromFile(truststore.Path!, truststore.Password, X509KeyStorageFlags.EphemeralKeySet);
        }
        else
        {
            certificates.ImportFromPemFile(truststore.Path!);
        }

        return certificates.Count == 0 ? throw new InvalidOperationException("It has no certificate") : [.. certificates.OrderBy(c => c.Subject, StringComparer.Ordinal)];
    });

    private SmpCertificateStore Try(string? path, SmpCertificateStore? former, Func<IReadOnlyList<X509Certificate2>> load)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return new SmpCertificateStore(null, null, []);
        }

        try
        {
            return new SmpCertificateStore(path, null, load());
        }
        catch (Exception ex) when (IsLoadFailure(ex))
        {
            LogFailed(ex, path);
            return former is { Certificates.Count: > 0 } ? former with { Error = FormerIsUsed + ex.Message } : new SmpCertificateStore(path, ex.Message, []);
        }
    }

    private static bool IsLoadFailure(Exception ex) => ex is CryptographicException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException;

    private static string? NullIfEmpty(string? path) => string.IsNullOrWhiteSpace(path) ? null : path;

    private string GetFiles() => SmpFileState.Get(
        _options.Keystore.Path, _options.Keystore.PrivateKeyPath, _options.Truststore.Path,
        _options.Directory.Keystore.Path, _options.Directory.Keystore.PrivateKeyPath, _options.Directory.Truststore.Path);

    [LoggerMessage(Level = LogLevel.Error, Message = "The keystore or truststore '{Path}' can not be loaded")]
    private partial void LogFailed(Exception exception, string? path);
}
