using Xena.Smp.Identifiers;

namespace Xena.Smp.Tests;

[TestClass]
public sealed class IdentifierFactoryTests
{
    private static readonly SmpIdentifierFactory Peppol = PeppolIdentifierFactory.Instance;

    [TestMethod]
    [DataRow("iso6523-actorid-upis::9915:test", "iso6523-actorid-upis", "9915:test")]
    [DataRow("iso6523-actorid-upis::9915:TEST", "iso6523-actorid-upis", "9915:test")]
    [DataRow("ISO6523-ActorID-UPIS::0088:ABC", "iso6523-actorid-upis", "0088:abc")]
    public void Peppol_ParseParticipant_NormalizesCase(string uri, string scheme, string value)
        => Assert.AreEqual(new ParticipantIdentifier(scheme, value), Peppol.ParseParticipantIdentifier(uri));

    [TestMethod]
    [DataRow("")]
    [DataRow("9915:test")]
    [DataRow("::9915:test")]
    [DataRow("iso6523-actorid-upis::")]
    [DataRow("iso6523:9915:test")]
    [DataRow("iso6523-actorid-upis::9915:t\u0161")]
    [DataRow("ISO6523-ACTORID-UPIS::x y!")]
    public void Peppol_ParseParticipant_RefusesInvalid(string uri) => Assert.IsNull(Peppol.ParseParticipantIdentifier(uri));

    [TestMethod]
    public void Peppol_Participant_ValueLengthIsLimited()
    {
        Assert.IsNotNull(Peppol.CreateParticipantIdentifier("iso6523-actorid-upis", "9915:" + new string('a', 130)));
        Assert.IsNull(Peppol.CreateParticipantIdentifier("iso6523-actorid-upis", "9915:" + new string('a', 131)));
    }

    [TestMethod]
    public void Peppol_DocumentType_KeepsCase()
    {
        var id = Peppol.ParseDocumentTypeIdentifier("busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017::2.1");
        Assert.IsNotNull(id);
        Assert.AreEqual("busdox-docid-qns", id.Scheme);
        Assert.AreEqual("urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017::2.1", id.Value);
    }

    [TestMethod]
    public void Peppol_DocumentType_RefusesUnknownSchemeFormat()
    {
        Assert.IsNull(Peppol.CreateDocumentTypeIdentifier("no scheme", "x"));
        Assert.IsNull(Peppol.CreateDocumentTypeIdentifier("busdox-docid-qns", string.Empty));
    }

    [TestMethod]
    public void Peppol_Process_RefusesWhitespace()
    {
        Assert.IsNotNull(Peppol.CreateProcessIdentifier("cenbii-procid-ubl", "urn:fdc:peppol.eu:2017:poacc:billing:01:1.0"));
        Assert.IsNull(Peppol.CreateProcessIdentifier("cenbii-procid-ubl", "urn:a b"));
    }

    [TestMethod]
    public void DocumentTypeParts_SplitsPeppolValue()
    {
        var parts = PeppolDocumentTypeIdentifierParts.TryParse("urn:x::Invoice##urn:cen.eu:en16931:2017::2.1");
        Assert.IsNotNull(parts);
        Assert.AreEqual("urn:x::Invoice", parts.SyntaxSpecificId);
        Assert.AreEqual("urn:cen.eu:en16931:2017", parts.CustomizationId);
        Assert.AreEqual("2.1", parts.Version);
        Assert.IsNull(PeppolDocumentTypeIdentifierParts.TryParse("urn:x"));
    }

    [TestMethod]
    public void Simple_TakesAnything()
    {
        var factory = SmpIdentifierFactory.Of(SmpIdentifierType.Simple);
        Assert.AreEqual(new ParticipantIdentifier("any thing", "Value"), factory.ParseParticipantIdentifier("any thing::Value"));
    }

    [TestMethod]
    public void Bdxr_ParticipantSchemeMayBeEmptyAndUpisIsCaseInsensitive()
    {
        foreach (var type in new[] { SmpIdentifierType.Bdxr1, SmpIdentifierType.Bdxr2 })
        {
            var factory = SmpIdentifierFactory.Of(type);
            Assert.AreEqual(new ParticipantIdentifier(string.Empty, "Abc"), factory.ParseParticipantIdentifier("::Abc"), type.ToString());
            Assert.AreEqual(new ParticipantIdentifier("iso6523-actorid-upis", "0088:abc"), factory.ParseParticipantIdentifier("iso6523-actorid-upis::0088:ABC"), type.ToString());
        }
    }

    [TestMethod]
    public void IdentifierTypes_RoundTrip()
    {
        foreach (var type in Enum.GetValues<SmpIdentifierType>())
        {
            Assert.AreEqual(type, SmpIdentifierTypes.FromId(type.GetId()));
            Assert.IsNotNull(SmpIdentifierFactory.Of(type));
        }

        Assert.IsNull(SmpIdentifierTypes.FromId("unknown"));
    }

    [TestMethod]
    [DataRow("iso6523-actorid-upis::9915:test", "iso6523-actorid-upis%3A%3A9915%3Atest")]
    [DataRow("a b/c\u00e9+", "a%20b%2Fc%C3%A9%2B")]
    public void UrlCoder_Encode(string value, string expected) => Assert.AreEqual(expected, SmpUrlCoder.Encode(value));

    [TestMethod]
    public void UrlCoder_DecodePath()
    {
        Assert.AreEqual("a+b/c\u00e9", SmpUrlCoder.DecodePath("a+b%2Fc%C3%A9"));
        Assert.AreEqual("a b", SmpUrlCoder.DecodeQueryComponent("a+b"));
        Assert.IsNull(SmpUrlCoder.DecodePath("bad%2"));
        Assert.IsNull(SmpUrlCoder.DecodePath("bad%C3"));
        Assert.AreEqual("plain", SmpUrlCoder.DecodePath("plain"));
    }
}
