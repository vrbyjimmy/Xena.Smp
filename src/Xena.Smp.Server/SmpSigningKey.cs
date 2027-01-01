// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Formats.Asn1;
using System.Net.Security;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xena.Smp.Publishing;

namespace Xena.Smp.Server;

/// <summary>
/// The key that signs the responses, loaded once at start-up from a PKCS#12 file or from a PEM certificate and key.
/// Without a configured key the SMP starts, but answers service metadata with HTTP 500, as phoss-SMP does. It can be
/// loaded again while the SMP runs, so that a new certificate needs no restart.
/// </summary>
public sealed partial class SmpSigningKey : IDisposable
{
    private readonly ILogger? _logger;
    private readonly SmpKeystoreOptions? _keystore;

    // all of it is of one reading of the file, which may be replaced or broken later
    private volatile Loaded? _loaded;

    /// <summary>Loads the configured key.</summary>
    public SmpSigningKey(IOptions<SmpServerOptions> options, ILogger<SmpSigningKey> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
        var keystore = options.Value.Keystore;
        if (string.IsNullOrWhiteSpace(keystore.Path))
        {
            LogNoKey(logger);
            return;
        }

        _keystore = keystore;
        _loaded = Load();
    }

    /// <summary>Uses the given certificate with its private key.</summary>
    public SmpSigningKey(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        _loaded = new Loaded(new SmpXmlSigner(certificate), [certificate], new Lazy<SslStreamCertificateContext>(() => CreateClientCertificateContext(certificate, null)));
    }

    /// <summary>The signer, or <c>null</c> without a key.</summary>
    public SmpXmlSigner? Signer => _loaded?.Signer;

    /// <summary>
    /// Loads the key again. When that fails the present one stays. The old one is not disposed, as requests may use it.
    /// </summary>
    public void Reload()
    {
        if (_keystore is not null)
        {
            _loaded = Load();
        }
    }

    /// <summary>The certificate of the key with those of its issuers that the keystore has, the issuer of each after it.</summary>
    public IReadOnlyList<X509Certificate2> Chain => _loaded?.Chain ?? [];

    private Loaded Load()
    {
        var certificate = Load(_keystore!);
        var signer = new SmpXmlSigner(certificate);
        LogKeyLoaded(_logger!, signer.SubjectName, certificate.NotAfter);
        var context = CreateClientCertificateContext(certificate, _keystore);
        return new Loaded(signer, SmpCertificateStore.Sort(certificate, LoadIssuers(_keystore!)), new Lazy<SslStreamCertificateContext>(context));
    }

    /// <summary>
    /// The certificate with its issuers for TLS connections in which the SMP is the client, or <c>null</c> without a
    /// key. The issuers of the keystore are sent too: the other side may know only the root.
    /// </summary>
    public SslStreamCertificateContext? CreateClientCertificateContext() => _loaded?.ClientContext.Value;

    /// <summary>The certificate with its issuers in the keystore.</summary>
    internal static SslStreamCertificateContext CreateClientCertificateContext(X509Certificate2 certificate, SmpKeystoreOptions? keystore)
    {
        var issuers = keystore is null ? [] : LoadIssuers(keystore);

        // the TLS of Windows can not use a key that is only in memory
        if (OperatingSystem.IsWindows() && keystore is not null)
        {
            certificate = string.IsNullOrWhiteSpace(keystore.PrivateKeyPath)
                ? Load(keystore, X509KeyStorageFlags.DefaultKeySet)
                : X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pkcs12), null);
        }

        return SslStreamCertificateContext.Create(certificate, issuers, offline: true);
    }

    /// <summary>The certificates of the keystore without a private key.</summary>
    internal static X509Certificate2Collection LoadIssuers(SmpKeystoreOptions keystore)
    {
        var issuers = new X509Certificate2Collection();
        if (string.IsNullOrWhiteSpace(keystore.PrivateKeyPath))
        {
            issuers.AddRange(X509CertificateLoader.LoadPkcs12CollectionFromFile(keystore.Path!, keystore.Password, X509KeyStorageFlags.EphemeralKeySet).Where(c => !c.HasPrivateKey).ToArray());
        }
        else
        {
            issuers.ImportFromPemFile(keystore.Path!);
        }

        return issuers;
    }

    /// <summary>Loads the key of the options.</summary>
    public static X509Certificate2 Load(SmpKeystoreOptions keystore, X509KeyStorageFlags storage = X509KeyStorageFlags.EphemeralKeySet)
    {
        ArgumentNullException.ThrowIfNull(keystore);
        var path = keystore.Path ?? throw new InvalidOperationException("Smp:Keystore:Path is not configured");
        if (!string.IsNullOrWhiteSpace(keystore.PrivateKeyPath))
        {
            return string.IsNullOrEmpty(keystore.PrivateKeyPassword)
                ? X509Certificate2.CreateFromPemFile(path, keystore.PrivateKeyPath)
                : X509Certificate2.CreateFromEncryptedPemFile(path, keystore.PrivateKeyPassword, keystore.PrivateKeyPath);
        }

        var all = X509CertificateLoader.LoadPkcs12CollectionFromFile(path, keystore.Password, storage);
        var keys = all.Where(c => c.HasPrivateKey).ToList();
        if (!string.IsNullOrWhiteSpace(keystore.KeyAlias))
        {
            // the alias is the friendly name of the entry (as a Java keystore writes it); else the common name
            var named = GetThumbprintsOfAlias(File.ReadAllBytes(path), keystore.Password, keystore.KeyAlias);
            var byAlias = keys.Where(c => named.Contains(c.Thumbprint)).ToList();
            keys = byAlias.Count > 0
                ? byAlias
                : [.. keys.Where(c => string.Equals(c.GetNameInfo(X509NameType.SimpleName, false), keystore.KeyAlias, StringComparison.OrdinalIgnoreCase))];
        }

        return keys.Count switch
        {
            1 => keys[0],
            0 => throw new InvalidOperationException($"The keystore '{path}' has no private key{(string.IsNullOrWhiteSpace(keystore.KeyAlias) ? string.Empty : $" of the alias '{keystore.KeyAlias}'")}"),
            _ => throw new InvalidOperationException($"The keystore '{path}' has {keys.Count} private keys; name one with Smp:Keystore:KeyAlias"),
        };
    }

    /// <summary>
    /// The thumbprints of the certificates of a PKCS#12 file that have the friendly name, or whose private key has it
    /// (matched by the local key ID). The friendly name is not read by <see cref="X509Certificate2"/> outside Windows.
    /// </summary>
    public static HashSet<string> GetThumbprintsOfAlias(byte[] pkcs12, string? password, string alias)
    {
        ArgumentNullException.ThrowIfNull(alias);
        var info = Pkcs12Info.Decode(pkcs12, out _);
        var certificates = new List<(string Thumbprint, string? Name, string? KeyId)>();
        var keyIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var safe in info.AuthenticatedSafe)
        {
            if (safe.ConfidentialityMode == Pkcs12ConfidentialityMode.Password)
            {
                safe.Decrypt(password ?? string.Empty);
            }
            else if (safe.ConfidentialityMode != Pkcs12ConfidentialityMode.None)
            {
                continue;
            }

            foreach (var bag in safe.GetBags())
            {
                var name = GetAttribute(bag, FriendlyNameOid, ReadBmpString);
                var keyId = GetAttribute(bag, LocalKeyIdOid, ReadOctetString);
                if (bag is Pkcs12CertBag { IsX509Certificate: true } certBag)
                {
                    using var certificate = certBag.GetCertificate();
                    certificates.Add((certificate.Thumbprint, name, keyId));
                }
                else if (bag is Pkcs12ShroudedKeyBag or Pkcs12KeyBag && keyId is not null
                    && string.Equals(name, alias, StringComparison.OrdinalIgnoreCase))
                {
                    keyIds.Add(keyId);
                }
            }
        }

        return [.. certificates
            .Where(c => string.Equals(c.Name, alias, StringComparison.OrdinalIgnoreCase) || (c.KeyId is not null && keyIds.Contains(c.KeyId)))
            .Select(c => c.Thumbprint)];
    }

    private sealed record Loaded(SmpXmlSigner Signer, IReadOnlyList<X509Certificate2> Chain, Lazy<SslStreamCertificateContext> ClientContext);

    private const string FriendlyNameOid = "1.2.840.113549.1.9.20";
    private const string LocalKeyIdOid = "1.2.840.113549.1.9.21";

    private static string? GetAttribute(Pkcs12SafeBag bag, string oid, Func<byte[], string?> read)
    {
        foreach (var attribute in bag.Attributes)
        {
            if (attribute.Oid.Value == oid && attribute.Values.Count > 0)
            {
                try
                {
                    return read(attribute.Values[0].RawData);
                }
                catch (AsnContentException)
                {
                    return null;
                }
            }
        }

        return null;
    }

    private static string ReadBmpString(byte[] data) => new AsnReader(data, AsnEncodingRules.BER).ReadCharacterString(UniversalTagNumber.BMPString);

    private static string ReadOctetString(byte[] data) => Convert.ToHexString(new AsnReader(data, AsnEncodingRules.BER).ReadOctetString());

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_keystore is not null)
        {
            _loaded?.Signer.Certificate.Dispose();
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "No signing key is configured (Smp:Keystore:Path): service metadata can not be answered")]
    private static partial void LogNoKey(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Responses are signed with the key of '{Subject}', valid until {NotAfter}")]
    private static partial void LogKeyLoaded(ILogger logger, string subject, DateTime notAfter);
}
