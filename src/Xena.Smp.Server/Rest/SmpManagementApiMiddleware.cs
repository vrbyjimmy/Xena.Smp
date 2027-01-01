// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;
using System.Text.RegularExpressions;
using Microsoft.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xena.Smp.Domain;
using Xena.Smp.Exchange;
using Xena.Smp.Publishing;
using Xena.Smp.Server.Security;
using Xena.Smp.Server.Telemetry;

namespace Xena.Smp.Server.Rest;

/// <summary>
/// The REST API beyond the public reads (the other routes of <c>SMPRestFilter</c> of phoss-SMP and of its fork):
/// writes of service groups, service metadata, endpoints, custom properties and business cards, the lists of a user,
/// the bulk changes of endpoints, the Access Points, the migration of participants, and the export and import. Writes need a Bearer API token or
/// Basic authentication. In read-only mode only the public reads of custom properties are answered. Any other request goes
/// on to the next middleware.
/// </summary>
public sealed partial class SmpManagementApiMiddleware(
    RequestDelegate next,
    SmpApiAuthenticator authenticator,
    SmpServiceGroupApi serviceGroups,
    SmpAccessPointApi accessPoints,
    SmpBulkChangeApi bulkChanges,
    SmpExchangeApi exchange,
    SmpMigrationApi migrations,
    SmpRemoteQueryApi remote,
    IOptions<SmpServerOptions> options,
    ILogger<SmpManagementApiMiddleware> logger)
{
    /// <summary>The first segments of the management paths: never a service group.</summary>
    private static readonly IReadOnlySet<string> ManagementSegments = new HashSet<string>(StringComparer.Ordinal)
    {
        "list", "servicegroupids", "businesscard", "endpoints", "accesspoint", "exchange", "migration", "smpquery", "businesscardquery",
    };

    private readonly SmpServerOptions _options = options.Value;
    private readonly SmpRestType _restType = options.Value.GetRestType();

    /// <summary>Answers a request of the API or calls the next middleware.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var segments = SmpPublicApiMiddleware.GetPathSegments(context);
        var route = segments is null ? null : Match(context.Request.Method, segments);
        if (route is null || (_options.ReadOnly && !route.IsPublic))
        {
            await next(context);
            return;
        }

        SmpTelemetry.SetRoute(context, route.Template);
        try
        {
            if (route.IsWrite)
            {
                await serviceGroups.CheckWritableAsync(route.Name, context.RequestAborted);
            }

            await route.Handler(context);
        }
        catch (SmpServerException ex)
        {
            var status = SmpPublicApiMiddleware.GetStatusCode(ex, context.Request.Method, _options.Rest.DeleteNotFoundOk);
            
            // the path of an inbound migration has the migration key, which may still be valid
            var path = segments![0] == "migration" ? route.Template : SmpPublicApiMiddleware.LogEscape(context.Request.Path.Value);
            LogFailed(SmpPublicApiMiddleware.GetLogLevel(status), context.Request.Method, path, status, SmpPublicApiMiddleware.LogEscape(ex.Message), _options.Rest.LogExceptions ? ex : null);
            if (context.Response.HasStarted)
            {
                throw;
            }

            await SmpPublicApiMiddleware.WriteErrorAsync(context, ex, status, _options.Rest.PayloadOnError);
        }
    }

    private Route? Match(string method, IReadOnlyList<string> s)
    {
        var get = HttpMethods.IsGet(method);
        var put = HttpMethods.IsPut(method);
        var delete = HttpMethods.IsDelete(method);
        var post = HttpMethods.IsPost(method);
        if (s.Count == 0 || s.Any(x => x.Length == 0))
        {
            return null;
        }

        switch (s[0])
        {
            case "list" when get && s.Count == 2:
                return Read("getServiceGroupReferenceList", "/list/{UserId}", async (c, u) => await SmpRestIo.WriteDocumentAsync(
                    c, await serviceGroups.GetServiceGroupReferenceListAsync(s[1], u, new SmpPublicUrl(c.Request, _options), c.RequestAborted),
                    contentType: SmpPublicApiMiddleware.XmlContentType));
            case "servicegroupids" when get && s.Count == 2 && s[1] == "all":
                return Read("getServiceGroupIDs", "/servicegroupids/all", async (c, _) => await SmpRestIo.WriteDocumentAsync(c, await serviceGroups.GetServiceGroupIdsAsync(c.RequestAborted)));
            case "businesscard" when s.Count == 2 && put:
                return Write("createBusinessCard", "/businesscard/{ServiceGroupId}", async (c, u) =>
                {
                    await serviceGroups.SaveBusinessCardAsync(s[1], await SmpRestIo.ReadDocumentAsync(c, SmpNamespaces.BusinessCard + "BusinessCard", _options.Rest.MaxRequestBodySize), u, c.RequestAborted);
                    SmpRestIo.WriteStatus(c, StatusCodes.Status200OK);
                });
            case "businesscard" when s.Count == 2 && delete:
                return Write("deleteBusinessCard", "/businesscard/{ServiceGroupId}", async (c, u) =>
                {
                    await serviceGroups.DeleteBusinessCardAsync(s[1], u, c.RequestAborted);
                    SmpRestIo.WriteStatus(c, StatusCodes.Status200OK);
                });
            case "businesscard" when s.Count == 3 && post && s[2] == "push":
                return Read("pushBusinessCard", "/businesscard/{ServiceGroupId}/push", async (c, u) =>
                {
                    await serviceGroups.PushBusinessCardAsync(s[1], u, c.RequestAborted);
                    SmpRestIo.WriteStatus(c, StatusCodes.Status200OK);
                });
            case "smpquery" when get && s.Count == 2:
                return Remote("getRemoteDocTypes", "/smpquery/{ServiceGroupId}", "remoteServiceGroup", c => remote.GetDocumentTypesAsync(
                    s[1], SmpRestIo.GetBoolParameter(c, "businessCard", false), SmpRestIo.GetBoolParameter(c, "xmlSchemaValidation", true), c.RequestAborted));
            case "smpquery" when get && s.Count == 3:
                return Remote("getRemoteServiceInformation", "/smpquery/{ServiceGroupId}/{DocumentTypeId}", "remoteServiceMetadata", c => remote.GetServiceMetadataAsync(
                    s[1], s[2], SmpRestIo.GetBoolParameter(c, "xmlSchemaValidation", true), SmpRestIo.GetBoolParameter(c, "verifySignature", true), c.RequestAborted));
            case "businesscardquery" when get && s.Count == 2:
                return Remote("getRemoteBusinessCard", "/businesscardquery/{ServiceGroupId}", "remoteBusinessCard", c => remote.GetBusinessCardAsync(s[1], c.RequestAborted));
            case "migration" when MatchMigration(get, put, s) is { } migrationRoute:
                return migrationRoute;
            case "endpoints" when post && s.Count == 3 && SmpBulkChangeApi.Kinds.Contains(s[1]) && s[2] == "bulk-change":
                return Admin("The bulk endpoint change", "/endpoints/" + s[1] + "/bulk-change", true, async (c, u) =>
                    await bulkChanges.ExecuteAsync(c, s[1], await SmpRestIo.ReadObjectAsync(c, SmpBulkChangeApi.ElementRequest, _options.Rest.MaxRequestBodySize), u));
            case "accesspoint" when MatchAccessPoint(get, put, delete, post, s) is { } accessPointRoute:
                return accessPointRoute;
            case "exchange" when MatchExchange(get, put, s) is { } exchangeRoute:
                return exchangeRoute;
            default:
                break;
        }

        if (SmpPublicApiMiddleware.ReservedSegments.Contains(s[0]) || ManagementSegments.Contains(s[0]))
        {
            return null;
        }

        var sg = s[0];
        return s.Count switch
        {
            1 when put => Write("saveServiceGroup", "/{ServiceGroupId}", async (c, u) =>
            {
                var body = await SmpRestIo.ReadDocumentAsync(c, SmpXmlReader.GetServiceGroupName(_restType), _options.Rest.MaxRequestBodySize);
                var createInSml = SmpRestIo.GetBoolParameter(c, "create-in-sml", true);
                await serviceGroups.SaveServiceGroupAsync(sg, body, createInSml, u, c.RequestAborted);
                SmpRestIo.WriteStatus(c, StatusCodes.Status200OK);
            }),
            1 when delete => Write("deleteServiceGroup", "/{ServiceGroupId}", async (c, u) =>
            {
                var deleteInSml = SmpRestIo.GetBoolParameter(c, "delete-in-sml", true);
                await serviceGroups.DeleteServiceGroupAsync(sg, deleteInSml, u, c.RequestAborted);
                SmpRestIo.WriteStatus(c, StatusCodes.Status200OK);
            }),
            2 when delete && s[1] == "services" => Write("deleteServiceRegistrations", "/{ServiceGroupId}/services", async (c, u) =>
            {
                await serviceGroups.DeleteAllServiceMetadataAsync(sg, u, c.RequestAborted);
                SmpRestIo.WriteStatus(c, StatusCodes.Status200OK);
            }),
            3 when put && s[1] == "services" => Write("saveServiceRegistration", "/{ServiceGroupId}/services/{DocumentTypeId}", async (c, u) =>
            {
                await serviceGroups.SaveServiceMetadataAsync(sg, s[2], await SmpRestIo.ReadDocumentAsync(c, SmpXmlReader.GetServiceMetadataName(_restType), _options.Rest.MaxRequestBodySize), u, c.RequestAborted);
                SmpRestIo.WriteStatus(c, StatusCodes.Status200OK);
            }),
            3 when delete && s[1] == "services" => Write("deleteServiceRegistration", "/{ServiceGroupId}/services/{DocumentTypeId}", async (c, u) =>
            {
                await serviceGroups.DeleteServiceMetadataAsync(sg, s[2], u, c.RequestAborted);
                SmpRestIo.WriteStatus(c, StatusCodes.Status200OK);
            }),
            4 when put && s[1] == "services" => Write("saveServiceRegistrationEndpoint", "/{ServiceGroupId}/services/{DocumentTypeId}/{ProcessId}", async (c, u) =>
            {
                await serviceGroups.SaveEndpointAsync(sg, s[2], s[3], await SmpRestIo.ReadDocumentAsync(c, SmpXmlReader.GetEndpointName(_restType), _options.Rest.MaxRequestBodySize), u, c.RequestAborted);
                SmpRestIo.WriteStatus(c, StatusCodes.Status200OK);
            }),
            4 when delete && s[1] == "services" => Write("deleteServiceRegistrationProcess", "/{ServiceGroupId}/services/{DocumentTypeId}/{ProcessId}", async (c, u) =>
            {
                await serviceGroups.DeleteProcessAsync(sg, s[2], s[3], u, c.RequestAborted);
                SmpRestIo.WriteStatus(c, StatusCodes.Status200OK);
            }),
            _ when s.Count >= 2 && s[1] == "customproperties" => MatchCustomProperties(get, put, delete, sg, s),
            _ => null,
        };
    }

    private Route? MatchCustomProperties(bool get, bool put, bool delete, string sg, IReadOnlyList<string> s) => s.Count switch
    {
        2 when get => Public("getCustomProperties", "/{ServiceGroupId}/customproperties", async (c, u) =>
            await SmpRestIo.WriteDocumentAsync(c, new XDocument(SmpServiceGroupApi.WriteCustomProperties(await serviceGroups.GetCustomPropertiesAsync(sg, u, c.RequestAborted))))),
        3 when get => Public("getCustomProperty", "/{ServiceGroupId}/customproperties/{PropertyName}", async (c, u) =>
            await WriteTextOrAsync(c, await serviceGroups.GetCustomPropertyAsync(sg, s[2], u, c.RequestAborted) is var p ? p.Value : string.Empty, () => SmpServiceGroupApi.WriteCustomProperty(p))),
        2 when put => Write("customproperties PUT", "/{ServiceGroupId}/customproperties", async (c, u) =>
        {
            var body = await SmpRestIo.ReadDocumentAsync(c, "customproperties", _options.Rest.MaxRequestBodySize);
            await serviceGroups.SetCustomPropertiesAsync(sg, body, u, c.RequestAborted);
            SmpRestIo.WriteStatus(c, StatusCodes.Status204NoContent);
        }),
        4 when put => Write("customproperties PUT", "/{ServiceGroupId}/customproperties/{PropertyType}/{PropertyName}", async (c, u) =>
        {
            var value = await ReadCustomPropertyValueAsync(c);
            await serviceGroups.SetCustomPropertyAsync(sg, s[2], s[3], value, u, c.RequestAborted);
            SmpRestIo.WriteStatus(c, StatusCodes.Status204NoContent);
        }),
        2 when delete => Write("customproperties DELETE", "/{ServiceGroupId}/customproperties", async (c, u) =>
        {
            var deleted = (await serviceGroups.DeleteCustomPropertiesAsync(sg, u, c.RequestAborted)).ToString(CultureInfo.InvariantCulture);
            await WriteTextOrAsync(c, deleted, () => new XElement("custompropertiesdeletion", new XAttribute("deleted", deleted)));
        }),
        3 when delete => Write("customproperty DELETE", "/{ServiceGroupId}/customproperties/{PropertyName}", async (c, u) =>
        {
            await serviceGroups.DeleteCustomPropertyAsync(sg, s[2], u, c.RequestAborted);
            SmpRestIo.WriteStatus(c, StatusCodes.Status204NoContent);
        }),
        _ => null,
    };

    // phoss-SMP has them as a plain text, which stays what a client gets that does not ask for XML or JSON
    private static async Task WriteTextOrAsync(HttpContext context, string text, Func<XElement> element)
    {
        var format = SmpRestIo.GetFormat(context, SmpRestFormat.Xml);
        if (SmpRestIo.PrefersText(context) || (format == SmpRestFormat.Xml && SmpRestIo.GetFormat(context, SmpRestFormat.Json) == SmpRestFormat.Json))
        {
            context.Response.Headers.Append(HeaderNames.Vary, HeaderNames.Accept);
            await SmpRestIo.WriteTextAsync(context, text);
            return;
        }

        await SmpRestIo.WriteDocumentAsync(context, new XDocument(element()));
    }

    private async Task<string> ReadCustomPropertyValueAsync(HttpContext context)
    {
        if (SmpRestIo.GetBodyFormat(context, SmpRestFormat.Xml) == SmpRestFormat.Xml)
        {
            // as phoss-SMP the text itself, whatever it is called; but for the element that the GET answers
            var bytes = await SmpRestIo.ReadBodyAsync(context, _options.Rest.MaxRequestBodySize);
            var text = Encoding.UTF8.GetString(bytes);
            if (!CustomPropertyRegex().IsMatch(text))
            {
                return text;
            }

            return GetValue(SmpXmlReader.Parse(bytes));
        }

        return GetValue(SmpXmlJson.ToXml("customproperty", await SmpRestIo.ReadJsonObjectAsync(context, _options.Rest.MaxRequestBodySize)));

        static string GetValue(XDocument document) => document.Root!.Attribute("value")?.Value ?? throw new SmpBadRequestException("The custom property has no 'value'");
    }

    [GeneratedRegex(@"^\uFEFF?\s*(<\?xml[^>]*>\s*)?<customproperty[\s/>]")]
    private static partial Regex CustomPropertyRegex();

    private Route? MatchAccessPoint(bool get, bool put, bool delete, bool post, IReadOnlyList<string> s)
    {
        if (get && s.Count == 2 && s[1] == "list")
        {
            return Admin("accesspoint list", "/accesspoint/list", false, async (c, u) => await SmpRestIo.WriteDocumentAsync(c, await accessPoints.GetAllAsync(u, c.RequestAborted)));
        }

        if (s.Count < 3 || s[1] != "name")
        {
            return null;
        }

        var name = s[2];
        return s.Count switch
        {
            3 when get => Admin("accesspoint GET", "/accesspoint/name/{AccessPointName}", false, async (c, u) => await SmpRestIo.WriteDocumentAsync(c, await accessPoints.GetAsync(name, u, c.RequestAborted))),
            3 when put => Admin("accesspoint PUT", "/accesspoint/name/{AccessPointName}", true, async (c, u) =>
                await SmpRestIo.WriteDocumentAsync(c, await accessPoints.CreateOrUpdateAsync(name, await SmpRestIo.ReadDocumentAsync(c, SmpAccessPointApi.ElementAccessPoint, _options.Rest.MaxRequestBodySize), u, c.RequestAborted))),
            3 when delete => Admin("accesspoint DELETE", "/accesspoint/name/{AccessPointName}", true, async (c, u) =>
            {
                await accessPoints.DeleteAsync(name, u, c.RequestAborted);
                SmpRestIo.WriteStatus(c, StatusCodes.Status200OK);
            }),
            4 when post && s[3] == "use-for-matching-endpoints" => Admin("accesspoint POST", "/accesspoint/name/{AccessPointName}/use-for-matching-endpoints", true, async (c, u) =>
                await SmpRestIo.WriteDocumentAsync(
                    c,
                    await accessPoints.UseForMatchingEndpointsAsync(name, SmpRestIo.GetBoolParameter(c, SmpAccessPointApi.ParamRequireSameUrl, true), u, c.RequestAborted))),
            _ => null,
        };
    }

    private Route? MatchMigration(bool get, bool put, IReadOnlyList<string> s)
    {
        var state = SmpMigrationApi.ParamState;
        return (s.Count, s.Count > 1 ? s[1] : null) switch
        {
            (2, "outbound" or "inbound") when get => Read("migrationList", "/migration/" + s[1], async (c, u) => await SmpRestIo.WriteDocumentAsync(
                c, await migrations.GetListAsync(s[1] == "inbound" ? ParticipantMigrationDirection.Inbound : ParticipantMigrationDirection.Outbound, c.Request.Query[state], u, c.RequestAborted))),
            (4, "outbound") when put && s[2] == "start" => Write("migrationOutboundStart", "/migration/outbound/start/{ServiceGroupId}", async (c, u) =>
                await SmpRestIo.WriteDocumentAsync(c, await migrations.StartOutboundAsync(s[3], SmpRestIo.GetBoolParameter(c, SmpMigrationApi.ParamRenew, false), u, c.RequestAborted))),
            (4, "outbound") when put && s[2] == "cancel" => Write("migrationOutboundCancel", "/migration/outbound/cancel/{ServiceGroupId}", async (c, u) =>
            {
                await migrations.CancelOutboundAsync(s[3], u, c.RequestAborted);
                SmpRestIo.WriteStatus(c, StatusCodes.Status200OK);
            }),
            (4, "outbound") when put && s[2] == "finalize" => Write("migrationOutboundFinalize", "/migration/outbound/finalize/{ServiceGroupId}", async (c, u) =>
            {
                await migrations.FinalizeOutboundAsync(s[3], u, c.RequestAborted);
                SmpRestIo.WriteStatus(c, StatusCodes.Status200OK);
            }),
            (2, "inbound") when put => Write("migrationInbound", "/migration/inbound", async (c, u) =>
                await SmpRestIo.WriteDocumentAsync(c, await migrations.MigrateInboundAsync(await SmpRestIo.ReadDocumentAsync(c, "migrationOutboundResponse", _options.Rest.MaxRequestBodySize), u, c.RequestAborted))),
            (4, "inbound") when put => Write("migrationInbound", "/migration/inbound/{ServiceGroupId}/{MigrationKey}", async (c, u) =>
                await SmpRestIo.WriteDocumentAsync(c, await migrations.MigrateInboundAsync(s[2], s[3], u, c.RequestAborted))),
            _ => null,
        };
    }

    // the format is in the path: xml is that of phoss-SMP, json the same file as JSON
    private Route? MatchExchange(bool get, bool put, IReadOnlyList<string> s)
    {
        if (get && s.Count >= 5 && s[1] == "export" && GetFormat(s[^2]) is { } format && s[^1] == "v1")
        {
            var end = $"/{s[^2]}/v1";
            return (s.Count, s[2]) switch
            {
                (5, "all") => Admin("exportAll", "/exchange/export/all" + end, false, (c, u) => exchange.ExportAllAsync(c, u, format)),
                (5, "outboundmigip") => Admin("exportOutboundMigrationInProcess", "/exchange/export/outboundmigip" + end, false, (c, u) => exchange.ExportOutboundMigrationsInProgressAsync(c, u, format)),
                (6, "byowner") => Read("exportByOwner", "/exchange/export/byowner/{UserId}" + end, (c, u) => exchange.ExportByOwnerAsync(c, s[3], u, format)),
                (6, "specific") => Read("exportSpecific", "/exchange/export/specific/{ServiceGroupId}" + end, (c, u) => exchange.ExportSpecificAsync(c, s[3], u, format)),
                _ => null,
            };
        }

        if (put && s.Count == 5 && s[1] == "import" && GetFormat(s[2]) is { } bodyFormat && s[3] == "v1")
        {
            return Admin("importServiceGroups", $"/exchange/import/{s[2]}/v1/{{UserId}}", true, async (c, u) =>
                await exchange.ImportAsync(c, s[4], await SmpRestIo.ReadDocumentAsync(c, SmpExchangeXml.ElementSmpData, _options.Rest.MaxImportBodySize, bodyFormat), u));
        }

        return null;

        static SmpRestFormat? GetFormat(string segment) => segment switch
        {
            "xml" => SmpRestFormat.Xml,
            "json" => SmpRestFormat.Json,
            _ => null,
        };
    }

    private Route Read(string name, string template, Func<HttpContext, SmpApiUser, Task> handler)
        => new(name, template, false, false, async c => await handler(c, await authenticator.AuthenticateAsync(c)));

    private Route Write(string name, string template, Func<HttpContext, SmpApiUser, Task> handler)
        => new(name, template, true, false, async c => await handler(c, await authenticator.AuthenticateAsync(c)));

    /// <summary>
    /// A route of administrators: the role is checked before the handler reads the body (an import may be large). Writes
    /// check the writable-API setting before.
    /// </summary>
    private Route Admin(string name, string template, bool isWrite, Func<HttpContext, SmpApiUser, Task> handler)
        => new(name, template, isWrite, false, async c =>
        {
            var user = await authenticator.AuthenticateAsync(c);
            if (!user.IsAdministrator)
            {
                throw new SmpUnauthorizedException($"User '{user.UserName}' is not an administrator and therefore not allowed to call '{name}'");
            }

            await handler(c, user);
        });

    private static Route Remote(string name, string template, string root, Func<HttpContext, Task<JsonObject>> handler) => new(name, template, false, true, async c =>
    {
        var json = await handler(c);
        await SmpRestIo.WriteObjectAsync(c, root, json, cacheControl: "public, max-age=3600");
    });

    private Route Public(string name, string template, Func<HttpContext, SmpApiUser?, Task> handler)
        => new(name, template, false, true, async c => await handler(c, await authenticator.TryAuthenticateAsync(c)));

    [LoggerMessage(Message = "[REST API] {Method} {Path} answered {Status}: {Reason}")]
    private partial void LogFailed(LogLevel level, string method, string path, int status, string reason, Exception? exception);

    private sealed record Route(string Name, string Template, bool IsWrite, bool IsPublic, Func<HttpContext, Task> Handler);
}
