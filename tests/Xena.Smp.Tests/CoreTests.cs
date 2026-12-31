using Xena.Smp.Domain;
using Xena.Smp.Extensions;
using Xena.Smp.Paging;

namespace Xena.Smp.Tests;

[TestClass]
public sealed class CoreTests
{
    [TestMethod]
    public void CustomProperty_OldValueThatXmlCanNotHoldIsCleaned()
    {
        var list = SgCustomPropertyList.FromDatabaseString("""[{"type":"public","name":"a","value":"x\u0001y"}]""");
        Assert.AreEqual("x\uFFFDy", list!.Single().Value);
        Assert.ThrowsExactly<ArgumentException>(() => SgCustomProperty.CreatePublic("a", "x\u0001y"));
    }

    [TestMethod]
    public void Extension_KeepsItsWhiteSpace()
    {
        const string xml = "<a><b> </b>\n<c />x&#xD;y</a>";
        var json = SmpExtensionList.Of(xml).ToJsonString();
        Assert.AreEqual(xml, SmpExtensionList.Of(json).FirstExtensionXml);
    }

    [TestMethod]
    public void Json_NamingAMemberTwice_IsInvalid()
    {
        Assert.IsTrue(SmpExtensionList.Of("""[{"ID":"a","ID":"b"}]""").IsEmpty);
        Assert.IsNull(SgCustomPropertyList.FromDatabaseString("""[{"type":"public","type":"public","name":"a","value":"b"}]"""));
    }

    [TestMethod]
    public void CustomPropertyName_WithALineBreak_IsInvalid() => Assert.IsFalse(SgCustomProperty.IsValidName("a\n"));

    [TestMethod]
    public void Paging_FarAway_DoesNotOverflow()
    {
        Assert.AreEqual(int.MaxValue, PagingSpec.OfPage(int.MaxValue, 25).Skip);
        Assert.AreEqual(0, PagingSpec.OfPage(-1, 25).Skip);
        Assert.AreEqual(50, PagingSpec.OfPage(2, 25).Skip);
    }
}
