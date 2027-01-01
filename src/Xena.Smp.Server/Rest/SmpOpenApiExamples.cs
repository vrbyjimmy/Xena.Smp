// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Text.Json.Nodes;
using Xena.Smp.Exchange;
using Xena.Smp.Publishing;

namespace Xena.Smp.Server.Rest;

/// <summary>The examples of the OpenAPI document, as JSON.</summary>
internal static class SmpOpenApiExamples
{
    public const string Participant = "iso6523-actorid-upis::9915:test";
    public const string DocumentType = "busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1";
    public const string Process = "cenbii-procid-ubl::urn:fdc:peppol.eu:2017:poacc:billing:01:1.0";
    public const string MigrationKey = "aB3$dE5#gH7(kL9)mN1@";

    /// <summary>Only the start of a certificate.</summary>
    public const string Certificate = "MIIFwzCCA6ugAwIBAgIQ";

    private const string TransportProfile = "peppol-transport-as4-v2_0";
    private const string EndpointUrl = "https://ap.example.org/as4";
    private const string Contact = "https://example.org/contact";

    public static readonly string ServiceGroupUrl = "https://smp.example.org/" + Uri.EscapeDataString(Participant);

    public static JsonObject ServiceGroup(SmpRestType type, bool withLinks)
    {
        if (type == SmpRestType.Bdxr2)
        {
            var group = new JsonObject { ["SMPVersionID"] = Bdxr2Text("2.0"), ["ParticipantID"] = Id("schemeID", Participant) };
            if (withLinks)
            {
                group["ServiceReference"] = new JsonArray(new JsonObject { ["ID"] = Id("schemeID", DocumentType) });
            }

            return group;
        }

        return new JsonObject
        {
            ["ParticipantIdentifier"] = Id("scheme", Participant),
            ["ServiceMetadataReferenceCollection"] = new JsonObject
            {
                ["ServiceMetadataReference"] = withLinks ? new JsonArray(new JsonObject { ["href"] = $"{ServiceGroupUrl}/services/{Uri.EscapeDataString(DocumentType)}" }) : new JsonArray(),
            },
        };
    }

    public static JsonObject ServiceMetadata(SmpRestType type) => type == SmpRestType.Bdxr2
        ? new JsonObject
        {
            ["SMPVersionID"] = Bdxr2Text("2.0"),
            ["ID"] = Id("schemeID", DocumentType),
            ["ParticipantID"] = Id("schemeID", Participant),
            ["ProcessMetadata"] = new JsonArray(new JsonObject
            {
                ["Process"] = new JsonArray(new JsonObject { ["ID"] = Id("schemeID", Process) }),
                ["Endpoint"] = new JsonArray(Endpoint(type)),
            }),
        }
        : new JsonObject
        {
            ["ServiceInformation"] = new JsonObject
            {
                ["ParticipantIdentifier"] = Id("scheme", Participant),
                ["DocumentIdentifier"] = Id("scheme", DocumentType),
                ["ProcessList"] = new JsonObject
                {
                    ["Process"] = new JsonArray(new JsonObject
                    {
                        ["ProcessIdentifier"] = Id("scheme", Process),
                        ["ServiceEndpointList"] = new JsonObject { ["Endpoint"] = new JsonArray(Endpoint(type)) },
                    }),
                },
            },
        };

    public static JsonObject Endpoint(SmpRestType type)
    {
        if (type == SmpRestType.Bdxr2)
        {
            return new JsonObject
            {
                ["TransportProfileID"] = Bdxr2Text(TransportProfile),
                ["Description"] = Bdxr2Text("Access Point of Example"),
                ["Contact"] = Bdxr2Text(Contact),
                ["AddressURI"] = Bdxr2Text(EndpointUrl),
                ["Certificate"] = new JsonArray(new JsonObject { ["ContentBinaryObject"] = new JsonObject { ["mimeCode"] = "application/base64", ["value"] = Certificate } }),
            };
        }

        var endpoint = new JsonObject { ["transportProfile"] = TransportProfile };
        if (type == SmpRestType.Peppol)
        {
            endpoint["EndpointReference"] = new JsonObject { ["Address"] = EndpointUrl };
        }
        else
        {
            endpoint["EndpointURI"] = EndpointUrl;
        }

        endpoint["RequireBusinessLevelSignature"] = false;
        endpoint["Certificate"] = Certificate;
        endpoint["ServiceDescription"] = "Access Point of Example";
        endpoint["TechnicalContactUrl"] = Contact;
        return endpoint;
    }

    public static JsonObject BusinessCard() => new()
    {
        ["ParticipantIdentifier"] = Id("scheme", Participant),
        ["BusinessEntity"] = new JsonArray(new JsonObject
        {
            ["registrationDate"] = "2026-01-15",
            ["Name"] = new JsonArray(new JsonObject { ["language"] = "en", ["value"] = "Example Ltd." }),
            ["CountryCode"] = "AT",
            ["WebsiteURI"] = new JsonArray("https://example.org"),
            ["Contact"] = new JsonArray(new JsonObject { ["Name"] = "Support", ["Email"] = "support@example.org" }),
        }),
    };

    public static JsonObject CustomProperty() => new() { ["type"] = "public", ["name"] = "color", ["value"] = "blue" };

    public static JsonObject CustomProperties() => new() { ["customproperty"] = new JsonArray(CustomProperty()) };

    public static JsonObject AccessPoint(bool withName)
    {
        var result = new JsonObject();
        if (withName)
        {
            result["name"] = "main";
        }

        result["endpointreference"] = EndpointUrl;
        result["certificate"] = Certificate;
        return result;
    }

    public static JsonObject ExchangeFile()
    {
        static JsonObject Id(string id) => SmpOpenApiExamples.Id("scheme", id);
        return new JsonObject
        {
            ["version"] = SmpExchangeXml.Version10,
            ["servicegroup"] = new JsonArray(new JsonObject
            {
                ["ownerid"] = "admin",
                ["participant"] = Id(Participant),
                ["serviceinfo"] = new JsonArray(new JsonObject
                {
                    ["servicegroupid"] = Participant,
                    ["doctypeidentifier"] = Id(DocumentType),
                    ["process"] = new JsonArray(new JsonObject
                    {
                        ["processidentifier"] = Id(Process),
                        ["endpoint"] = new JsonArray(new JsonObject { ["transportprofile"] = TransportProfile, ["endpointref"] = EndpointUrl, ["reqblsig"] = false, ["techcontacturl"] = Contact, ["certificate"] = Certificate }),
                    }),
                }),
            }),
        };
    }

    public static JsonObject ImportReport() => new()
    {
        ["version"] = "1",
        ["importStartDateTime"] = "2026-01-15T10:30:00Z",
        ["settings"] = new JsonObject { ["overwriteExisting"] = false, ["dryRun"] = true, ["defaultOwnerID"] = "admin", ["defaultOwnerLoginName"] = "admin@example.org" },
        ["actions"] = new JsonArray(new JsonObject { ["datetime"] = "2026-01-15T10:30:00", ["level"] = "info", ["participantID"] = Participant, ["message"] = "Will import Service Group" }),
        ["summary"] = new JsonObject
        {
            ["durationMillis"] = 25,
            ["errorlevels"] = new JsonArray(new JsonObject { ["id"] = "info", ["count"] = 1 }),
            ["actions"] = new JsonArray(),
        },
    };

    private static JsonObject Bdxr2Text(string value) => new() { ["value"] = value };

    private static JsonObject Id(string schemeName, string id)
    {
        var at = id.IndexOf("::", StringComparison.Ordinal);
        return new JsonObject { [schemeName] = id[..at], ["value"] = id[(at + 2)..] };
    }
}
