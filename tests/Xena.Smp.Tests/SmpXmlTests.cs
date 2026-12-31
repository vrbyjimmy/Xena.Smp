using System.Security.Cryptography.X509Certificates;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Xena.Smp.Identifiers;
using Xena.Smp.Publishing;

namespace Xena.Smp.Tests;

[TestClass]
public sealed class SmpXmlTests
{
    private static readonly Lazy<XmlSchemaSet> Schemas = new(() => SmpXmlSchemas.All);

    internal static readonly ParticipantIdentifier Participant = new("iso6523-actorid-upis", "9915:xml");
    internal static readonly DocumentTypeIdentifier Invoice = new("busdox-docid-qns", "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017::2.1");
    internal static readonly DocumentTypeIdentifier Redirected = new("busdox-docid-qns", "urn:oasis:names:specification:ubl:schema:xsd:CreditNote-2::CreditNote##urn:cen.eu:en16931:2017::2.1");

    internal static SmpPublicParticipant CreateParticipant()
    {
        var certificate = Convert.ToBase64String(TestKeys.Rsa.RawData);
        var endpoint = new SmpPublicEndpoint(
            "peppol-transport-as4-v2_0", "https://ap.example.org/as4", false, null,
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), null, certificate,
            "Test & <service>", "mailto:support@example.org", "https://example.org/info", null);
        var info = new SmpPublicServiceInformation(Invoice.Scheme, Invoice.Value, null, [new SmpPublicProcess("cenbii-procid-ubl", "urn:fdc:peppol.eu:2017:poacc:billing:01:1.0", null, [endpoint])]);
        var redirect = new SmpPublicRedirect(Redirected.Scheme, Redirected.Value, "https://other-smp.example.org/iso6523-actorid-upis%3A%3A9915%3Axml", "CN=Other SMP", certificate, null);
        var card = new SmpPublicBusinessCard([new SmpPublicBusinessEntity(
            [new SmpPublicBusinessName("Xena s.r.o.", "cs"), new SmpPublicBusinessName("Xena Ltd.", null)],
            "CZ", "Praha", [new SmpPublicBusinessIdentifier("VAT", "CZ12345678")], ["https://example.org"],
            [new SmpPublicBusinessContact("Support", "Jan", "+420 123", "jan@example.org")],
            "More", new DateOnly(2026, 12, 31))]);
        return new SmpPublicParticipant(Participant.Scheme, Participant.Value, null, DateTimeOffset.UtcNow, [info], [redirect], card);
    }

    [TestMethod]
    public void Extension_DeclaresTheDefaultNamespaceOnce()
    {
        var document = XDocument.Parse($"""
            <s:ServiceGroup xmlns:s="http://busdox.org/serviceMetadata/publishing/1.0/" xmlns:id="http://busdox.org/transport/identifiers/1.0/" xmlns="urn:default" xmlns:x="urn:x">
              <id:ParticipantIdentifier scheme="{Participant.Scheme}">{Participant.Value}</id:ParticipantIdentifier>
              <s:ServiceMetadataReferenceCollection/>
              <s:Extension><x:r><e/><e/><f xmlns=""/><e/></x:r></s:Extension>
            </s:ServiceGroup>
            """);
        var extension = SmpXmlReader.ReadServiceGroup(SmpRestType.Peppol, document).Extension!;
        Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Count(extension, "urn:default"));
        var element = Xena.Smp.Extensions.SmpExtensionList.Of(extension).Extensions.Single().Any!;
        CollectionAssert.AreEqual(new[] { "urn:default", "urn:default", "", "urn:default" }, element.Elements().Select(e => e.Name.NamespaceName).ToArray());
    }

    [TestMethod]
    [DataRow(SmpRestType.Bdxr1)]
    [DataRow(SmpRestType.Bdxr2)]
    public void Extensions_ManySmallOnesDoNotBecomeLarge(SmpRestType type)
    {
        // 3000 extensions of a few characters, each with 8 namespaces of 256 characters declared at the root
        var document = new XDocument(SmpXmlWriter.ServiceMetadata(type, CreateParticipant(), Invoice)!);
        var endpoint = document.Descendants().First(e => e.Name.LocalName == "Endpoint");
        var prefixes = Enumerable.Range(0, 8).Select(i => ((char)('a' + i)).ToString()).ToList();
        document.Root!.Add(prefixes.Select(p => new XAttribute(XNamespace.Xmlns + p, "urn:" + new string(p[0], 252))));
        var any = new XElement(XName.Get("any", "urn:example"), string.Concat(prefixes.Select(p => p + ":")));
        void Add(int count)
        {
            var extensions = Enumerable.Range(0, count).Select(_ => type == SmpRestType.Bdxr1
                ? new XElement(SmpNamespaces.Bdxr1 + "Extension", any)
                : new XElement(SmpNamespaces.Bdxr2Extension + "SMPExtension", new XElement(SmpNamespaces.Bdxr2Extension + "ExtensionContent", any)));
            if (type == SmpRestType.Bdxr1)
            {
                endpoint.Add(extensions);
            }
            else
            {
                endpoint.Elements(SmpNamespaces.Bdxr2Extension + "SMPExtensions").Remove();
                endpoint.AddFirst(new XElement(SmpNamespaces.Bdxr2Extension + "SMPExtensions", extensions));
            }
        }

        // the payload of a client: without what LINQ to XML knows of the elements
        SmpServiceMetadataPayload Read()
        {
            var root = document.Descendants().First(e => e.Name.LocalName == "ServiceMetadata");
            var sent = new XElement(root);
            foreach (var declaration in document.Root!.Attributes().Where(a => a.IsNamespaceDeclaration && sent.Attribute(a.Name) is null))
            {
                sent.Add(new XAttribute(declaration));
            }

            return SmpXmlReader.ReadServiceMetadata(type, new XDocument(sent));
        }

        Add(2);
        StringAssert.Contains(Read().Processes[0].Endpoints[0].Extension, new string('h', 252));
        Add(3000);
        var error = Assert.ThrowsExactly<Xena.Smp.SmpBadRequestException>(Read);
        StringAssert.Contains(error.Message, "too many namespaces");
    }

    [TestMethod]
    public void Parse_LimitsTheAttributesOfAnElement()
    {
        static byte[] Create(int count) => System.Text.Encoding.UTF8.GetBytes("<a " + string.Join(' ', Enumerable.Range(0, count).Select(i => $"xmlns:p{i}=\"u\"")) + "/>");
        Assert.IsNotNull(SmpXmlReader.Parse(Create(100)));
        Assert.ThrowsExactly<Xena.Smp.SmpBadRequestException>(() => SmpXmlReader.Parse(Create(101)));
        foreach (var declaration in new[] { "xmlns:" + new string('p', 101) + "=\"u\"", "xmlns:p=\"" + new string('u', 257) + "\"", "xmlns=\"" + new string('u', 257) + "\"" })
        {
            Assert.ThrowsExactly<Xena.Smp.SmpBadRequestException>(() => SmpXmlReader.Parse(System.Text.Encoding.UTF8.GetBytes($"<a {declaration}/>")));
        }
    }

    [TestMethod]
    [DataRow("2027-02-05", "2027-02-05T00:00:00Z")]
    [DataRow("2027-02-05Z", "2027-02-05T00:00:00Z")]
    [DataRow("2027-02-05+01:00", "2027-02-04T23:00:00Z")]
    [DataRow("2027-02-05T10:20:30.5+01:00", "2027-02-05T09:20:30.5Z")]
    [DataRow("05/02/2027", null)]
    [DataRow("2027-02-05T", null)]
    public void DateTimes_AreReadStrictly(string text, string? expected)
    {
        Assert.AreEqual(expected is not null, SmpXmlText.TryParseDateTime(text, out var value));
        if (expected is not null)
        {
            Assert.AreEqual(DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), value);
        }
    }

    [TestMethod]
    public void Extension_EmptyEntriesAreReadable()
    {
        Assert.IsTrue(Xena.Smp.Extensions.SmpExtensionList.IsReadable("[{}]"));
        Assert.IsTrue(Xena.Smp.Extensions.SmpExtensionList.IsReadable("[]"));
        Assert.IsFalse(Xena.Smp.Extensions.SmpExtensionList.IsReadable("[1]"));
    }

    [TestMethod]
    public void Extension_KeepsThePrefixesOfItsValues()
    {
        var document = XDocument.Parse($"""
            <ServiceGroup xmlns="http://busdox.org/serviceMetadata/publishing/1.0/" xmlns:id="http://busdox.org/transport/identifiers/1.0/"
                xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:x="urn:x" xmlns:unused="urn:unused">
              <id:ParticipantIdentifier scheme="{Participant.Scheme}">{Participant.Value}</id:ParticipantIdentifier>
              <ServiceMetadataReferenceCollection/>
              <Extension><x:e><x:v xsi:type="xs:string">a</x:v></x:e></Extension>
            </ServiceGroup>
            """);
        var extension = SmpXmlReader.ReadServiceGroup(SmpRestType.Peppol, document).Extension!;
        var element = Xena.Smp.Extensions.SmpExtensionList.Of(extension).Extensions.Single().Any!;
        Assert.AreEqual("http://www.w3.org/2001/XMLSchema", element.Elements().Single().GetNamespaceOfPrefix("xs")?.NamespaceName);
        Assert.IsNull(element.GetNamespaceOfPrefix("unused"));

        // of two prefixes of a namespace the one the extension does not declare anew
        var twice = XDocument.Parse(document.ToString(SaveOptions.DisableFormatting).Replace("xmlns:unused=\"urn:unused\"", "xmlns:b=\"urn:x\"", StringComparison.Ordinal)
            .Replace("<x:e><x:v xsi:type=\"xs:string\">a</x:v></x:e>", "<e xmlns=\"urn:e\" xmlns:x=\"urn:y\" b:c=\"1\"/>", StringComparison.Ordinal));
        var kept = Xena.Smp.Extensions.SmpExtensionList.Of(SmpXmlReader.ReadServiceGroup(SmpRestType.Peppol, twice).Extension!).Extensions.Single().Any!;
        Assert.AreEqual("urn:x", kept.GetNamespaceOfPrefix("b")?.NamespaceName);

        // inside an expression
        var expression = XDocument.Parse(document.ToString(SaveOptions.DisableFormatting).Replace("xsi:type=\"xs:string\"", "test=\"count(//a)-xs:integer(@b)\"", StringComparison.Ordinal));
        StringAssert.Contains(SmpXmlReader.ReadServiceGroup(SmpRestType.Peppol, expression).Extension, "http://www.w3.org/2001/XMLSchema");

        // a prefix the writer would make up itself
        var made = XDocument.Parse(document.ToString(SaveOptions.DisableFormatting).Replace("xs:", "p1:", StringComparison.Ordinal).Replace("xmlns:xs=", "xmlns:p1=", StringComparison.Ordinal)
            .Replace("<x:e><x:v xsi:type=\"p1:string\">a</x:v></x:e>", "<e xmlns=\"urn:x\" xsi:type=\"p1:string\"/>", StringComparison.Ordinal));
        StringAssert.Contains(SmpXmlReader.ReadServiceGroup(SmpRestType.Peppol, made).Extension, "p1:string");
    }

    [TestMethod]
    [DoNotParallelize]
    public void Schemas_NamesOfDocumentsAreForgotten()
    {
        // 60 MB of ever new namespaces: a set that keeps them all would hold them for good
        var before = GC.GetTotalMemory(true);
        for (var i = 0; i < 30; i++)
        {
            var document = new XDocument(new XElement(XName.Get("ServiceGroup", "urn:x"), new XAttribute(XNamespace.Xmlns + "x", i + new string('n', 1024 * 1024))));
            Assert.IsTrue(SmpXmlSchemas.Validate(document).Count > 0);
        }

        Assert.IsTrue(GC.GetTotalMemory(true) - before < 40 * 1024 * 1024);
    }

    [TestMethod]
    [DataRow(SmpRestType.Peppol)]
    [DataRow(SmpRestType.Bdxr1)]
    [DataRow(SmpRestType.Bdxr2)]
    public void ServiceGroup_IsValid(SmpRestType type)
    {
        var participant = CreateParticipant();
        var document = SmpXmlWriter.ServiceGroup(type, participant, d => "https://smp.example.org/" + SmpUrlCoder.EncodeIdentifier(participant.ParticipantId) + "/services/" + SmpUrlCoder.EncodeIdentifier(d));
        Validate(document);
        var text = document.ToString();
        Assert.Contains("9915:xml", text);
        if (type != SmpRestType.Bdxr2)
        {
            // the redirect is referenced too
            Assert.Contains(SmpUrlCoder.EncodeIdentifier(Redirected), text);
        }
    }

    [TestMethod]
    [DataRow(SmpRestType.Peppol)]
    [DataRow(SmpRestType.Bdxr1)]
    [DataRow(SmpRestType.Bdxr2)]
    public void ServiceMetadata_SignedIsValid(SmpRestType type)
    {
        var participant = CreateParticipant();
        foreach (var documentType in new[] { Invoice, Redirected })
        {
            var document = SmpXmlWriter.ServiceMetadata(type, participant, documentType);
            Assert.IsNotNull(document);
            var bytes = new SmpXmlSigner(TestKeys.Rsa).SignToBytes(document, type);
            Validate(XDocument.Parse(System.Text.Encoding.UTF8.GetString(bytes)));
            Assert.IsTrue(SmpXmlSigner.Verify(bytes, out var signer));
            Assert.AreEqual(TestKeys.Rsa.Thumbprint, signer!.Thumbprint);
        }
    }

    [TestMethod]
    [DataRow(SmpRestType.Peppol)]
    [DataRow(SmpRestType.Bdxr1)]
    [DataRow(SmpRestType.Bdxr2)]
    public void ServiceMetadata_WithoutOptionalDataIsValid(SmpRestType type)
    {
        var endpoint = new SmpPublicEndpoint("peppol-transport-as4-v2_0", "https://ap.example.org/as4", false, null, null, null, null, null, null, null, null);
        var info = new SmpPublicServiceInformation(Invoice.Scheme, Invoice.Value, null, [new SmpPublicProcess("cenbii-procid-ubl", "urn:p", null, [endpoint])]);
        var redirect = new SmpPublicRedirect(Redirected.Scheme, Redirected.Value, "https://other.example.org/a+b/x%20y", null, null, null);
        var participant = new SmpPublicParticipant(Participant.Scheme, Participant.Value, null, null, [info], [redirect], null);
        foreach (var documentType in new[] { Invoice, Redirected })
        {
            var document = SmpXmlWriter.ServiceMetadata(type, participant, documentType)!;
            Validate(XDocument.Parse(System.Text.Encoding.UTF8.GetString(new SmpXmlSigner(TestKeys.Rsa).SignToBytes(document, type))));
        }

        // a plus of the path stays a plus, a space is %20
        Assert.Contains("https://other.example.org/a%2Bb/x%20y", SmpXmlWriter.ServiceMetadata(SmpRestType.Peppol, participant, Redirected)!.ToString());
    }

    [TestMethod]
    [DataRow(SmpRestType.Peppol)]
    [DataRow(SmpRestType.Bdxr1)]
    [DataRow(SmpRestType.Bdxr2)]
    public void Extensions_WithAndWithoutContentAreValid(SmpRestType type)
    {
        const string extensions = "[{\"ID\":\"no-content\",\"Reason\":\"only metadata\"},{\"ID\":\"with\",\"Any\":\"<x:a xmlns:x=\\\"urn:x\\\">1</x:a>\"}]";
        var participant = CreateParticipant() with { Extension = extensions };
        var document = SmpXmlWriter.ServiceGroup(type, participant, _ => "https://smp.example.org/x");
        Validate(document);
        Assert.AreEqual(0, document.Descendants().Count(e => e.Value == "only metadata"), "an extension without content is left out");

        // Peppol has room for the content of the first extension only (as phoss-SMP)
        Assert.AreEqual(type == SmpRestType.Peppol ? 0 : 1, document.Descendants(XName.Get("a", "urn:x")).Count());
    }

    [TestMethod]
    public void Signature_OfAPartOnlyIsRefused()
    {
        var xml = new XmlDocument { PreserveWhitespace = true };
        xml.LoadXml("<root><part Id=\"x\">signed</part><other>changeable</other></root>");
        var signed = new System.Security.Cryptography.Xml.SignedXml(xml) { SigningKey = TestKeys.Rsa.GetRSAPrivateKey() };
        signed.AddReference(new System.Security.Cryptography.Xml.Reference("#x") { DigestMethod = System.Security.Cryptography.Xml.SignedXml.XmlDsigSHA256Url });
        signed.SignedInfo!.SignatureMethod = System.Security.Cryptography.Xml.SignedXml.XmlDsigRSASHA256Url;
        var keyInfo = new System.Security.Cryptography.Xml.KeyInfo();
        keyInfo.AddClause(new System.Security.Cryptography.Xml.KeyInfoX509Data(TestKeys.Rsa));
        signed.KeyInfo = keyInfo;
        signed.ComputeSignature();
        xml.DocumentElement!.AppendChild(xml.ImportNode(signed.GetXml(), true));
        Assert.IsFalse(SmpXmlSigner.Verify(System.Text.Encoding.UTF8.GetBytes(xml.OuterXml), out _));
    }

    [TestMethod]
    public void ServiceMetadata_OfUnknownDocumentTypeIsNull()
        => Assert.IsNull(SmpXmlWriter.ServiceMetadata(SmpRestType.Peppol, CreateParticipant(), new DocumentTypeIdentifier("busdox-docid-qns", "unknown")));

    [TestMethod]
    public void ServiceMetadata_Peppol_HasExpectedContent()
    {
        var document = SmpXmlWriter.ServiceMetadata(SmpRestType.Peppol, CreateParticipant(), Invoice)!;
        XNamespace smp = "http://busdox.org/serviceMetadata/publishing/1.0/";
        XNamespace wsa = "http://www.w3.org/2005/08/addressing";
        var endpoint = document.Descendants(smp + "Endpoint").Single();
        Assert.AreEqual("peppol-transport-as4-v2_0", endpoint.Attribute("transportProfile")?.Value);
        Assert.AreEqual("https://ap.example.org/as4", endpoint.Element(wsa + "EndpointReference")?.Element(wsa + "Address")?.Value);
        Assert.AreEqual("2026-01-01T00:00:00Z", endpoint.Element(smp + "ServiceActivationDate")?.Value);
        Assert.AreEqual("Test & <service>", endpoint.Element(smp + "ServiceDescription")?.Value);
        var redirect = SmpXmlWriter.ServiceMetadata(SmpRestType.Peppol, CreateParticipant(), Redirected)!;
        Assert.AreEqual("CN=Other SMP", redirect.Descendants(smp + "CertificateUID").Single().Value);
    }

    [TestMethod]
    [DataRow(SmpRestType.Peppol)]
    [DataRow(SmpRestType.Bdxr1)]
    public void CompleteServiceGroup_IsValid(SmpRestType type)
    {
        var participant = CreateParticipant();
        Validate(SmpXmlWriter.CompleteServiceGroup(type, participant, d => "https://smp.example.org/x/services/" + SmpUrlCoder.EncodeIdentifier(d)));
    }

    [TestMethod]
    [DataRow("profile")]
    [DataRow("elements")]
    [DataRow("escaped")]
    public void Bdxr2_WhatManyProcessesShareIsLimited(string what)
    {
        var cac = SmpNamespaces.Bdxr2Aggregate;
        var ext = SmpNamespaces.Bdxr2Extension;
        Assert.IsTrue(SmpXmlReader.ReadServiceMetadata(SmpRestType.Bdxr2, Create(2)).Processes.Count > 1);
        // one process shares nothing
        Assert.IsTrue(SmpXmlReader.ReadServiceMetadata(SmpRestType.Bdxr2, Create(1, 40)).Processes.Count > 0);
        StringAssert.Contains(Assert.ThrowsExactly<SmpBadRequestException>(() => SmpXmlReader.ReadServiceMetadata(SmpRestType.Bdxr2, Create(300))).Message, "too large");

        XDocument Create(int processes, int times = 1)
        {
            var document = SmpXmlWriter.ServiceMetadata(SmpRestType.Bdxr2, CreateParticipant(), Invoice)!;
            var metadata = document.Descendants(cac + "ProcessMetadata").First();
            if (what == "profile")
            {
                metadata.Descendants(SmpNamespaces.Bdxr2Basic + "TransportProfileID").First().Value = new string('p', 200_000 * times);
            }
            else
            {
                var any = new XElement(XName.Get("any", "urn:example"), what == "elements"
                    ? Enumerable.Range(0, 10_000 * times).Select(_ => new XElement("a"))
                    : new string('\u3000', 40_000 * times));
                metadata.Elements(ext + "SMPExtensions").Remove();
                metadata.AddFirst(new XElement(ext + "SMPExtensions", new XElement(ext + "SMPExtension", new XElement(ext + "ExtensionContent", any))));
            }

            var process = metadata.Element(cac + "Process")!;
            process.AddAfterSelf(Enumerable.Range(1, processes - 1).Select(_ => new XElement(process)));
            return document;
        }
    }

    [TestMethod]
    public void Bdxr2_ProcessMetadataWithoutProcessOrWithARedirectIsRefused()
    {
        var cac = SmpNamespaces.Bdxr2Aggregate;
        var document = SmpXmlWriter.ServiceMetadata(SmpRestType.Bdxr2, CreateParticipant(), Invoice)!;
        Assert.IsTrue(SmpXmlReader.ReadServiceMetadata(SmpRestType.Bdxr2, new XDocument(document)).Processes.Count > 0);

        var withoutProcess = new XDocument(document);
        withoutProcess.Descendants(cac + "Process").Remove();
        Assert.ThrowsExactly<Xena.Smp.SmpBadRequestException>(() => SmpXmlReader.ReadServiceMetadata(SmpRestType.Bdxr2, withoutProcess));

        var withRedirect = new XDocument(document);
        var metadata = withRedirect.Descendants(cac + "ProcessMetadata").First();
        metadata.Add(new XElement(cac + "Redirect", new XElement(SmpNamespaces.Bdxr2Basic + "PublisherURI", "https://other.example.org")));
        Assert.ThrowsExactly<Xena.Smp.SmpBadRequestException>(() => SmpXmlReader.ReadServiceMetadata(SmpRestType.Bdxr2, withRedirect));
    }

    [TestMethod]
    public void Bdxr2_WhatCanNotBeStoredIsRefused()
    {
        var cac = SmpNamespaces.Bdxr2Aggregate;
        var ext = SmpNamespaces.Bdxr2Extension;
        var document = SmpXmlWriter.ServiceMetadata(SmpRestType.Bdxr2, CreateParticipant(), Invoice)!;
        void Refused(Action<XDocument> change)
        {
            var changed = new XDocument(document);
            change(changed);
            Assert.ThrowsExactly<Xena.Smp.SmpBadRequestException>(() => SmpXmlReader.ReadServiceMetadata(SmpRestType.Bdxr2, changed));
        }

        XElement Redirect() => new(cac + "ProcessMetadata", new XElement(cac + "Redirect", new XElement(SmpNamespaces.Bdxr2Basic + "PublisherURI", "https://other.example.org")));
        Refused(d => d.Descendants(cac + "ProcessMetadata").First().Elements(cac + "Endpoint").Remove());

        // every process gets the extension: 200 x 300 000 characters
        Refused(d =>
        {
            var metadata = d.Descendants(cac + "ProcessMetadata").First();
            var process = metadata.Element(cac + "Process")!;
            process.AddAfterSelf(Enumerable.Range(0, 199).Select(_ => new XElement(process)));
            metadata.AddFirst(new XElement(ext + "SMPExtensions", new XElement(ext + "SMPExtension", new XElement(ext + "ExtensionContent", new XElement(XName.Get("any", "urn:example"), new string('x', 300_000))))));
        });

        // the same of the endpoint
        Refused(d =>
        {
            var metadata = d.Descendants(cac + "ProcessMetadata").First();
            var process = metadata.Element(cac + "Process")!;
            process.AddAfterSelf(Enumerable.Range(0, 199).Select(_ => new XElement(process)));
            metadata.Element(cac + "Endpoint")!.Element(SmpNamespaces.Bdxr2Basic + "Description")!.Value = new string('x', 300_000);
        });

        // every process gets every endpoint: 200 x 200
        Refused(d =>
        {
            var metadata = d.Descendants(cac + "ProcessMetadata").First();
            var process = metadata.Element(cac + "Process")!;
            var endpoint = metadata.Element(cac + "Endpoint")!;
            process.AddAfterSelf(Enumerable.Range(0, 199).Select(_ => new XElement(process)));
            endpoint.AddAfterSelf(Enumerable.Range(0, 199).Select(_ => new XElement(endpoint)));
        });
        Refused(d => d.Descendants(cac + "Endpoint").First().Add(new XElement(d.Descendants(cac + "Certificate").First())));
        Refused(d =>
        {
            d.Descendants(cac + "ProcessMetadata").Remove();
            d.Root!.Add(Redirect(), Redirect());
        });

        // the extensions of a process are where this server writes them
        var extended = new XDocument(document);
        var metadata = extended.Descendants(cac + "ProcessMetadata").First();
        metadata.Elements(ext + "SMPExtensions").Remove();
        metadata.AddFirst(new XElement(ext + "SMPExtensions", new XElement(ext + "SMPExtension", new XElement(ext + "ExtensionReason", "of-the-process"), new XElement(ext + "ExtensionContent", new XElement(XName.Get("any", "urn:example"))))));
        StringAssert.Contains(SmpXmlReader.ReadServiceMetadata(SmpRestType.Bdxr2, extended).Processes[0].Extension, "of-the-process");
        var both = new XElement(metadata.Element(ext + "SMPExtensions")!);
        both.Descendants(ext + "ExtensionReason").Single().Value = "second";
        metadata.Element(cac + "Process")!.AddFirst(both);
        var merged = SmpXmlReader.ReadServiceMetadata(SmpRestType.Bdxr2, extended).Processes[0].Extension;
        StringAssert.Contains(merged, "of-the-process");
        StringAssert.Contains(merged, "second");
    }

    [TestMethod]
    public void Bdxr2_DatesKeepTheirDay()
    {
        var cbc = SmpNamespaces.Bdxr2Basic;
        var document = new XDocument(SmpXmlWriter.ServiceMetadata(SmpRestType.Bdxr2, CreateParticipant(), Invoice)!);
        var endpoint = document.Descendants(SmpNamespaces.Bdxr2Aggregate + "Endpoint").First();
        endpoint.Elements(cbc + "ActivationDate").Remove();
        endpoint.Elements(cbc + "ExpirationDate").Remove();
        endpoint.Element(cbc + "AddressURI")!.AddAfterSelf(
            new XElement(cbc + "ActivationDate", "2025-01-02+02:00"),
            new XElement(cbc + "ExpirationDate", "2025-03-04-05:00"));
        var read = SmpXmlReader.ReadServiceMetadata(SmpRestType.Bdxr2, document).Processes[0].Endpoints[0];
        Assert.AreEqual(new DateTimeOffset(2025, 1, 2, 0, 0, 0, TimeSpan.Zero), read.ServiceActivation);
        Assert.AreEqual(new DateTimeOffset(2025, 3, 4, 0, 0, 0, TimeSpan.Zero), read.ServiceExpiration);
    }

    [TestMethod]
    public void CompleteServiceGroup_NotInBdxr2()
        => Assert.ThrowsExactly<NotSupportedException>(() => SmpXmlWriter.CompleteServiceGroup(SmpRestType.Bdxr2, CreateParticipant(), _ => "x"));

    [TestMethod]
    public void BusinessCard_IsValid()
    {
        var participant = CreateParticipant();
        Validate(SmpXmlWriter.BusinessCard(participant.ParticipantId, participant.BusinessCard!));
    }

    [TestMethod]
    [DataRow(SmpRestType.Peppol)]
    [DataRow(SmpRestType.Bdxr1)]
    public void ServiceGroupReferenceList_IsValid(SmpRestType type)
        => Validate(SmpXmlWriter.ServiceGroupReferenceList(type, ["https://smp.example.org/a", "https://smp.example.org/b"]));

    [TestMethod]
    public void Signature_OfEcKeyVerifies()
    {
        var document = SmpXmlWriter.ServiceMetadata(SmpRestType.Bdxr2, CreateParticipant(), Invoice)!;
        var signer = new SmpXmlSigner(TestKeys.Ec);
        Assert.AreEqual(SmpXmlSigner.EcdsaSha256Url, signer.SignatureMethod);
        var bytes = signer.SignToBytes(document, SmpRestType.Bdxr2);
        Assert.IsTrue(SmpXmlSigner.Verify(bytes, out _));
        Assert.Contains(SmpXmlSigner.C14N11Url, System.Text.Encoding.UTF8.GetString(bytes));
    }

    [TestMethod]
    public void Signature_OfChangedDocumentFails()
    {
        var document = SmpXmlWriter.ServiceMetadata(SmpRestType.Peppol, CreateParticipant(), Invoice)!;
        var text = System.Text.Encoding.UTF8.GetString(new SmpXmlSigner(TestKeys.Rsa).SignToBytes(document, SmpRestType.Peppol));
        var changed = text.Replace("https://ap.example.org/as4", "https://evil.example.org/as4", StringComparison.Ordinal);
        Assert.IsFalse(SmpXmlSigner.Verify(System.Text.Encoding.UTF8.GetBytes(changed), out _));
    }

    [TestMethod]
    public void Signature_KeyInfoHasRfc2253SubjectName()
    {
        var signer = new SmpXmlSigner(TestKeys.Rsa);
        Assert.AreEqual("CN=Xena SMP Test RSA,O=Xena,C=CZ", signer.SubjectName);
    }

    [TestMethod]
    public void Helpers_FormatCertificates()
    {
        var base64 = Convert.ToBase64String(TestKeys.Rsa.RawData);
        var pem = "-----BEGIN CERTIFICATE-----\n" + base64 + "\n-----END CERTIFICATE-----\n";
        Assert.AreEqual(base64, SmpXmlWriter.GetWithoutPemHeader(pem));
        Assert.IsTrue(SmpXmlWriter.GetRfc1421CompliantString(base64)!.Split('\n').All(l => l.Length <= 64));
        CollectionAssert.AreEqual(TestKeys.Rsa.RawData, SmpXmlWriter.DecodeCertificateBytes(pem));
    }

    internal static void Validate(XDocument document)
    {
        var errors = new List<string>();
        document.Validate(Schemas.Value, (_, e) => errors.Add(e.Severity + ": " + e.Message), addSchemaInfo: true);
        Assert.IsEmpty(errors, string.Join(Environment.NewLine, errors) + Environment.NewLine + document);

        // an element of no known schema is only a warning: make sure the document was really validated
        Assert.AreEqual(XmlSchemaValidity.Valid, document.Root!.GetSchemaInfo()?.Validity, document.Root!.Name.ToString());
    }
}
