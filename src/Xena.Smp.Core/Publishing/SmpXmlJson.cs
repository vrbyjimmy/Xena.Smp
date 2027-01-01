// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;

namespace Xena.Smp.Publishing;

/// <summary>What the value of a property is in JSON.</summary>
public enum SmpJsonKind
{
    /// <summary>A text.</summary>
    Text,

    /// <summary>A whole number.</summary>
    Number,

    /// <summary><c>true</c> or <c>false</c>.</summary>
    Boolean,

    /// <summary>XML of any kind, as a text.</summary>
    Xml,

    /// <summary>An object with properties of its own.</summary>
    Object,
}

/// <summary>A property of an XML element in JSON.</summary>
/// <param name="JsonName">Its name in JSON.</param>
/// <param name="XmlName">The attribute or the element; <c>null</c> for the text of the element and for XML of any kind.</param>
/// <param name="IsAttribute">Whether it is an attribute.</param>
/// <param name="IsList">Whether it is an array.</param>
/// <param name="IsRequired">Whether it is always there.</param>
/// <param name="Kind">What its value is.</param>
/// <param name="Type">The type of its value.</param>
/// <param name="Documentation">What the schema says about it, or <c>null</c>.</param>
public sealed record SmpJsonProperty(string JsonName, XName? XmlName, bool IsAttribute, bool IsList, bool IsRequired, SmpJsonKind Kind, XmlSchemaType? Type, string? Documentation)
{
    /// <summary>Whether it is the text of the element itself.</summary>
    public bool IsText => XmlName is null && Kind != SmpJsonKind.Xml;
}

/// <summary>
/// The JSON of the XML documents, by their schemas: an element is an object with its attributes and elements under
/// their own names; what may repeat is always an array; the text of an element that can have attributes is
/// <c>value</c>; XML of any kind (the extensions) is a text below <c>any</c>. Signatures have no JSON.
/// </summary>
public static class SmpXmlJson
{
    private const string TextName = "value";
    private const string AnyName = "any";
    private static readonly ConcurrentDictionary<XmlSchemaType, IReadOnlyList<SmpJsonProperty>> Shapes = new();

    /// <summary>The type of a document, or of an element that only occurs inside of others (the endpoints of SMP 1).</summary>
    public static XmlSchemaType GetSchemaType(XName name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var set = SmpXmlSchemas.All;
        return (set.GlobalElements[new XmlQualifiedName(name.LocalName, name.NamespaceName)] as XmlSchemaElement)?.ElementSchemaType
            ?? set.GlobalTypes[new XmlQualifiedName(name.LocalName + "Type", name.NamespaceName)] as XmlSchemaType
            ?? throw new ArgumentException($"There is no schema of '{name}'", nameof(name));
    }

    /// <summary>The properties of a type in the order of its XML; none when its value is no object.</summary>
    public static IReadOnlyList<SmpJsonProperty> GetProperties(XmlSchemaType type) => Shapes.GetOrAdd(type, CreateProperties);

    /// <summary>The JSON of a document.</summary>
    public static JsonObject ToJson(XElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return ToJson(element, GetSchemaType(element.Name));
    }

    /// <summary>The XML document of JSON. It has the right names and order; whether it is valid is for its reader to check.</summary>
    /// <param name="root">The name of the document.</param>
    /// <param name="json">The JSON.</param>
    /// <exception cref="SmpBadRequestException">A property is unknown or has no value of its kind.</exception>
    public static XDocument ToXml(XName root, JsonObject json)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            var element = new XElement(root);
            Fill(element, json, GetSchemaType(root), root.LocalName);

            // read again: with the limits that every payload has
            return SmpXmlReader.Parse(SmpXmlWriter.ToBytes(new XDocument(element)));
        }
        catch (Exception ex) when (ex is ArgumentException or XmlException)
        {
            throw new SmpBadRequestException("The provided JSON has a character that XML can not hold", ex);
        }
    }

    /// <summary>The XML of JSON that has no schema: each property is an element, an array the element repeated.</summary>
    public static XDocument ToPlainXml(string root, JsonObject json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return new XDocument(new XElement(root, Elements(json)));

        static IEnumerable<XElement> Elements(JsonObject json) => json.SelectMany(p => (p.Value is JsonArray array ? array : (IEnumerable<JsonNode?>)[p.Value])
            .Where(v => v is not null)
            .Select(v => new XElement(XmlConvert.EncodeLocalName(p.Key), v is JsonObject o ? Elements(o) : GetText(v!))));
    }

    /// <summary>JSON of XML without a schema: each element below the root is a text. An empty one is an empty text.</summary>
    /// <exception cref="SmpBadRequestException">It is another document, an element repeats or has elements.</exception>
    public static JsonObject ToPlainJson(string root, XDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Root is not { } element || element.Name != root)
        {
            throw new SmpBadRequestException($"The provided payload is not an '{root}' element");
        }

        var json = new JsonObject();
        foreach (var child in element.Elements())
        {
            if (child.HasElements || child.Name.NamespaceName.Length > 0 || !json.TryAdd(child.Name.LocalName, child.Value))
            {
                throw new SmpBadRequestException($"The element '{child.Name}' of the provided payload repeats, has a namespace or has elements");
            }
        }

        return json;
    }

    private static JsonObject ToJson(XElement element, XmlSchemaType type)
    {
        var json = new JsonObject();
        var properties = GetProperties(type);
        foreach (var property in properties)
        {
            if (property.IsText)
            {
                json[property.JsonName] = ToValue(element.Value, property.Kind);
            }
            else if (property.IsAttribute)
            {
                if (element.Attribute(property.XmlName!) is { } attribute)
                {
                    json[property.JsonName] = ToValue(attribute.Value, property.Kind);
                }
            }
            else
            {
                var values = property.Kind == SmpJsonKind.Xml
                    ? element.Elements().Where(e => !properties.Any(p => p.XmlName == e.Name)).Select(e => (JsonNode?)ToText(e))
                    : element.Elements(property.XmlName!).Select(e => property.Kind == SmpJsonKind.Object ? ToJson(e, property.Type!) : ToValue(e.Value, property.Kind));
                if (!property.IsList)
                {
                    if (values.FirstOrDefault() is { } value)
                    {
                        json[property.JsonName] = value;
                    }
                }
                else
                {
                    // nothing in it is told only where the list is all there is
                    var array = new JsonArray([.. values]);
                    if (array.Count > 0 || properties.All(p => p == property || p.IsAttribute))
                    {
                        json[property.JsonName] = array;
                    }
                }
            }
        }

        return json;
    }

    private static JsonNode ToValue(string text, SmpJsonKind kind) => kind switch
    {
        SmpJsonKind.Boolean => XmlConvert.ToBoolean(text.Trim()),
        SmpJsonKind.Number => long.Parse(text.Trim(), CultureInfo.InvariantCulture),
        _ => text,
    };

    private static void Fill(XElement element, JsonObject json, XmlSchemaType type, string path)
    {
        var properties = GetProperties(type);
        if (json.Select(p => p.Key).FirstOrDefault(k => !properties.Any(p => p.JsonName == k)) is { } unknown)
        {
            throw new SmpBadRequestException($"The provided JSON has an unknown property '{path}.{unknown}'. Known are: {string.Join(", ", properties.Select(p => p.JsonName))}");
        }

        foreach (var property in properties)
        {
            // null is the same as left out
            if (json[property.JsonName] is not { } node)
            {
                continue;
            }

            var itsPath = path + "." + property.JsonName;
            if (node is JsonArray && !property.IsList)
            {
                throw new SmpBadRequestException($"The property '{itsPath}' of the provided JSON must not be an array");
            }

            foreach (var value in node is JsonArray array ? array : (IEnumerable<JsonNode?>)[node])
            {
                if (property.Kind == SmpJsonKind.Object)
                {
                    var child = new XElement(property.XmlName!);
                    var content = value as JsonObject
                        ?? (value is JsonValue && GetProperties(property.Type!).FirstOrDefault(p => p.IsText) is { } text
                            ? new JsonObject { [text.JsonName] = value.DeepClone() }
                            : throw new SmpBadRequestException($"The property '{itsPath}' of the provided JSON must be an object"));
                    Fill(child, content, property.Type!, itsPath);
                    element.Add(child);
                    continue;
                }

                var itsText = value is JsonValue ? GetText(value) : throw new SmpBadRequestException($"The property '{itsPath}' of the provided JSON must be a simple value");
                element.Add(property switch
                {
                    { Kind: SmpJsonKind.Xml } => SmpXmlReader.Parse(Encoding.UTF8.GetBytes(itsText)).Root,
                    { IsText: true } => new XText(itsText),
                    { IsAttribute: true } => new XAttribute(property.XmlName!, itsText),
                    _ => new XElement(property.XmlName!, itsText),
                });
            }
        }
    }

    private static string ToText(XElement element)
    {
        var text = new StringBuilder();

        // a carriage return stays one, as in the XML
        using (var writer = XmlWriter.Create(text, new XmlWriterSettings { OmitXmlDeclaration = true, NewLineHandling = NewLineHandling.Entitize }))
        {
            element.Save(writer);
        }

        return text.ToString();
    }

    private static string GetText(JsonNode value) => value is JsonValue v && v.TryGetValue<string>(out var text) ? text : value.ToJsonString();

    private static IReadOnlyList<SmpJsonProperty> CreateProperties(XmlSchemaType type)
    {
        if (type is not XmlSchemaComplexType complex || IsPlain(complex))
        {
            return [];
        }

        var result = new List<SmpJsonProperty>();
        foreach (var attribute in complex.AttributeUses.Values.Cast<XmlSchemaAttribute>().OrderBy(a => a.LineNumber))
        {
            var name = attribute.QualifiedName;
            result.Add(new(name.Name, XName.Get(name.Name, name.Namespace), true, false, attribute.Use == XmlSchemaUse.Required, GetKind(attribute.AttributeSchemaType!), attribute.AttributeSchemaType, GetDocumentation(attribute)));
        }

        if (complex.ContentType == XmlSchemaContentType.TextOnly)
        {
            // an empty string is left out
            var kind = GetKind(complex);
            result.Add(new(TextName, null, false, false, kind != SmpJsonKind.Text, kind, complex, null));
        }
        else
        {
            AddParticle(result, complex.ContentTypeParticle, true, false);
        }

        return result.Select(p => p.JsonName).Distinct(StringComparer.Ordinal).Count() == result.Count
            ? result
            : throw new InvalidOperationException($"Two parts of the type '{type.QualifiedName}' have one name in JSON");
    }

    private static void AddParticle(List<SmpJsonProperty> result, XmlSchemaParticle particle, bool isRequired, bool isList)
    {
        var required = isRequired && particle.MinOccurs > 0;
        var list = isList || particle.MaxOccurs > 1;
        switch (particle)
        {
            case XmlSchemaGroupBase group:
                foreach (var item in group.Items.OfType<XmlSchemaParticle>())
                {
                    AddParticle(result, item, required && group is not XmlSchemaChoice, list);
                }

                break;
            case XmlSchemaAny any:
                result.Add(new(AnyName, null, false, list, required, SmpJsonKind.Xml, null, GetDocumentation(any)));
                break;
            case XmlSchemaElement element when element.QualifiedName.Namespace != SmpNamespaces.Ds.NamespaceName:
                var itsType = element.ElementSchemaType!;
                result.Add(new(
                    element.QualifiedName.Name,
                    XName.Get(element.QualifiedName.Name, element.QualifiedName.Namespace),
                    false,
                    list,
                    required,
                    itsType is XmlSchemaComplexType complex && !IsPlain(complex) ? SmpJsonKind.Object : GetKind(itsType),
                    itsType,
                    GetDocumentation(element)));
                break;
        }
    }

    // a text whose attributes, if any, no schema names
    private static bool IsPlain(XmlSchemaComplexType type) => type.ContentType == XmlSchemaContentType.TextOnly && type.AttributeUses.Count == 0;

    private static SmpJsonKind GetKind(XmlSchemaType type) => type.Datatype?.TypeCode switch
    {
        XmlTypeCode.Boolean => SmpJsonKind.Boolean,
        XmlTypeCode.Int or XmlTypeCode.Integer or XmlTypeCode.Long or XmlTypeCode.NonNegativeInteger => SmpJsonKind.Number,
        _ => SmpJsonKind.Text,
    };

    private static string? GetDocumentation(XmlSchemaAnnotated annotated)
    {
        var text = string.Join(' ', (annotated.Annotation?.Items.OfType<XmlSchemaDocumentation>() ?? []).SelectMany(d => d.Markup ?? []).OfType<XmlNode>().Where(n => n is XmlText).Select(n => n.Value));
        text = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Length == 0 ? null : text;
    }
}
