// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Xena.Smp.Publishing;

/// <summary>
/// Signs the ServiceMetadata responses with an enveloped XML signature over the whole document, as phoss-SMP does:
/// SHA-256 digest, the signature method of the key (RSA-SHA256 or ECDSA-SHA256), canonicalization C14N 1.0 inclusive
/// for Peppol and OASIS BDXR SMP 1 and C14N 1.1 for OASIS BDXR SMP 2, and the subject name and certificate in the
/// <c>KeyInfo</c>.
/// </summary>
public sealed class SmpXmlSigner
{
    /// <summary>The canonicalization C14N 1.1 without comments.</summary>
    public const string C14N11Url = "http://www.w3.org/2006/12/xml-c14n11";

    /// <summary>The signature method ECDSA with SHA-256.</summary>
    public const string EcdsaSha256Url = "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha256";

    static SmpXmlSigner()
    {
        CryptoConfig.AddAlgorithm(typeof(XmlDsigC14N11Transform), C14N11Url);
        CryptoConfig.AddAlgorithm(typeof(EcdsaSha256SignatureDescription), EcdsaSha256Url);
    }

    private readonly AsymmetricAlgorithm _key;

    /// <summary>Creates a signer of the certificate, which must have its private key (RSA or EC).</summary>
    /// <exception cref="ArgumentException">The certificate has no private key or one of another algorithm.</exception>
    public SmpXmlSigner(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        Certificate = certificate;
        if (certificate.GetRSAPrivateKey() is { } rsa)
        {
            _key = rsa;
            SignatureMethod = SignedXml.XmlDsigRSASHA256Url;
        }
        else if (certificate.GetECDsaPrivateKey() is { } ecdsa)
        {
            _key = ecdsa;
            SignatureMethod = EcdsaSha256Url;
        }
        else
        {
            throw new ArgumentException(
                "The certificate '" + certificate.Subject + "' has no private key of a supported algorithm for signing SMP responses. Supported are RSA and EC.",
                nameof(certificate));
        }

        SubjectName = GetRfc2253Name(certificate.SubjectName);
    }

    /// <summary>The certificate of the signing key.</summary>
    public X509Certificate2 Certificate { get; }

    /// <summary>The signature method, following the key.</summary>
    public string SignatureMethod { get; }

    /// <summary>The subject of the certificate in RFC 2253 form, as written in the <c>KeyInfo</c>.</summary>
    public string SubjectName { get; }

    /// <summary>The canonicalization of the <c>SignedInfo</c> for the specification.</summary>
    public static string GetCanonicalizationMethod(SmpRestType type)
        => type == SmpRestType.Bdxr2 ? C14N11Url : SignedXml.XmlDsigC14NTransformUrl;

    /// <summary>Signs the document: the <c>Signature</c> becomes the last child of its root element.</summary>
    public XmlDocument Sign(XDocument document, SmpRestType type)
    {
        ArgumentNullException.ThrowIfNull(document);
        var xml = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        using (var reader = document.CreateReader())
        {
            xml.Load(reader);
        }

        var signed = new SignedXml(xml) { SigningKey = _key };
        signed.SignedInfo!.CanonicalizationMethod = GetCanonicalizationMethod(type);
        signed.SignedInfo.SignatureMethod = SignatureMethod;
        var reference = new Reference(string.Empty) { DigestMethod = SignedXml.XmlDsigSHA256Url };
        reference.AddTransform(new XmlDsigEnvelopedSignatureTransform());
        signed.AddReference(reference);

        var x509Data = new KeyInfoX509Data();
        x509Data.AddSubjectName(SubjectName);
        x509Data.AddCertificate(Certificate);
        signed.KeyInfo = new KeyInfo();
        signed.KeyInfo.AddClause(x509Data);
        signed.ComputeSignature();

        xml.DocumentElement!.AppendChild(xml.ImportNode(signed.GetXml(), true));
        return xml;
    }

    /// <summary>Signs the document and returns its UTF-8 bytes, with XML declaration and without indentation.</summary>
    public byte[] SignToBytes(XDocument document, SmpRestType type)
    {
        var xml = Sign(document, type);
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            Indent = false,

            // a carriage return in the content must stay &#13;, else the signature breaks
            NewLineHandling = NewLineHandling.Entitize,
        }))
        {
            xml.Save(writer);
        }

        return stream.ToArray();
    }

    /// <summary>
    /// Checks the enveloped signature of a signed response against the certificate in its <c>KeyInfo</c>.
    /// Returns <c>false</c> when there is no valid signature.
    /// </summary>
    /// <remarks>
    /// This proves only that the document was not changed after it was signed by the key of <paramref name="certificate"/>:
    /// anyone can sign with a key of their own. A client must also check that <paramref name="certificate"/> is the trusted
    /// certificate of the SMP (or issued by a trusted CA) before it uses the content.
    /// </remarks>
    public static bool Verify(byte[] signedXml, out X509Certificate2? certificate)
    {
        ArgumentNullException.ThrowIfNull(signedXml);
        certificate = null;
        var xml = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        using (var stream = new MemoryStream(signedXml))
        {
            xml.Load(stream);
        }

        var nodes = xml.GetElementsByTagName("Signature", SignedXml.XmlDsigNamespaceUrl);
        if (nodes.Count != 1)
        {
            return false;
        }

        var signed = new SignedXml(xml);
        signed.SafeCanonicalizationMethods.Add(C14N11Url);
        signed.LoadXml((XmlElement)nodes[0]!);

        // only a signature of the whole document counts (one reference to "" with the enveloped transform), else parts
        // of it could be changed beside a valid signature
        if (signed.SignedInfo?.References is not { Count: 1 } references || references[0] is not Reference { Uri: "" } reference
            || !Enumerable.Range(0, reference.TransformChain.Count).Any(i => reference.TransformChain[i] is XmlDsigEnvelopedSignatureTransform))
        {
            return false;
        }

        var x509 = signed.KeyInfo.OfType<KeyInfoX509Data>().SelectMany(d => d.Certificates?.OfType<X509Certificate2>() ?? []).FirstOrDefault();
        if (x509 is null)
        {
            return false;
        }

        certificate = x509;
        AsymmetricAlgorithm? key = x509.GetRSAPublicKey();
        key ??= x509.GetECDsaPublicKey();
        return key is not null && signed.CheckSignature(key);
    }

    /// <summary>The name in RFC 2253 form (as <c>X500Principal.getName()</c> of Java): most specific part first, separated by <c>,</c>.</summary>
    public static string GetRfc2253Name(X500DistinguishedName name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var parts = new List<string>();
        foreach (var rdn in name.EnumerateRelativeDistinguishedNames(reversed: true))
        {
            if (rdn.HasMultipleElements)
            {
                // rare; the plain .NET form of the whole name is the best guess
                return name.Decode(X500DistinguishedNameFlags.UseCommas);
            }

            var oid = rdn.GetSingleElementType().Value ?? string.Empty;
            var value = rdn.GetSingleElementValue();
            parts.Add(value is null ? oid + "=#" + Convert.ToHexString(rdn.RawData.Span).ToLowerInvariant() : GetRfc2253Type(oid) + "=" + Escape(value));
        }

        return string.Join(',', parts);
    }

    /// <summary>The name of a part of a distinguished name, e.g. <c>CN</c>; its OID when RFC 2253 has none for it.</summary>
    public static string GetRfc2253Type(string oid) => oid switch
    {
        "2.5.4.3" => "CN",
        "2.5.4.6" => "C",
        "2.5.4.7" => "L",
        "2.5.4.8" => "ST",
        "2.5.4.9" => "STREET",
        "2.5.4.10" => "O",
        "2.5.4.11" => "OU",
        "0.9.2342.19200300.100.1.25" => "DC",
        "0.9.2342.19200300.100.1.1" => "UID",
        _ => oid,
    };

    private static string Escape(string value)
    {
        var ret = new StringBuilder(value.Length + 4);
        for (var i = 0; i < value.Length; ++i)
        {
            var c = value[i];
            if (c is ',' or '+' or '"' or '\\' or '<' or '>' or ';' || (c == '#' && i == 0) || (c == ' ' && (i == 0 || i == value.Length - 1)))
            {
                ret.Append('\\');
            }

            ret.Append(c);
        }

        return ret.ToString();
    }
}

/// <summary>
/// Canonical XML 1.1 without comments. It differs from 1.0 only in how <c>xml:id</c> and <c>xml:base</c> of the
/// ancestors of a document subset are handled; the documents signed here carry no such attributes, so the output of
/// C14N 1.0 is used.
/// </summary>
public sealed class XmlDsigC14N11Transform : XmlDsigC14NTransform
{
    /// <summary>Creates the transform.</summary>
    public XmlDsigC14N11Transform() => Algorithm = SmpXmlSigner.C14N11Url;
}

/// <summary>ECDSA with SHA-256 for <see cref="SignedXml"/>; signatures in the IEEE P1363 form (r and s) that XML signatures use.</summary>
public sealed class EcdsaSha256SignatureDescription : SignatureDescription
{
    /// <summary>Creates the description.</summary>
    public EcdsaSha256SignatureDescription()
    {
        KeyAlgorithm = typeof(ECDsa).AssemblyQualifiedName;
        DigestAlgorithm = typeof(SHA256).AssemblyQualifiedName;
    }

    /// <inheritdoc/>
    public override HashAlgorithm CreateDigest() => SHA256.Create();

    /// <inheritdoc/>
    public override AsymmetricSignatureFormatter CreateFormatter(AsymmetricAlgorithm key) => new Formatter((ECDsa)key);

    /// <inheritdoc/>
    public override AsymmetricSignatureDeformatter CreateDeformatter(AsymmetricAlgorithm key) => new Deformatter((ECDsa)key);

    private sealed class Formatter(ECDsa key) : AsymmetricSignatureFormatter
    {
        public override byte[] CreateSignature(byte[] rgbHash) => key.SignHash(rgbHash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

        public override void SetHashAlgorithm(string strName)
        {
        }

        public override void SetKey(AsymmetricAlgorithm key)
        {
        }
    }

    private sealed class Deformatter(ECDsa key) : AsymmetricSignatureDeformatter
    {
        public override bool VerifySignature(byte[] rgbHash, byte[] rgbSignature)
            => key.VerifyHash(rgbHash, rgbSignature, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

        public override void SetHashAlgorithm(string strName)
        {
        }

        public override void SetKey(AsymmetricAlgorithm key)
        {
        }
    }
}
