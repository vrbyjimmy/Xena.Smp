using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xena.Smp.Server;

namespace Xena.Smp.Tests;

[TestClass]
public sealed class SigningKeyTests
{
    private const string Password = "pw";

    [TestMethod]
    public void Load_ChoosesTheKeyByItsAlias()
    {
        var path = WriteKeystore(("other", TestKeys.Ec), ("smp", TestKeys.Rsa));
        try
        {
            using var smp = SmpSigningKey.Load(new SmpKeystoreOptions { Path = path, Password = Password, KeyAlias = "smp" });
            Assert.AreEqual(TestKeys.Rsa.Thumbprint, smp.Thumbprint);
            using var other = SmpSigningKey.Load(new SmpKeystoreOptions { Path = path, Password = Password, KeyAlias = "OTHER" });
            Assert.AreEqual(TestKeys.Ec.Thumbprint, other.Thumbprint);
            using var byName = SmpSigningKey.Load(new SmpKeystoreOptions { Path = path, Password = Password, KeyAlias = "Xena SMP Test EC" });
            Assert.AreEqual(TestKeys.Ec.Thumbprint, byName.Thumbprint);
            Assert.ThrowsExactly<InvalidOperationException>(() => SmpSigningKey.Load(new SmpKeystoreOptions { Path = path, Password = Password }));
            Assert.ThrowsExactly<InvalidOperationException>(() => SmpSigningKey.Load(new SmpKeystoreOptions { Path = path, Password = Password, KeyAlias = "none" }));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void Load_TakesTheOnlyKeyOrPem()
    {
        var path = TestKeys.WriteRsaPkcs12(Password);
        var certificatePath = Path.GetTempFileName();
        var keyPath = Path.GetTempFileName();
        try
        {
            using var only = SmpSigningKey.Load(new SmpKeystoreOptions { Path = path, Password = Password });
            Assert.AreEqual(TestKeys.Rsa.Thumbprint, only.Thumbprint);

            File.WriteAllText(certificatePath, TestKeys.Rsa.ExportCertificatePem());
            File.WriteAllText(keyPath, TestKeys.Rsa.GetRSAPrivateKey()!.ExportPkcs8PrivateKeyPem());
            using var pem = SmpSigningKey.Load(new SmpKeystoreOptions { Path = certificatePath, PrivateKeyPath = keyPath });
            Assert.IsTrue(pem.HasPrivateKey);
            Assert.AreEqual(TestKeys.Rsa.Thumbprint, pem.Thumbprint);
        }
        finally
        {
            File.Delete(path);
            File.Delete(certificatePath);
            File.Delete(keyPath);
        }
    }

    /// <summary>The keystores of Peppol certificates have 600 000 iterations; .NET refuses more than 300 000 by default.</summary>
    [TestMethod]
    public void Load_TakesKeystoreAndTruststoreWithManyIterations()
    {
        var path = WriteKeystore(600_000, ("cert", TestKeys.Rsa));
        try
        {
            var keystore = new SmpKeystoreOptions { Path = path, Password = Password, KeyAlias = "cert" };
            using var key = SmpSigningKey.Load(keystore);
            Assert.AreEqual(TestKeys.Rsa.Thumbprint, key.Thumbprint);

            var options = Options.Create(new SmpServerOptions { Keystore = keystore, Truststore = new SmpTruststoreOptions { Path = path, Password = Password } });
            using var signingKey = new SmpSigningKey(options, NullLogger<SmpSigningKey>.Instance);
            var stores = new SmpCertificateStores(signingKey, options, NullLogger<SmpCertificateStores>.Instance);
            Assert.IsNull(stores.Keystore.Error);
            Assert.IsNull(stores.Truststore.Error);
            Assert.AreEqual(TestKeys.Rsa.Thumbprint, stores.Truststore.Certificates.Single().Thumbprint);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>A PKCS#12 file as a Java keystore writes it: each entry with its alias as friendly name on key and certificate.</summary>
    private static string WriteKeystore(params (string Alias, X509Certificate2 Certificate)[] entries) => WriteKeystore(1000, entries);

    private static string WriteKeystore(int iterations, params (string Alias, X509Certificate2 Certificate)[] entries)
    {
        var builder = new Pkcs12Builder();
        var parameters = new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, iterations);
        var index = 0;
        foreach (var (alias, certificate) in entries)
        {
            var keyId = new byte[] { (byte)++index };
            var certificates = new Pkcs12SafeContents();
            var certBag = certificates.AddCertificate(certificate);
            certBag.Attributes.Add(FriendlyName(alias));
            certBag.Attributes.Add(new Pkcs9LocalKeyId(keyId));
            builder.AddSafeContentsEncrypted(certificates, Password, parameters);

            var keys = new Pkcs12SafeContents();
            AsymmetricAlgorithm key = (AsymmetricAlgorithm?)certificate.GetRSAPrivateKey() ?? certificate.GetECDsaPrivateKey()!;
            var keyBag = keys.AddShroudedKey(key, Password, parameters);
            keyBag.Attributes.Add(FriendlyName(alias));
            keyBag.Attributes.Add(new Pkcs9LocalKeyId(keyId));
            builder.AddSafeContentsUnencrypted(keys);
        }

        builder.SealWithMac(Password, HashAlgorithmName.SHA256, iterations);
        var path = Path.Combine(Path.GetTempPath(), "xena-smp-alias-" + Guid.NewGuid().ToString("N") + ".p12");
        File.WriteAllBytes(path, builder.Encode());
        return path;
    }

    private static AsnEncodedData FriendlyName(string alias)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.WriteCharacterString(UniversalTagNumber.BMPString, alias);
        return new Pkcs9AttributeObject("1.2.840.113549.1.9.20", writer.Encode());
    }
}
