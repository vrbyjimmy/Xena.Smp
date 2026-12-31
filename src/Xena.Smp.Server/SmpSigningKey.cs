// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xena.Smp.Publishing;

namespace Xena.Smp.Server;

/// <summary>
/// The key that signs the responses, loaded once at start-up from a PKCS#12 file or from a PEM certificate and key.
/// Without a configured key the SMP starts, but answers service metadata with HTTP 500, as phoss-SMP does.
/// </summary>
public sealed partial class SmpSigningKey : IDisposable
{
    private readonly X509Certificate2? _certificate;

    /// <summary>Loads the configured key.</summary>
    public SmpSigningKey(IOptions<SmpServerOptions> options, ILogger<SmpSigningKey> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        var keystore = options.Value.Keystore;
        if (string.IsNullOrWhiteSpace(keystore.Path))
        {
            LogNoKey(logger);
            return;
        }

        _certificate = Load(keystore);
        Signer = new SmpXmlSigner(_certificate);
        LogKeyLoaded(logger, Signer.SubjectName, _certificate.NotAfter);
    }

    /// <summary>Uses the given certificate with its private key.</summary>
    public SmpSigningKey(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        Signer = new SmpXmlSigner(certificate);
    }

    /// <summary>The signer, or <c>null</c> without a key.</summary>
    public SmpXmlSigner? Signer { get; }

    /// <summary>Loads the key of the options.</summary>
    public static X509Certificate2 Load(SmpKeystoreOptions keystore)
    {
        ArgumentNullException.ThrowIfNull(keystore);
        var path = keystore.Path ?? throw new InvalidOperationException("Smp:Keystore:Path is not configured");
        if (!string.IsNullOrWhiteSpace(keystore.PrivateKeyPath))
        {
            return string.IsNullOrEmpty(keystore.PrivateKeyPassword)
                ? X509Certificate2.CreateFromPemFile(path, keystore.PrivateKeyPath)
                : X509Certificate2.CreateFromEncryptedPemFile(path, keystore.PrivateKeyPassword, keystore.PrivateKeyPath);
        }

        var all = X509CertificateLoader.LoadPkcs12CollectionFromFile(path, keystore.Password, X509KeyStorageFlags.EphemeralKeySet);
        var keys = all.Where(c => c.HasPrivateKey).ToList();
        if (!string.IsNullOrWhiteSpace(keystore.KeyAlias))
        {
            keys = [.. keys.Where(c => string.Equals(c.FriendlyName, keystore.KeyAlias, StringComparison.OrdinalIgnoreCase)
                || string.Equals(c.GetNameInfo(X509NameType.SimpleName, false), keystore.KeyAlias, StringComparison.OrdinalIgnoreCase))];
        }

        return keys.Count switch
        {
            1 => keys[0],
            0 => throw new InvalidOperationException($"The keystore '{path}' has no private key{(string.IsNullOrWhiteSpace(keystore.KeyAlias) ? string.Empty : $" of the alias '{keystore.KeyAlias}'")}"),
            _ => throw new InvalidOperationException($"The keystore '{path}' has {keys.Count} private keys; name one with Smp:Keystore:KeyAlias"),
        };
    }

    /// <inheritdoc/>
    public void Dispose() => _certificate?.Dispose();

    [LoggerMessage(Level = LogLevel.Error, Message = "No signing key is configured (Smp:Keystore:Path): service metadata can not be answered")]
    private static partial void LogNoKey(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Responses are signed with the key of '{Subject}', valid until {NotAfter}")]
    private static partial void LogKeyLoaded(ILogger logger, string subject, DateTime notAfter);
}
