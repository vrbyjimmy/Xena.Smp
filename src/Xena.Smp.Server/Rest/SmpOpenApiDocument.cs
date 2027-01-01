// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Text.Json.Nodes;
using System.Xml.Linq;
using Xena.Smp.Exchange;
using Xena.Smp.Publishing;

namespace Xena.Smp.Server.Rest;

/// <summary>
/// The OpenAPI 3.1 document of the REST API: of the configured specification, and of what this node answers. Its schemas are those of
/// the XML, and its examples go through the code that reads and writes them.
/// </summary>
internal sealed class SmpOpenApiDocument
{
    private const string Xml = "application/xml";
    private const string Json = "application/json";
    private const string PlainText = "text/plain";
    private const string Queries = "Queries";
    private const string ServiceGroups = "Service groups";
    private const string Metadata = "Service metadata";
    private const string CustomProperties = "Custom properties";
    private const string BusinessCards = "Business cards";
    private const string AccessPoints = "Access Points";
    private const string Migration = "Participant migration";
    private const string BulkChanges = "Bulk changes";
    private const string Exchange = "Export and import";
    private const string Remote = "Other SMPs";
    private const string Health = "Health";

    private readonly SmpServerOptions _options;
    private readonly SmpRestType _type;
    private readonly SmpOpenApiSchemas _schemas = new();
    private readonly JsonObject _paths = [];

    private SmpOpenApiDocument(SmpServerOptions options)
    {
        _options = options;
        _type = options.GetRestType();
    }

    private enum Access
    {
        Anyone,
        AnyoneOrUser,
        User,
        Administrator,
    }

    /// <summary>The document for a server at the URL.</summary>
    public static JsonObject Create(SmpServerOptions options, string serverUrl)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new SmpOpenApiDocument(options).Create(serverUrl);
    }

    private JsonObject Create(string serverUrl)
    {
        AddQueries();
        if (!_options.ReadOnly)
        {
            AddServiceGroups();
            AddBusinessCards();
            AddMigration();
            AddAccessPoints();
            AddBulkChanges();
            AddExchange();
        }

        if (_options.Rest.RemoteQueryEnabled)
        {
            AddRemote();
        }

        AddHealth();
        var schemes = new JsonObject
        {
            ["token"] = new JsonObject { ["type"] = "http", ["scheme"] = "bearer", ["description"] = "An API token, which a user makes in the administration." },
        };
        if (_options.Rest.BasicAuthEnabled)
        {
            schemes["password"] = new JsonObject { ["type"] = "http", ["scheme"] = "basic", ["description"] = "The name and the password of a user." };
        }

        var used = _paths.SelectMany(p => p.Value!.AsObject()).Select(o => (string)o.Value!["tags"]![0]!).Distinct().ToList();
        return new JsonObject
        {
            ["openapi"] = "3.1.1",
            ["info"] = new JsonObject
            {
                ["title"] = _options.Appearance.ApplicationName + " REST API",
                ["version"] = SmpExchangeApi.SmpVersion,
                ["description"] = $"""
                    The REST API of this Service Metadata Publisher, with the documents of **{GetSpecification(_type)}**.

                    **XML and JSON.** Every call takes and answers both. `Content-Type` says what the body is and `Accept` what the answer should be: `application/xml` or `application/json`. Without them the calls of the specifications use XML, as senders expect it, and those that were JSON from the start use JSON.

                    **The JSON of the XML documents.** An element is an object with its attributes and elements under their own names. What may repeat is always an array. The text of an element that can have attributes is its `value`. An extension is a text with its XML.

                    **Signatures** are in the XML of the service metadata alone: who sends documents must ask for XML and verify it.

                    **Identifiers** in a path are `scheme::value`, percent-encoded.
                    """,
                ["license"] = new JsonObject { ["name"] = "Apache 2.0", ["url"] = "https://www.apache.org/licenses/LICENSE-2.0" },
            },
            ["servers"] = new JsonArray(new JsonObject { ["url"] = serverUrl }),
            ["tags"] = new JsonArray([.. used.Select(t => new JsonObject { ["name"] = t })]),
            ["paths"] = _paths,
            ["components"] = new JsonObject { ["securitySchemes"] = schemes, ["schemas"] = _schemas.Components },
        };
    }

    private static string GetSpecification(SmpRestType type) => type switch
    {
        SmpRestType.Peppol => "Peppol SMP 1",
        SmpRestType.Bdxr1 => "OASIS BDXR SMP 1",
        _ => "OASIS BDXR SMP 2",
    };

    // ---- the calls

    private void AddQueries()
    {
        var root = _type.GetQueryPathPrefix().Trim('/') is { Length: > 0 } prefix ? "/" + prefix : string.Empty;
        Add("get", root + "/{ServiceGroupId}", Queries, "getServiceGroup", "Get a service group", "The document types of a participant as links to their service metadata.", Access.Anyone,
            [Ok(Document(SmpXmlReader.GetServiceGroupName(_type), SmpOpenApiExamples.ServiceGroup(_type, true), "text/xml"))], errors: [404]);
        var signed = Document(SmpXmlReader.GetServiceMetadataName(_type), SmpOpenApiExamples.ServiceMetadata(_type), "text/xml");
        if (_type != SmpRestType.Bdxr2)
        {
            var name = SmpXmlReader.GetServiceMetadataName(_type).Namespace + "SignedServiceMetadata";
            var xml = new XElement(name, XElement.Parse((string)signed["text/xml"]!["example"]!), new XComment(" ds:Signature "));
            signed["text/xml"] = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["type"] = "object",
                    ["description"] = "The service metadata and the XML signature of it (ds:Signature).",
                    ["properties"] = new JsonObject { ["ServiceMetadata"] = _schemas.Document(SmpXmlReader.GetServiceMetadataName(_type)) },
                    ["xml"] = new JsonObject { ["name"] = name.LocalName, ["namespace"] = name.NamespaceName },
                },
                ["example"] = xml.ToString(),
            };
        }

        else
        {
            // here the signature is in the service metadata itself
            var element = XElement.Parse((string)signed["text/xml"]!["example"]!);
            element.Add(new XComment(" ds:Signature "));
            var schema = _schemas.Components["ServiceMetadata"]!.DeepClone().AsObject();
            schema["properties"]!["Signature"] = new JsonObject
            {
                ["type"] = "object",
                ["description"] = "The XML signature.",
                ["xml"] = new JsonObject { ["name"] = "Signature", ["namespace"] = SmpNamespaces.Ds.NamespaceName },
            };
            schema["xml"] = signed["text/xml"]!["schema"]!["xml"]!.DeepClone();
            signed["text/xml"] = new JsonObject { ["schema"] = schema, ["example"] = element.ToString() };
        }

        Add("get", root + "/{ServiceGroupId}/services/{DocumentTypeId}", Queries, "getServiceMetadata", "Get the service metadata of a document type",
            "The endpoints of the processes, or the redirect to another SMP. The XML is signed; the JSON has the same data without the signature.", Access.Anyone, [Ok(signed)], errors: [404]);
        if (_type.HasCompleteServiceGroup())
        {
            var ns = SmpXmlReader.GetServiceGroupName(_type).Namespace;
            Add("get", "/complete/{ServiceGroupId}", Queries, "getCompleteServiceGroup", "Get a service group with all its service metadata", "Not part of the specification. Nothing of it is signed.", Access.Anyone,
                [Ok(Document(ns + "CompleteServiceGroup", new JsonObject
                {
                    ["ServiceGroup"] = SmpOpenApiExamples.ServiceGroup(_type, true),
                    ["ServiceMetadata"] = new JsonArray(SmpOpenApiExamples.ServiceMetadata(_type)),
                }, "text/xml"))], errors: [404]);
        }

        Add("get", "/businesscard/{ServiceGroupId}", Queries, "getBusinessCard", "Get the business card of a participant", "What the Peppol Directory reads. 412 when the integration of the directory is off.", Access.Anyone,
            [Ok(Document(SmpNamespaces.BusinessCard + "BusinessCard", SmpOpenApiExamples.BusinessCard(), "text/xml"))], errors: [404, 412]);
        Add("get", "/{ServiceGroupId}/customproperties", CustomProperties, "getCustomProperties", "Get the custom properties", "The public ones; with the login of the owner the private ones too.", Access.AnyoneOrUser,
            [Ok(Document("customproperties", SmpOpenApiExamples.CustomProperties()))], errors: [404]);
        var property = Document("customproperty", SmpOpenApiExamples.CustomProperty());
        property[PlainText] = TextContent("The value alone: the answer without an Accept header.", "blue");
        Add("get", "/{ServiceGroupId}/customproperties/{PropertyName}", CustomProperties, "getCustomProperty", "Get one custom property", null, Access.AnyoneOrUser, [Ok(property)], errors: [404]);
    }

    private void AddServiceGroups()
    {
        const string OnlyOwner = "Only the owner of the service group may.";
        Add("put", "/{ServiceGroupId}", ServiceGroups, "saveServiceGroup", "Create or change a service group", "A new one belongs to the user of the login. The links to the service metadata are not read.", Access.User,
            [Done()], Document(SmpXmlReader.GetServiceGroupName(_type), SmpOpenApiExamples.ServiceGroup(_type, false)), [Flag("create-in-sml", true, "Whether a new service group is registered in the SML.")]);
        Add("delete", "/{ServiceGroupId}", ServiceGroups, "deleteServiceGroup", "Delete a service group with all its data", OnlyOwner, Access.User, [Done()],
            parameters: [Flag("delete-in-sml", true, "Whether the participant is taken out of the SML.")], errors: [404]);
        if (_type != SmpRestType.Bdxr2)
        {
            Add("get", "/list/{UserId}", ServiceGroups, "getServiceGroupReferenceList", "List the service groups of a user", "The user is that of the login.", Access.User,
                [Ok(Document(SmpXmlReader.GetServiceGroupName(_type).Namespace + "ServiceGroupReferenceList", new JsonObject
                {
                    ["ServiceGroupReference"] = new JsonArray(new JsonObject { ["href"] = SmpOpenApiExamples.ServiceGroupUrl }),
                }, "text/xml"))]);
        }

        Add("get", "/servicegroupids/all", ServiceGroups, "getServiceGroupIds", "List the IDs of all service groups", null, Access.User,
            [Ok(Document("servicegroupids", new JsonObject { ["count"] = 1, ["servicegroupid"] = new JsonArray(SmpOpenApiExamples.Participant) }))]);

        Add("put", "/{ServiceGroupId}/services/{DocumentTypeId}", Metadata, "saveServiceMetadata", "Create or replace the service metadata of a document type",
            "Endpoints or a redirect; what was there before is replaced. " + OnlyOwner, Access.User, [Done()],
            Document(SmpXmlReader.GetServiceMetadataName(_type), SmpOpenApiExamples.ServiceMetadata(_type)), errors: [404]);
        Add("delete", "/{ServiceGroupId}/services/{DocumentTypeId}", Metadata, "deleteServiceMetadata", "Delete the service metadata of a document type", OnlyOwner, Access.User, [Done()], errors: [404]);
        Add("delete", "/{ServiceGroupId}/services", Metadata, "deleteAllServiceMetadata", "Delete all service metadata of a service group", OnlyOwner, Access.User, [Done()], errors: [404]);
        Add("put", "/{ServiceGroupId}/services/{DocumentTypeId}/{ProcessId}", Metadata, "saveEndpoint", "Add one endpoint to a process",
            "The document type and the process are made when they are not there. " + OnlyOwner, Access.User, [Done()],
            Document(SmpXmlReader.GetEndpointName(_type), SmpOpenApiExamples.Endpoint(_type)), errors: [404]);
        Add("delete", "/{ServiceGroupId}/services/{DocumentTypeId}/{ProcessId}", Metadata, "deleteProcess", "Delete a process with its endpoints", OnlyOwner, Access.User, [Done()], errors: [404]);

        Add("put", "/{ServiceGroupId}/customproperties", CustomProperties, "saveCustomProperties", "Replace all custom properties", OnlyOwner, Access.User, [Done(204)],
            Document("customproperties", SmpOpenApiExamples.CustomProperties()), errors: [404]);
        var deletion = Document("custompropertiesdeletion", new JsonObject { ["deleted"] = 1 });
        deletion[PlainText] = TextContent("How many there were: the answer without an Accept header.", "1");
        Add("delete", "/{ServiceGroupId}/customproperties", CustomProperties, "deleteCustomProperties", "Delete all custom properties", OnlyOwner, Access.User, [Ok(deletion)], errors: [404]);
        var property = Document("customproperty", new JsonObject { ["value"] = "blue" });
        property[PlainText] = TextContent("The value alone.", "blue");
        Add("put", "/{ServiceGroupId}/customproperties/{PropertyType}/{PropertyName}", CustomProperties, "saveCustomProperty", "Set one custom property",
            "Only the value of the body is read; the type and the name are those of the path. " + OnlyOwner, Access.User, [Done(204)], property, errors: [404]);
        Add("delete", "/{ServiceGroupId}/customproperties/{PropertyName}", CustomProperties, "deleteCustomProperty", "Delete one custom property", OnlyOwner, Access.User, [Done(204)], errors: [404]);
    }

    private void AddBusinessCards()
    {
        const string OnlyOwner = "Only the owner of the service group may. 412 when the integration of the Peppol Directory is off.";
        Add("put", "/businesscard/{ServiceGroupId}", BusinessCards, "saveBusinessCard", "Create or replace a business card", OnlyOwner, Access.User, [Done()],
            Document(SmpNamespaces.BusinessCard + "BusinessCard", SmpOpenApiExamples.BusinessCard()), errors: [404, 412]);
        Add("delete", "/businesscard/{ServiceGroupId}", BusinessCards, "deleteBusinessCard", "Delete a business card", OnlyOwner, Access.User, [Done()], errors: [404, 412]);
        Add("post", "/businesscard/{ServiceGroupId}/push", BusinessCards, "pushBusinessCard", "Tell the Peppol Directory again", OnlyOwner, Access.User, [Done()], errors: [404, 412]);
    }

    private void AddMigration()
    {
        var state = Parameter("state", "query", "Only those of the state.", new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("inprogress", "migrated", "cancelled") });
        foreach (var direction in (string[])["outbound", "inbound"])
        {
            Add("get", "/migration/" + direction, Migration, direction == "outbound" ? "listOutboundMigrations" : "listInboundMigrations", $"List the {direction} migrations", "Those of own service groups; administrators get all.", Access.User,
                [Ok(Document("migrationList", new JsonObject
                {
                    ["direction"] = direction,
                    ["count"] = 1,
                    ["migration"] = new JsonArray(new JsonObject
                    {
                        ["id"] = "1f0c2b4e",
                        ["state"] = "inprogress",
                        ["participantID"] = SmpOpenApiExamples.Participant,
                        ["initiationDateTime"] = "2026-01-15T10:30:00Z",
                        ["migrationKey"] = SmpOpenApiExamples.MigrationKey,
                    }),
                }))], parameters: [state.DeepClone().AsObject()]);
        }

        var key = new JsonObject { ["success"] = true, ["participantID"] = SmpOpenApiExamples.Participant, ["migrationKey"] = SmpOpenApiExamples.MigrationKey };
        const string OnlyOwner = "The owner of the service group or an administrator may.";
        Add("put", "/migration/outbound/start/{ServiceGroupId}", Migration, "startOutboundMigration", "Start to give a participant to another SMP", "Answers the key that the other SMP needs. " + OnlyOwner, Access.User,
            [Ok(Document("migrationOutboundResponse", key))], parameters: [Flag("renew", false, "Make a new key for a migration in progress.")]);
        Add("put", "/migration/outbound/cancel/{ServiceGroupId}", Migration, "cancelOutboundMigration", "Cancel an outbound migration", OnlyOwner, Access.User, [Done()]);
        Add("put", "/migration/outbound/finalize/{ServiceGroupId}", Migration, "finalizeOutboundMigration", "End an outbound migration", "After the other SMP has taken the participant: the service group is deleted here. " + OnlyOwner, Access.User, [Done()]);
        var taken = Ok(Document("migrationInboundResponse", new JsonObject { ["success"] = true, ["serviceGroupCreated"] = true, ["migrationCreated"] = true }));
        Add("put", "/migration/inbound", Migration, "takeParticipant", "Take a participant over", "The body is the answer of the SMP that gives it away. The service group belongs to the user of the login.", Access.User,
            [(taken.Status, taken.Response.DeepClone().AsObject())], Document("migrationOutboundResponse", key.DeepClone().AsObject()));
        Add("put", "/migration/inbound/{ServiceGroupId}/{MigrationKey}", Migration, "takeParticipantByKey", "Take a participant over by its key", "The service group belongs to the user of the login.", Access.User, [taken]);
    }

    private void AddAccessPoints()
    {
        Add("get", "/accesspoint/list", AccessPoints, "listAccessPoints", "List the Access Points", null, Access.Administrator,
            [Ok(Document("accesspoints", new JsonObject { ["count"] = 1, ["accesspoint"] = new JsonArray(SmpOpenApiExamples.AccessPoint(true)) }))]);
        Add("get", "/accesspoint/name/{AccessPointName}", AccessPoints, "getAccessPoint", "Get an Access Point", null, Access.Administrator, [Ok(Document("accesspoint", SmpOpenApiExamples.AccessPoint(true)))], errors: [404]);
        Add("put", "/accesspoint/name/{AccessPointName}", AccessPoints, "saveAccessPoint", "Create or change an Access Point", "All endpoints that use it publish the new URL and certificate.", Access.Administrator,
            [Ok(Document("accesspoint", SmpOpenApiExamples.AccessPoint(true)))], Document("accesspoint", SmpOpenApiExamples.AccessPoint(false)));
        Add("delete", "/accesspoint/name/{AccessPointName}", AccessPoints, "deleteAccessPoint", "Delete an Access Point", "412 while endpoints use it.", Access.Administrator, [Done()], errors: [404, 412]);
        Add("post", "/accesspoint/name/{AccessPointName}/use-for-matching-endpoints", AccessPoints, "useAccessPointForMatchingEndpoints", "Let the endpoints with its certificate use an Access Point", null, Access.Administrator,
            [Ok(Document("accesspointadoption", new JsonObject { ["changedendpoints"] = 12 }))], parameters: [Flag(SmpAccessPointApi.ParamRequireSameUrl, true, "Only the endpoints that have its URL too.")], errors: [404, 412]);
    }

    private void AddBulkChanges()
    {
        foreach (var (kind, id, what, component, example) in new (string, string, string, string, JsonObject)[]
        {
            ("url", "changeEndpointUrls", "Change the URL of endpoints", "BulkChangeUrl", new() { ["oldURL"] = "https://old.example.org/as4", ["newURL"] = "https://ap.example.org/as4" }),
            ("technicalcontacturl", "changeTechnicalContactUrls", "Change the technical contact URL of endpoints", "BulkChangeUrl", new() { ["oldURL"] = "https://old.example.org/contact", ["newURL"] = "https://example.org/contact" }),
            ("servicevalidity", "changeServiceValidity", "Change the validity of endpoints", "BulkChangeServiceValidity", new() { ["documentTypeID"] = SmpOpenApiExamples.DocumentType, ["serviceExpirationDate"] = "2030-12-31" }),
            ("certificate", "changeEndpointCertificates", "Change the certificate of endpoints", "BulkChangeCertificate", new() { ["oldCertificate"] = SmpOpenApiExamples.Certificate, ["newCertificate"] = SmpOpenApiExamples.Certificate }),
        })
        {
            Add("post", $"/endpoints/{kind}/bulk-change", BulkChanges, id, what, null, Access.Administrator,
                [
                    Response(200, "Done (with wait=true).", Object("BulkChangeResult", SmpBulkChangeApi.ElementResult, new() { ["status"] = "completed", ["endpointsChanged"] = 12 })),
                    Response(202, "It runs in the background.", Object("BulkChangeResult", SmpBulkChangeApi.ElementResult, new() { ["status"] = "accepted" })),
                ],
                Object(component, SmpBulkChangeApi.ElementRequest, example), [Flag("wait", false, "Answer when it is done, with the number of the changed endpoints.")], [404, 503]);
        }
    }

    private void AddExchange()
    {
        var cards = Parameter(SmpExchangeApi.ParamIncludeBusinessCards, "query", "Whether the business cards are in the file; left out when the integration of the Peppol Directory is on.", new JsonObject { ["type"] = "boolean" });
        foreach (var (format, type) in new[] { ("xml", Xml), ("json", Json) })
        {
            var suffix = format == "xml" ? "Xml" : "Json";
            var name = format.ToUpperInvariant();
            JsonObject File() => new() { [type] = Document(SmpExchangeXml.ElementSmpData, SmpOpenApiExamples.ExchangeFile())[type]!.DeepClone() };
            void Export(string path, string id, string what, string? description, Access access, params int[] errors)
                => Add("get", $"/exchange/export/{path}/{format}/v1", Exchange, id + suffix, $"{what} as {name}", description, access, [Ok(File())], parameters: [cards.DeepClone().AsObject()], errors: errors);

            Export("all", "exportAll", "Export all service groups", null, Access.Administrator, 503);
            Export("byowner/{UserId}", "exportByOwner", "Export the service groups of a user", "The user itself or an administrator may.", Access.User, 404, 503);
            Export("specific/{ServiceGroupId}", "exportServiceGroup", "Export one service group", "Its owner or an administrator may.", Access.User, 404);
            Export("outboundmigip", "exportOutboundMigrations", "Export the service groups that are being given to another SMP", null, Access.Administrator);
            var report = Object("ImportReport", null, SmpOpenApiExamples.ImportReport());
            report[Xml] = new JsonObject { ["schema"] = new JsonObject { ["type"] = "string", ["description"] = "The same report as an importResult element." } };
            Add("put", $"/exchange/import/{format}/v1/{{UserId}}", Exchange, "importServiceGroups" + suffix, $"Import a file as {name}", "The user gets the service groups whose owner does not exist here.", Access.Administrator, [Ok(report)],
                File(), [Flag(SmpExchangeApi.ParamOverwriteExisting, false, "Replace what is here already."), Flag(SmpExchangeApi.ParamDryRun, false, "Only check the file.")], [503]);
        }
    }

    private void AddRemote()
    {
        var validate = Flag("xmlSchemaValidation", true, "Whether the answer of the other SMP is checked against its schema.");
        Add("get", "/smpquery/{ServiceGroupId}", Remote, "getRemoteServiceGroup", "Get the document types of a participant of any SMP", "The SMP is found by the DNS of the SML.", Access.Anyone,
            [Ok(Object("RemoteServiceGroup", "remoteServiceGroup"))], parameters: [Flag("businessCard", false, "Get its business card too."), validate], errors: [404, 412, 503]);
        Add("get", "/smpquery/{ServiceGroupId}/{DocumentTypeId}", Remote, "getRemoteServiceMetadata", "Get the endpoints of a participant of any SMP", "One redirect is followed.", Access.Anyone,
            [Ok(Object("RemoteServiceMetadata", "remoteServiceMetadata"))], parameters: [validate.DeepClone().AsObject(), Flag("verifySignature", true, "Whether the signature is verified.")], errors: [404, 412, 503]);
        Add("get", "/businesscardquery/{ServiceGroupId}", Remote, "getRemoteBusinessCard", "Get the business card of a participant of any SMP", null, Access.Anyone,
            [Ok(Object("RemoteBusinessCard", "remoteBusinessCard"))], errors: [404, 412, 503]);
    }

    private void AddHealth()
    {
        Add("get", "/ping", Health, "ping", "Whether the server runs", null, Access.Anyone, [Ok(new() { [PlainText] = TextContent("pong", "pong") })]);
        Add("get", "/smp-ready", Health, "getReady", "Whether the server can answer", "It asks the database.", Access.Anyone,
            [Ok(Object("Ready", "smpReady", new() { ["ready"] = true })), Response(503, "It can not.", Object("Ready", "smpReady", new() { ["ready"] = false }))]);
        Add("get", "/smp-status/", Health, "getStatus", "The status of the server", null, Access.Anyone, [Ok(Object("Status", "smpStatus", new() { ["version.smp"] = "1.0.0", ["smp.resttype"] = _type.GetId() }))]);
    }

    // ---- parts

    private void Add(
        string method,
        string path,
        string tag,
        string id,
        string summary,
        string? description,
        Access access,
        (int Status, JsonObject Response)[] responses,
        JsonObject? body = null,
        JsonObject[]? parameters = null,
        int[]? errors = null)
    {
        var all = new JsonArray([.. System.Text.RegularExpressions.Regex.Matches(path, @"\{(\w+)\}").Select(m => PathParameter(m.Groups[1].Value)), .. parameters ?? []]);
        var operation = new JsonObject { ["tags"] = new JsonArray(tag), ["operationId"] = id, ["summary"] = summary };
        if (access == Access.Administrator)
        {
            description = ("Administrators only. " + description).TrimEnd();
        }

        if (description is not null)
        {
            operation["description"] = description;
        }

        if (all.Count > 0)
        {
            operation["parameters"] = all;
        }

        if (body is not null)
        {
            operation["requestBody"] = new JsonObject { ["required"] = true, ["content"] = body };
        }

        var results = new JsonObject();
        foreach (var (status, response) in responses)
        {
            results[Text(status)] = response;
        }

        HashSet<int> wrong = [.. errors ?? []];
        if (path.Contains('{', StringComparison.Ordinal) || body is not null)
        {
            wrong.Add(400);
        }

        if (access is Access.User or Access.Administrator)
        {
            wrong.UnionWith([403, 429]);
        }

        if (method != "get" && tag != Health)
        {
            // the writable API can be switched off, and another call may have changed the same
            wrong.UnionWith([409, 412]);
        }

        if (method != "get" && tag == Migration)
        {
            // another call for the participant runs
            wrong.Add(503);
        }

        foreach (var status in wrong.Order().Where(s => !results.ContainsKey(Text(s))))
        {
            results[Text(status)] = Error(status);
        }

        operation["responses"] = results;
        if (access != Access.Anyone)
        {
            var security = new JsonArray();
            if (access == Access.AnyoneOrUser)
            {
                security.Add(new JsonObject());
            }

            security.Add(new JsonObject { ["token"] = new JsonArray() });
            if (_options.Rest.BasicAuthEnabled)
            {
                security.Add(new JsonObject { ["password"] = new JsonArray() });
            }

            operation["security"] = security;
        }

        if (_paths[path] is not JsonObject item)
        {
            _paths[path] = item = [];
        }

        item[method] = operation;
    }

    private static string Text(int status) => status.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private JsonObject Error(int status)
    {
        var result = new JsonObject
        {
            ["description"] = status switch
            {
                400 => "The request is wrong.",
                403 => "The login is missing or wrong, or the user may not do it.",
                404 => "There is no such thing.",
                409 => "Another call changed or is changing the same.",
                412 => "It is switched off in the settings, or not possible in this state.",
                429 => "Too many wrong passwords.",
                _ => "It can not be done at the moment.",
            },
        };
        if (_options.Rest.PayloadOnError)
        {
            result["content"] = new JsonObject
            {
                [Json] = new JsonObject { ["schema"] = _schemas.Object("Error", null) },
                [PlainText] = new JsonObject { ["schema"] = new JsonObject { ["type"] = "string", ["description"] = "The message: the answer unless JSON is asked for." } },
            };
        }

        return result;
    }

    private static (int Status, JsonObject Response) Ok(JsonObject content) => Response(200, "OK", content);

    private static (int Status, JsonObject Response) Done(int status = 200) => (status, new JsonObject { ["description"] = "Done. No body." });

    private static (int Status, JsonObject Response) Response(int status, string description, JsonObject content) => (status, new JsonObject { ["description"] = description, ["content"] = content });

    // XML and JSON of a document of the schemas
    private JsonObject Document(XName name, JsonObject example, string xmlType = Xml)
    {
        var xml = SmpXmlJson.ToXml(name, example).ToString();
        return new JsonObject
        {
            [xmlType] = new JsonObject { ["schema"] = _schemas.Document(name), ["example"] = xml },
            [Json] = new JsonObject { ["schema"] = _schemas.Document(name), ["example"] = example.DeepClone() },
        };
    }

    // JSON and XML of an object without a schema
    private JsonObject Object(string component, string? root, JsonObject? example = null)
    {
        var json = new JsonObject { ["schema"] = _schemas.Object(component, root) };
        var xml = new JsonObject { ["schema"] = _schemas.Object(component, root) };
        if (example is not null)
        {
            json["example"] = example;
            if (root is not null)
            {
                xml["example"] = SmpXmlJson.ToPlainXml(root, example).ToString();
            }
        }

        return new JsonObject { [Json] = json, [Xml] = xml };
    }

    private static JsonObject TextContent(string description, string example)
        => new() { ["schema"] = new JsonObject { ["type"] = "string", ["description"] = description }, ["example"] = example };

    private static JsonObject Flag(string name, bool usual, string description)
        => Parameter(name, "query", description, new JsonObject { ["type"] = "boolean", ["default"] = usual });

    private static JsonObject PathParameter(string name)
    {
        var (description, example) = name switch
        {
            "ServiceGroupId" => ("The participant.", SmpOpenApiExamples.Participant),
            "DocumentTypeId" => ("The document type.", SmpOpenApiExamples.DocumentType),
            "ProcessId" => ("The process.", SmpOpenApiExamples.Process),
            "PropertyName" => ("The name of the property.", "color"),
            "PropertyType" => ("public or private.", "public"),
            "AccessPointName" => ("The name of the Access Point.", "main"),
            "MigrationKey" => ("The key that the other SMP got from the SML.", SmpOpenApiExamples.MigrationKey),
            _ => ("The name of the user.", "admin@example.org"),
        };
        var parameter = Parameter(name, "path", description, new JsonObject { ["type"] = "string" });
        parameter["required"] = true;
        parameter["example"] = example;
        return parameter;
    }

    private static JsonObject Parameter(string name, string where, string description, JsonObject schema)
        => new() { ["name"] = name, ["in"] = where, ["description"] = description, ["schema"] = schema };
}
