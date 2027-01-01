using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Xena.Smp.Tests;

/// <summary>Self-signed keys of the tests.</summary>
internal static class TestKeys
{
    public static X509Certificate2 Rsa { get; } = Create(false);

    public static X509Certificate2 Ec { get; } = Create(true);

    /// <summary>The RSA key as a PKCS#12 file of a temporary path.</summary>
    public static string WriteRsaPkcs12(string password) => WritePkcs12(Rsa, password);

    /// <summary>The key as a PKCS#12 file of a temporary path.</summary>
    public static string WritePkcs12(X509Certificate2 key, string password)
    {
        var path = Path.Combine(Path.GetTempPath(), "xena-smp-test-" + Guid.NewGuid().ToString("N") + ".p12");
        File.WriteAllBytes(path, key.Export(X509ContentType.Pkcs12, password));
        return path;
    }

    private static X509Certificate2 Create(bool ec)
    {
        var name = new X500DistinguishedName(ec ? "CN=Xena SMP Test EC, O=Xena, C=CZ" : "CN=Xena SMP Test RSA, O=Xena, C=CZ");
        var now = DateTimeOffset.UtcNow;
        if (ec)
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var cert = new CertificateRequest(name, key, HashAlgorithmName.SHA256).CreateSelfSigned(now.AddDays(-1), now.AddYears(1));
            return X509CertificateLoader.LoadPkcs12(cert.Export(X509ContentType.Pkcs12), null, X509KeyStorageFlags.Exportable);
        }

        using var rsa = RSA.Create(2048);
        using var rsaCert = new CertificateRequest(name, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).CreateSelfSigned(now.AddDays(-1), now.AddYears(1));
        return X509CertificateLoader.LoadPkcs12(rsaCert.Export(X509ContentType.Pkcs12), null, X509KeyStorageFlags.Exportable);
    }
}
