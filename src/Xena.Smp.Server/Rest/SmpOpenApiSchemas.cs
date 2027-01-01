// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Text.Json.Nodes;
using System.Xml.Linq;
using System.Xml.Schema;
using Xena.Smp.Publishing;

namespace Xena.Smp.Server.Rest;

/// <summary>The component schemas of the OpenAPI document: of the XML documents made from their XML schemas, and of the plain objects.</summary>
internal sealed class SmpOpenApiSchemas
{
    private readonly Dictionary<XmlSchemaType, string> _names = [];

    /// <summary>The schemas by name, in the order of their first use.</summary>
    public JsonObject Components { get; } = [];

    /// <summary>A reference to the schema of an XML document.</summary>
    public JsonObject Document(XName name) => WithXml(Reference(SmpXmlJson.GetSchemaType(name), name.LocalName), name, false);

    /// <summary>A reference to the schema of a plain object, whose XML has the root element.</summary>
    public JsonObject Object(string component, string? root)
    {
        if (!Components.ContainsKey(component))
        {
            Components[component] = CreateObject(component);
        }

        var reference = new JsonObject { ["$ref"] = "#/components/schemas/" + component };
        if (root is not null)
        {
            reference["xml"] = new JsonObject { ["name"] = root };
        }

        return reference;
    }

    /// <summary>A schema of properties: <c>name</c>, <c>name!</c> when it is required.</summary>
    private static JsonObject Properties(params ReadOnlySpan<(string Name, JsonObject Schema)> properties)
    {
        var all = new JsonObject();
        var required = new JsonArray();
        foreach (var (name, schema) in properties)
        {
            all[name.TrimEnd('!')] = schema;
            if (name[^1] == '!')
            {
                required.Add(name[..^1]);
            }
        }

        var result = new JsonObject { ["type"] = "object" };
        if (required.Count > 0)
        {
            result["required"] = required;
        }

        result["properties"] = all;
        return result;
    }

    private static JsonObject Text(string? description = null, string? format = null)
    {
        var result = new JsonObject { ["type"] = "string" };
        if (format is not null)
        {
            result["format"] = format;
        }

        if (description is not null)
        {
            result["description"] = description;
        }

        return result;
    }

    private static JsonObject Number() => new() { ["type"] = "integer", ["format"] = "int64" };

    private static JsonObject Boolean() => new() { ["type"] = "boolean" };

    private static JsonObject List(JsonObject items) => new() { ["type"] = "array", ["items"] = items };

    private static JsonObject Date(string description)
    {
        var result = Text(description + " An empty text or null removes it; left out it stays.");
        result["type"] = new JsonArray("string", "null");
        return result;
    }

    private static JsonObject Free(string description) => new() { ["type"] = "object", ["description"] = description, ["additionalProperties"] = true };

    private static JsonObject CreateObject(string component)
    {
        const string OnlyGroup = "Only the endpoints of this service group; left out those of all.";
        return component switch
        {
            "Error" => Properties(("status!", Number()), ("message!", Text("What is wrong."))),
            "BulkChangeUrl" => Properties(("oldURL!", Text()), ("newURL!", Text()), ("serviceGroupID", Text(OnlyGroup))),
            "BulkChangeServiceValidity" => Properties(
                ("documentTypeID!", Text("The endpoints of this document type.")),
                ("serviceGroupID", Text(OnlyGroup)),
                ("serviceActivationDate", Date("The first day of the validity, yyyy-MM-dd.")),
                ("serviceExpirationDate", Date("The end of the validity, yyyy-MM-dd."))),
            "BulkChangeCertificate" => Properties(("oldCertificate!", Text("PEM or the Base64 of the DER.")), ("newCertificate!", Text("PEM or the Base64 of the DER."))),
            "BulkChangeResult" => Properties(("status!", Text("accepted: it runs in the background; completed: it is done.")), ("endpointsChanged", Number())),
            "ImportReport" => Properties(
                ("version!", Text()),
                ("importStartDateTime!", Text()),
                ("settings!", Properties(("overwriteExisting!", Boolean()), ("dryRun!", Boolean()), ("defaultOwnerID!", Text()), ("defaultOwnerLoginName!", Text()))),
                ("actions!", List(Properties(("datetime!", Text()), ("level!", Text("info, warning or error")), ("participantID", Text()), ("message!", Text())))),
                ("summary!", Properties(
                    ("durationMillis!", Number()),
                    ("errorlevels!", List(Properties(("id!", Text()), ("count!", Number())))),
                    ("actions!", List(Properties(("id!", Text()), ("success!", Number()), ("error!", Number()))))))),
            "RemoteServiceGroup" => Properties(
                ("smptype", Text("peppol, bdxr1 or bdxr2")),
                ("participantID", Text()),
                ("urls", List(Properties(("href!", Text()), ("documentTypeID", Text()), ("error", Text("Why the link does not follow the rules."))))),
                ("businessCard", Free("The business card, when it was asked for and there is one.")),
                ("queryDateTime!", Text()),
                ("queryDurationMillis!", Number())),
            "RemoteServiceMetadata" => Properties(
                ("smptype!", Text("peppol, bdxr1 or bdxr2")),
                ("participantID!", Text()),
                ("documentTypeID!", Text()),
                ("serviceinfo", Free("The processes with their endpoints (Peppol and OASIS BDXR SMP 1).")),
                ("redirect", Free("The redirect (Peppol and OASIS BDXR SMP 1).")),
                ("processMetadata", List(Free("Processes with their endpoints or redirect (OASIS BDXR SMP 2)."))),
                ("signatureCertificateDetails", Free("The certificate of the signature, when it was verified.")),
                ("queryDateTime!", Text()),
                ("queryDurationMillis!", Number())),
            "RemoteBusinessCard" => Properties(
                ("participant!", Properties(("scheme", Text()), ("value", Text()))),
                ("entity!", List(Free("A business entity: name, countrycode, geoinfo, id, website, contact, additionalinfo, regdate."))),
                ("queryDateTime!", Text()),
                ("queryDurationMillis!", Number())),
            "Status" => Free("Versions, configuration, settings and the signing certificate, each under a name such as version.smp. Only status.enabled = false when the status is switched off."),
            "Ready" => Properties(("ready!", Boolean())),
            _ => throw new ArgumentOutOfRangeException(nameof(component), component, null),
        };
    }

    private static JsonObject WithXml(JsonObject schema, XName name, bool isAttribute)
    {
        var xml = new JsonObject { ["name"] = name.LocalName };
        if (name.NamespaceName.Length > 0)
        {
            xml["namespace"] = name.NamespaceName;
        }

        if (isAttribute)
        {
            xml["attribute"] = true;
        }

        schema["xml"] = xml;
        return schema;
    }

    private JsonObject Reference(XmlSchemaType type, string elementName)
    {
        if (!_names.TryGetValue(type, out var component))
        {
            var name = type.QualifiedName.Name.Length > 0 ? type.QualifiedName.Name : elementName;
            name = string.Concat(name[0].ToString().ToUpperInvariant(), name.EndsWith("Type", StringComparison.Ordinal) ? name.AsSpan(1, name.Length - 5) : name.AsSpan(1));
            component = name;
            for (var i = 2; Components.ContainsKey(component); i++)
            {
                component = name + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            _names[type] = component;
            var schema = new JsonObject { ["type"] = "object" };
            Components[component] = schema;
            var properties = new JsonObject();
            var required = new JsonArray();
            foreach (var property in SmpXmlJson.GetProperties(type))
            {
                properties[property.JsonName] = CreateProperty(property);
                if (property.IsRequired)
                {
                    required.Add(property.JsonName);
                }
            }

            if (required.Count > 0)
            {
                schema["required"] = required;
            }

            schema["properties"] = properties;
            schema["additionalProperties"] = false;
        }

        return new JsonObject { ["$ref"] = "#/components/schemas/" + component };
    }

    private JsonObject CreateProperty(SmpJsonProperty property)
    {
        var schema = property.Kind switch
        {
            SmpJsonKind.Object => Reference(property.Type!, property.JsonName),
            SmpJsonKind.Boolean => Boolean(),
            SmpJsonKind.Number => Number(),
            _ => Text(),
        };
        if ((property.Type as XmlSchemaSimpleType)?.Content is XmlSchemaSimpleTypeRestriction restriction
            && restriction.Facets.OfType<XmlSchemaEnumerationFacet>().Select(f => (JsonNode?)f.Value).ToArray() is { Length: > 0 } values)
        {
            schema["enum"] = new JsonArray(values);
        }

        // not "date" for xs:date: that may have a time zone
        var format = property.Type?.Datatype?.TypeCode switch
        {
            XmlTypeCode.DateTime => "date-time",
            XmlTypeCode.AnyUri => "uri-reference",
            _ => null,
        };
        if (format is not null && property.Kind == SmpJsonKind.Text)
        {
            schema["format"] = format;
        }

        if (property.XmlName is not null)
        {
            WithXml(schema, property.XmlName, property.IsAttribute);
        }

        var description = property switch
        {
            { Kind: SmpJsonKind.Xml } => "XML of any kind, as a text with one element. In XML it is the element itself.",
            { IsText: true } => "The text of the element.",
            _ => property.Documentation,
        };
        var result = property.IsList ? List(schema) : schema;
        if (description is not null)
        {
            result["description"] = description;
        }

        return result;
    }
}
