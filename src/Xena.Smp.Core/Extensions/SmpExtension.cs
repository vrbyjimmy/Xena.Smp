// Xena.Smp - .NET port of phoss-SMP. Copyright 2026-2027 Jakub Vrbata.
// Ports SMPExtension and SMPExtensionList of peppol-commons (https://github.com/phax/peppol-commons),
// Copyright Philip Helger. Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Text.Json.Nodes;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Xena.Smp.Extensions;

/// <summary>
/// One SMP extension: the generic shape of the OASIS BDXR SMP 1 and 2 extensions. Peppol SMP 1 uses only <see cref="Any"/>.
/// </summary>
public sealed class SmpExtension : IEquatable<SmpExtension>
{
    /// <summary>JSON member names, as written by phoss-SMP.</summary>
    public const string JsonId = "ID", JsonName = "Name", JsonAgencyId = "AgencyID", JsonAgencyName = "AgencyName",
        JsonAgencyUri = "AgencyURI", JsonVersionId = "VersionID", JsonUri = "URI", JsonReasonCode = "ReasonCode",
        JsonReason = "Reason", JsonAny = "Any";

    /// <summary>Extension ID.</summary>
    public string? ExtensionId { get; set; }

    /// <summary>Extension name.</summary>
    public string? ExtensionName { get; set; }

    /// <summary>Extension agency ID.</summary>
    public string? ExtensionAgencyId { get; set; }

    /// <summary>Extension agency name.</summary>
    public string? ExtensionAgencyName { get; set; }

    /// <summary>Extension agency URI.</summary>
    public string? ExtensionAgencyUri { get; set; }

    /// <summary>Extension version ID.</summary>
    public string? ExtensionVersionId { get; set; }

    /// <summary>Extension URI.</summary>
    public string? ExtensionUri { get; set; }

    /// <summary>Extension reason code.</summary>
    public string? ExtensionReasonCode { get; set; }

    /// <summary>Extension reason.</summary>
    public string? ExtensionReason { get; set; }

    /// <summary>The XML content of the extension.</summary>
    public XElement? Any { get; set; }

    /// <summary>The XML of <see cref="Any"/> without indentation, or <c>null</c>.</summary>
    public string? AnyAsString
    {
        get
        {
            if (Any is null)
            {
                return null;
            }

            // XElement.ToString would turn a carriage return into a line feed
            var text = new StringBuilder();
            using (var writer = XmlWriter.Create(text, WriterSettings))
            {
                Any.WriteTo(writer);
            }

            return text.ToString();
        }
    }

    private static readonly XmlWriterSettings WriterSettings = new()
    {
        OmitXmlDeclaration = true,
        NewLineHandling = NewLineHandling.Entitize,
        NamespaceHandling = NamespaceHandling.OmitDuplicates,
    };

    /// <summary>The JSON object of this extension, or <c>null</c> when no property is set.</summary>
    public JsonObject? ToJson()
    {
        var ret = new JsonObject();
        void Add(string name, string? value)
        {
            if (value is not null)
            {
                ret[name] = value;
            }
        }

        Add(JsonId, ExtensionId);
        Add(JsonName, ExtensionName);
        Add(JsonAgencyId, ExtensionAgencyId);
        Add(JsonAgencyName, ExtensionAgencyName);
        Add(JsonAgencyUri, ExtensionAgencyUri);
        Add(JsonVersionId, ExtensionVersionId);
        Add(JsonUri, ExtensionUri);
        Add(JsonReasonCode, ExtensionReasonCode);
        Add(JsonReason, ExtensionReason);
        Add(JsonAny, AnyAsString);
        return ret.Count == 0 ? null : ret;
    }

    /// <summary>Reads an extension of its JSON object; <c>null</c> for an empty object.</summary>
    public static SmpExtension? OfJson(JsonObject? obj)
    {
        if (obj is null || obj.Count == 0)
        {
            return null;
        }

        var ext = new SmpExtension
        {
            ExtensionId = SmpJson.GetString(obj, JsonId),
            ExtensionName = SmpJson.GetString(obj, JsonName),
            ExtensionAgencyId = SmpJson.GetString(obj, JsonAgencyId),
            ExtensionAgencyName = SmpJson.GetString(obj, JsonAgencyName),
            ExtensionAgencyUri = SmpJson.GetString(obj, JsonAgencyUri),
            ExtensionVersionId = SmpJson.GetString(obj, JsonVersionId),
            ExtensionUri = SmpJson.GetString(obj, JsonUri),
            ExtensionReasonCode = SmpJson.GetString(obj, JsonReasonCode),
            ExtensionReason = SmpJson.GetString(obj, JsonReason),
        };
        var any = SmpJson.GetString(obj, JsonAny);
        if (!string.IsNullOrEmpty(any))
        {
            ext.Any = TryParseElement(any);
        }

        return ext;
    }

    /// <summary>An extension holding only the given XML, or <c>null</c> if it is no XML element.</summary>
    public static SmpExtension? OfXml(string? xml)
    {
        var element = TryParseElement(xml);
        return element is null ? null : new SmpExtension { Any = element };
    }

    /// <summary>Parses the root element of an XML text, <c>null</c> when it is not well-formed.</summary>
    public static XElement? TryParseElement(string? xml)
    {
        if (string.IsNullOrWhiteSpace(xml))
        {
            return null;
        }

        try
        {
            return XDocument.Parse(xml, LoadOptions.PreserveWhitespace).Root;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <inheritdoc/>
    public bool Equals(SmpExtension? other)
        => other is not null &&
           ExtensionId == other.ExtensionId &&
           ExtensionName == other.ExtensionName &&
           ExtensionAgencyId == other.ExtensionAgencyId &&
           ExtensionAgencyName == other.ExtensionAgencyName &&
           ExtensionAgencyUri == other.ExtensionAgencyUri &&
           ExtensionVersionId == other.ExtensionVersionId &&
           ExtensionUri == other.ExtensionUri &&
           ExtensionReasonCode == other.ExtensionReasonCode &&
           ExtensionReason == other.ExtensionReason &&
           (Any is null ? other.Any is null : other.Any is not null && XNode.DeepEquals(Any, other.Any));

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as SmpExtension);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(ExtensionId, ExtensionName, ExtensionVersionId, ExtensionUri, AnyAsString);
}

/// <summary>
/// The extensions of an SMP object. Stored as a JSON array; an XML text (older phoss-SMP data) is read as one extension.
/// </summary>
public sealed class SmpExtensionList : IEquatable<SmpExtensionList>
{
    /// <summary>The deepest nesting of the XML of the extensions; 0 without any.</summary>
    public int Depth => Extensions.Max(e => e.Any is null ? (int?)null : GetDepth(e.Any)) ?? 0;

    /// <summary>The extensions, in order.</summary>
    public List<SmpExtension> Extensions { get; } = [];

    /// <summary>Whether there is no extension.</summary>
    public bool IsEmpty => Extensions.Count == 0;

    /// <summary>The JSON array of all extensions, or <c>null</c> when empty.</summary>
    public JsonArray? ToJson()
    {
        if (IsEmpty)
        {
            return null;
        }

        var ret = new JsonArray();
        foreach (var ext in Extensions)
        {
            if (ext.ToJson() is { } json)
            {
                ret.Add(json);
            }
        }

        return ret.Count == 0 ? null : ret;
    }

    /// <summary>The compact JSON text of all extensions, or <c>null</c> when empty (the form stored in the database).</summary>
    public string? ToJsonString() => ToJson() is { } json ? SmpJson.Write(json) : null;

    /// <summary>The XML of the first extension, or <c>null</c>.</summary>
    public string? FirstExtensionXml => IsEmpty ? null : Extensions[0].AnyAsString;

    /// <summary>
    /// Replaces all extensions with the parsed content of the text: XML (starting with <c>&lt;</c>) is one extension,
    /// anything else is read as a JSON array of extension objects. Returns whether anything changed.
    /// </summary>
    public bool SetExtensionAsString(string? extension)
    {
        List<SmpExtension>? parsed = null;
        if (!string.IsNullOrWhiteSpace(extension))
        {
            if (extension.TrimStart()[0] == '<')
            {
                if (SmpExtension.OfXml(extension) is { } ext)
                {
                    parsed = [ext];
                }
            }
            else if (SmpJson.TryParse(extension) is JsonArray array)
            {
                var list = array.OfType<JsonObject>().Select(SmpExtension.OfJson).OfType<SmpExtension>().ToList();
                if (list.Count > 0)
                {
                    parsed = list;
                }
            }
        }

        parsed ??= [];
        if (Extensions.SequenceEqual(parsed))
        {
            return false;
        }

        Extensions.Clear();
        Extensions.AddRange(parsed);
        return true;
    }

    /// <summary>
    /// Whether nothing of the text is lost by <see cref="Of"/>: it is empty, an XML element or a JSON array of extensions
    /// whose XML is well-formed and whose texts XML can hold.
    /// </summary>
    public static bool IsReadable(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
        {
            return true;
        }

        return extension.TrimStart()[0] == '<'
            ? SmpExtension.TryParseElement(extension) is not null
            : SmpJson.TryParse(extension) is JsonArray array && array.All(n => n is JsonObject { Count: 0 } || (n is JsonObject o && SmpExtension.OfJson(o) is { } e
                && o.All(m => SmpXmlText.IsValid(SmpJson.GetString(o, m.Key) ?? string.Empty))
                && (e.Any is not null || string.IsNullOrWhiteSpace(SmpJson.GetString(o, SmpExtension.JsonAny)))));
    }

    /// <summary>A list of the text (see <see cref="SetExtensionAsString"/>); empty for <c>null</c>.</summary>
    public static SmpExtensionList Of(string? extension)
    {
        var ret = new SmpExtensionList();
        ret.SetExtensionAsString(extension);
        return ret;
    }

    /// <inheritdoc/>
    public bool Equals(SmpExtensionList? other) => other is not null && Extensions.SequenceEqual(other.Extensions);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as SmpExtensionList);

    /// <inheritdoc/>
    public override int GetHashCode() => Extensions.Count == 0 ? 0 : Extensions[0].GetHashCode();

    // not recursive: the XML may be as deep as it likes
    private static int GetDepth(XElement root)
    {
        var deepest = 0;
        var open = new Stack<(XElement Element, int Depth)>([(root, 1)]);
        while (open.TryPop(out var next))
        {
            deepest = Math.Max(deepest, next.Depth);
            foreach (var child in next.Element.Elements())
            {
                open.Push((child, next.Depth + 1));
            }
        }

        return deepest;
    }
}
