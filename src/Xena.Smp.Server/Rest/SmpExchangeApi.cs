// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Xena.Smp.Data;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Exchange;
using Xena.Smp.Extensions;
using Xena.Smp.Identifiers;
using Xena.Smp.Paging;
using Xena.Smp.Publishing;
using Xena.Smp.Server.PeppolDirectory;
using Xena.Smp.Server.Security;
using Xena.Smp.Server.Telemetry;

namespace Xena.Smp.Server.Rest;

/// <summary>
/// The export and import of service groups in the exchange XML version 1.0 (<c>/exchange/export/…/xml/v1</c> and
/// <c>/exchange/import/xml/v1/{user}</c> of phoss-SMP).
/// </summary>
public sealed partial class SmpExchangeApi(
    ServiceGroupManager serviceGroups,
    ServiceInformationManager serviceInformation,
    RedirectManager redirects,
    BusinessCardManager businessCards,
    ParticipantMigrationManager migrations,
    SmpServiceGroupApi serviceGroupApi,
    SmpDirectoryUpdater directoryUpdater,
    IDbContextFactory<SmpDbContext> contextFactory,
    IServiceScopeFactory scopeFactory,
    SmpJobRunner jobs,
    IOptions<SmpServerOptions> options,
    TimeProvider time,
    ILogger<SmpExchangeApi> logger)
{
    /// <summary>The query parameter that includes the business cards (default: when the Directory integration is enabled).</summary>
    public const string ParamIncludeBusinessCards = "include-business-cards";

    /// <summary>The query parameter that replaces existing service groups and business cards.</summary>
    public const string ParamOverwriteExisting = "overwrite-existing";

    /// <summary>The query parameter that only checks the file.</summary>
    public const string ParamDryRun = "dry-run";

    /// <summary>The version written into exports.</summary>
    public static readonly string SmpVersion = typeof(SmpExchangeApi).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    /// <summary>The type of the job of an export.</summary>
    public const string ExportJobType = "service-group-export";

    /// <summary>The type of the job of an import, or of the check of its file.</summary>
    public const string ImportJobType = "service-group-import";

    private const string ExportBusy = "Another Service Group export is already running. Please try again later";
    private const string ImportBusy = "Another Service Group import is already running. Please try again later";

    private enum Level
    {
        Info,
        Success,
        Warning,
        Error,
    }

    // ---- export

    /// <summary>Exports all service groups (<c>GET /exchange/export/all/xml/v1</c>); administrators only.</summary>
    public async Task ExportAllAsync(HttpContext context, SmpApiUser user)
    {
        RequireAdministrator(user, "export all service groups");
        await ExportLockedAsync(context, ct => serviceGroups.GetAllAsync(ct));
    }

    /// <summary>Exports the service groups of a user (<c>GET /exchange/export/byowner/{user}/xml/v1</c>).</summary>
    public async Task ExportByOwnerAsync(HttpContext context, string pathUserName, SmpApiUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        string ownerId;
        if (string.Equals(user.UserName, pathUserName, StringComparison.OrdinalIgnoreCase))
        {
            ownerId = user.Id;
        }
        else if (user.IsAdministrator)
        {
            ownerId = (await FindUserAsync(pathUserName))?.Id ?? throw new SmpNotFoundException($"The user '{pathUserName}' does not exist");
        }
        else
        {
            throw new SmpUnauthorizedException($"URL user '{pathUserName}' does not match HTTP Basic Auth user name '{user.UserName}'");
        }

        await ExportLockedAsync(context, ct => serviceGroups.GetAllOfOwnerAsync(ownerId, ct));
    }

    /// <summary>Exports one service group (<c>GET /exchange/export/specific/{sg}/xml/v1</c>); its owner or an administrator.</summary>
    public Task ExportSpecificAsync(HttpContext context, string pathServiceGroupId, SmpApiUser user)
        => ExportSpecificAsync(context, serviceGroupApi.ParseServiceGroupId(pathServiceGroupId), user);

    /// <inheritdoc cref="ExportSpecificAsync(HttpContext, string, SmpApiUser)"/>
    public async Task ExportSpecificAsync(HttpContext context, ParticipantIdentifier participantId, SmpApiUser user)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(participantId);
        ArgumentNullException.ThrowIfNull(user);
        var serviceGroup = await serviceGroups.GetAsync(participantId, context.RequestAborted)
            ?? throw SmpServiceGroupApi.UnknownServiceGroup(participantId.UriEncoded);
        if (!user.IsAdministrator && serviceGroup.OwnerId != user.Id)
        {
            throw new SmpUnauthorizedException($"User '{user.UserName}' does not own '{serviceGroup.Id}'");
        }

        await WriteExportAsync(context, [serviceGroup]);
    }

    /// <summary>
    /// Exports the service groups of the outbound participant migrations in progress
    /// (<c>GET /exchange/export/outboundmigip/xml/v1</c>); administrators only.
    /// </summary>
    public async Task ExportOutboundMigrationsInProgressAsync(HttpContext context, SmpApiUser user)
    {
        ArgumentNullException.ThrowIfNull(context);
        RequireAdministrator(user, "export the service groups of migrations");
        await WriteExportAsync(context, await GetOfOutboundMigrationsAsync(context.RequestAborted));
    }

    private async Task<IReadOnlyList<SmpServiceGroup>> GetOfOutboundMigrationsAsync(CancellationToken ct)
    {
        var page = await migrations.GetPageAsync(ParticipantMigrationDirection.Outbound, ParticipantMigrationState.InProgress, new PagingSpec(0, int.MaxValue), cancellationToken: ct);
        var list = new List<SmpServiceGroup>();
        foreach (var migration in page.Items)
        {
            if (await serviceGroups.GetAsync(migration.ParticipantId, ct) is { } serviceGroup)
            {
                list.Add(serviceGroup);
            }
            else
            {
                LogMigrationWithoutServiceGroup(SmpPublicApiMiddleware.LogEscape(migration.ParticipantId.UriEncoded));
            }
        }

        return list;
    }

    private async Task ExportLockedAsync(HttpContext context, Func<CancellationToken, Task<IReadOnlyList<SmpServiceGroup>>> select)
    {
        XDocument document;
        await using (await SmpClusterLock.TryAcquireAsync(contextFactory, SmpClusterLock.ServiceGroupExport, context.RequestAborted)
            ?? throw new SmpServiceUnavailableException(ExportBusy))
        {
            document = await CreateExportAsync(context, await select(context.RequestAborted));
        }

        // without the lock: a slow client must not block the exports of others
        await SmpRestIo.WriteXmlAsync(context, document);
    }

    // ---- export in the background

    /// <summary>Starts an export whose file is kept for all nodes, for an administrator. Returns the ID of the job.</summary>
    /// <param name="ownerId">Only the service groups of this owner; <c>null</c> = of all.</param>
    /// <param name="onlyOutboundMigrations">Only those that are being given to another SMP.</param>
    /// <param name="includeBusinessCards">Whether the business cards are in the file.</param>
    /// <param name="userId">Who starts it.</param>
    /// <param name="cancellationToken">Cancels the start.</param>
    /// <exception cref="SmpServiceUnavailableException">An export is running.</exception>
    public async Task<string> StartExportAsync(string? ownerId, bool onlyOutboundMigrations, bool includeBusinessCards, string userId, CancellationToken cancellationToken)
    {
        var owner = ownerId is null ? null : await FindUserAsync(ownerId) ?? throw new SmpBadRequestException("The owner does not exist");
        var description = owner is not null ? $"Export the service groups of {owner.UserName}"
            : onlyOutboundMigrations ? "Export the service groups that are being given to another SMP"
            : "Export all service groups";
        return await jobs.StartAsync(
            new SmpJob(ExportJobType, description, SmpClusterLock.ServiceGroupExport, ExportBusy, options.Value.Jobs.ExportRetentionDays, async ct =>
            {
                var selected = owner is not null ? await serviceGroups.GetAllOfOwnerAsync(owner.Id, ct)
                    : onlyOutboundMigrations ? await GetOfOutboundMigrationsAsync(ct)
                    : await serviceGroups.GetAllAsync(ct);
                var document = await CreateExportCoreAsync(includeBusinessCards, selected, ct);
                var count = document.Root!.Elements(SmpExchangeXml.ElementServiceGroup).Count();
                var cards = document.Root.Elements(SmpExchangeXml.ElementBusinessCard).Count();
                return new SmpJobOutcome(true, LongRunningJobManager.ResultXml, SmpExportFile.Create(document, count, cards).ToString(SaveOptions.DisableFormatting))
                {
                    Summary = string.Create(CultureInfo.InvariantCulture, $"{count} service groups, {cards} business cards"),
                };
            }),
            userId,
            cancellationToken);
    }

    // ---- export in the request

    private async Task WriteExportAsync(HttpContext context, IEnumerable<SmpServiceGroup> selected)
        => await SmpRestIo.WriteXmlAsync(context, await CreateExportAsync(context, selected));

    private Task<XDocument> CreateExportAsync(HttpContext context, IEnumerable<SmpServiceGroup> selected)
        => SmpTelemetry.TraceAsync("smp.export", async () =>
        {
            var ct = context.RequestAborted;
            return await CreateExportCoreAsync(SmpRestIo.GetBoolParameter(context, ParamIncludeBusinessCards, await serviceGroupApi.IsDirectoryIntegrationEnabledAsync(ct)), selected, ct);
        });

    private async Task<XDocument> CreateExportCoreAsync(bool includeBusinessCards, IEnumerable<SmpServiceGroup> selected, CancellationToken ct)
    {
        var sorted = selected.OrderBy(sg => sg.Id, StringComparer.Ordinal).ToList();
        var root = SmpExchangeXml.CreateRoot(SmpVersion);
        var exported = new List<SmpServiceGroup>();
        foreach (var serviceGroup in sorted)
        {
            // null: deleted since the list was read
            if (await serviceInformation.GetCompleteAsync(serviceGroup.ParticipantId, ct) is var (current, information, itsRedirects))
            {
                exported.Add(current);
                root.Add(SmpExchangeXml.WriteServiceGroup(current, information, itsRedirects));
            }
        }

        if (includeBusinessCards)
        {
            foreach (var serviceGroup in exported)
            {
                if (await businessCards.GetAsync(serviceGroup.ParticipantId, ct) is { } card)
                {
                    root.Add(SmpExchangeXml.WriteBusinessCard(card));
                }
            }
        }

        return new XDocument(root);
    }

    // ---- import

    /// <summary>
    /// Imports an exchange file (<c>PUT /exchange/import/xml/v1/{user}</c>); administrators only. Service groups
    /// whose stored owner does not exist get the user of the path. Answers a report as JSON or, when the client
    /// prefers it, as XML.
    /// </summary>
    public async Task ImportAsync(HttpContext context, string pathUserName, XDocument body, SmpApiUser user)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(body);
        RequireAdministrator(user, "import service groups");
        var ct = context.RequestAborted;
        var (root, defaultOwner) = await CheckImportAsync(pathUserName, body);

        var overwrite = SmpRestIo.GetBoolParameter(context, ParamOverwriteExisting, false);
        var dryRun = SmpRestIo.GetBoolParameter(context, ParamDryRun, false);
        var started = serviceGroupApi.TimeZone.Convert(time.GetUtcNow());
        var watch = Stopwatch.StartNew();
        var report = new ImportReport(time, serviceGroupApi.TimeZone);

        // one import at a time in the cluster, so that two imports of the same data do not mix
        // the others are not queued: each would hold a connection of PgBouncer and its file in memory
        await using (await SmpClusterLock.TryAcquireAsync(contextFactory, SmpClusterLock.ServiceGroupImport, ct)
            ?? throw new SmpServiceUnavailableException(ImportBusy))
        {
            // a client that goes away does not stop an import halfway
            await SmpTelemetry.TraceAsync("smp.import", async () =>
            {
                await ImportCoreAsync(root, overwrite, dryRun, defaultOwner, report, CancellationToken.None);
                return true;
            });
        }

        watch.Stop();
        var asXml = PrefersXml(context.Request.Headers.Accept.ToString());
        if (asXml)
        {
            await SmpRestIo.WriteXmlAsync(context, report.ToXml(started, overwrite, dryRun, defaultOwner, watch.ElapsedMilliseconds));
        }
        else
        {
            await SmpRestIo.WriteJsonAsync(context, report.ToJson(started, overwrite, dryRun, defaultOwner, watch.ElapsedMilliseconds));
        }
    }

    /// <summary>
    /// Starts an import in the background, for an administrator. Its result is the report as XML, which
    /// <see cref="ReadImportReport"/> reads. Returns the ID of the job.
    /// </summary>
    /// <exception cref="SmpBadRequestException">It is no exchange file, or the owner does not exist.</exception>
    /// <exception cref="SmpServiceUnavailableException">An import is running.</exception>
    public async Task<string> StartImportAsync(string defaultOwnerId, XDocument body, bool overwrite, bool dryRun, string userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var (root, defaultOwner) = await CheckImportAsync(defaultOwnerId, body);
        return await jobs.StartAsync(
            new SmpJob(ImportJobType, dryRun ? "Check a file of service groups" : "Import service groups", SmpClusterLock.ServiceGroupImport, ImportBusy, options.Value.Jobs.ImportRetentionDays, async ct =>
            {
                var started = serviceGroupApi.TimeZone.Convert(time.GetUtcNow());
                var watch = Stopwatch.StartNew();
                var report = new ImportReport(time, serviceGroupApi.TimeZone);
                try
                {
                    await ImportCoreAsync(root, overwrite, dryRun, defaultOwner, report, ct);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    // what was done until now stays, so the report has to tell it
                    report.Error(null, "The import was stopped before its end: " + (ex is OperationCanceledException ? "the server stops" : Reason(ex)));
                }

                return new SmpJobOutcome(
                    !report.ContainsError, LongRunningJobManager.ResultXml, report.ToXml(started, overwrite, dryRun, defaultOwner, watch.ElapsedMilliseconds).ToString(SaveOptions.DisableFormatting));
            }),
            userId,
            cancellationToken);
    }

    /// <summary>The report of an import of <see cref="StartImportAsync"/> in the JSON of the REST API.</summary>
    public static JsonObject ReadImportReport(SmpJobResult job)
    {
        ArgumentNullException.ThrowIfNull(job);

        // it ended without a report
        var root = job.ResultType == LongRunningJobManager.ResultXml ? XElement.Parse(job.Result)
            : new XElement("importresult", new XElement("action", new XAttribute("datetime", job.End), new XAttribute("level", "error"), new XElement("message", job.Result)));
        var settings = root.Element("settings");
        return new JsonObject
        {
            ["settings"] = new JsonObject
            {
                ["overwriteExisting"] = settings?.Attribute("overwriteExisting")?.Value == "true",
                ["dryRun"] = settings?.Attribute("dryRun")?.Value == "true",
                ["defaultOwnerID"] = settings?.Attribute("defaultOwnerID")?.Value,
                ["defaultOwnerLoginName"] = settings?.Attribute("defaultOwnerLoginName")?.Value,
            },
            ["actions"] = new JsonArray([.. root.Elements("action").Select(a => new JsonObject
            {
                ["datetime"] = a.Attribute("datetime")?.Value,
                ["level"] = a.Attribute("level")?.Value,
                ["participantID"] = a.Attribute("participantID")?.Value,
                ["message"] = a.Element("message")?.Value,
            })]),
        };
    }

    private async Task<(XElement Root, SmpUser DefaultOwner)> CheckImportAsync(string defaultOwner, XDocument body)
    {
        var owner = await FindUserAsync(defaultOwner) ?? throw new SmpBadRequestException($"The user ID or login name '{defaultOwner}' does not exist");
        return body.Root is { } root && root.Name == SmpExchangeXml.ElementSmpData && root.Attribute(SmpExchangeXml.AttrVersion)?.Value == SmpExchangeXml.Version10
            ? (root, owner)
            : throw new SmpBadRequestException("The provided payload is not an XML file version 1.0");
    }

    /// <summary>Whether the Accept header prefers XML over JSON (JSON when it names neither).</summary>
    public static bool PrefersXml(string? accept)
    {
        if (string.IsNullOrWhiteSpace(accept) || !MediaTypeHeaderValue.TryParseList([accept], out var types))
        {
            return false;
        }

        double Quality(params string[] names) => types
            .Where(t => names.Contains(t.MediaType.Value, StringComparer.OrdinalIgnoreCase))
            .Select(t => t.Quality ?? 1.0)
            .DefaultIfEmpty(-1)
            .Max();
        var xml = Quality("application/xml", "text/xml");
        var json = Quality("application/json");
        return xml > json;
    }

    private async Task ImportCoreAsync(XElement root, bool overwrite, bool dryRun, SmpUser defaultOwner, ImportReport report, CancellationToken ct)
    {
        var directoryEnabled = await serviceGroupApi.IsDirectoryIntegrationEnabledAsync(ct);
        report.Info($"Starting {(dryRun ? "dry run " : string.Empty)}import of Service Groups from XML v1.0, overwrite is {(overwrite ? "enabled" : "disabled")}");
        var existingServiceGroups = (await serviceGroups.GetAllAsync(ct)).Select(sg => sg.Id).ToHashSet(StringComparer.Ordinal);
        var existingBusinessCards = (await businessCards.GetAllIdsAsync(ct)).ToHashSet(StringComparer.Ordinal);
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);

        // ---- analysis
        var toImport = new Dictionary<string, SmpExchangeServiceGroup>(StringComparer.Ordinal);
        var toDelete = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in root.Elements(SmpExchangeXml.ElementServiceGroup))
        {
            var ownerId = await ResolveOwnerAsync(SmpExchangeXml.GetStoredOwnerId(element), defaultOwner, owners, report);
            SmpExchangeServiceGroup imported;
            try
            {
                imported = SmpExchangeXml.ReadServiceGroup(element, serviceGroupApi.Identifiers, _ => ownerId, serviceGroupApi.TimeZone);
            }
            catch (Exception ex) when (ex is FormatException or InvalidOperationException or ArgumentException)
            {
                report.Error(null, "Error parsing Service Group - will ignore it: " + ex.Message);
                continue;
            }

            var id = imported.ServiceGroup.Id;
            var contained = existingServiceGroups.Contains(id);
            if (contained && !overwrite)
            {
                report.Warning(id, "Ignoring already existing Service Group");
                continue;
            }

            if (toImport.ContainsKey(id))
            {
                report.Error(id, $"The Service Group with ID '{id}' is already contained in the file. Will overwrite the previous definition.");
            }

            // a document type has either one redirect or one service information (phoss-SMP can hold both)
            var redirectOf = imported.Redirects.GroupBy(r => r.DocumentTypeId).ToDictionary(g => g.Key, g => g.Last());
            var informationOf = imported.ServiceInformation.Where(i => !redirectOf.ContainsKey(i.DocumentTypeId)).GroupBy(i => i.DocumentTypeId).ToDictionary(g => g.Key, g => g.Last());
            foreach (var info in imported.ServiceInformation.Where(i => informationOf.GetValueOrDefault(i.DocumentTypeId) != i))
            {
                report.Warning(id, $"A Service Information of '{info.DocumentTypeId.UriEncoded}' is ignored because the file has {(redirectOf.ContainsKey(info.DocumentTypeId) ? "a Redirect" : "a later Service Information")} of the same document type");
            }

            foreach (var redirect in imported.Redirects.Where(r => redirectOf[r.DocumentTypeId] != r))
            {
                report.Warning(id, $"A Redirect of '{redirect.DocumentTypeId.UriEncoded}' is ignored because the file has a later Redirect of the same document type");
            }

            imported = imported with { ServiceInformation = [.. informationOf.Values], Redirects = [.. redirectOf.Values] };
            toImport[id] = imported;
            if (contained)
            {
                toDelete.Add(id);
            }

            // found now, not after the old data is deleted
            if ((FindExtensionError(imported.ServiceGroup.Extensions) ?? await serviceGroups.FindErrorAsync(imported.ServiceGroup, ct)) is { } groupError)
            {
                report.Error(id, "The Service Group can not be saved: " + groupError);
            }

            foreach (var info in imported.ServiceInformation)
            {
                if ((FindEndpointError(info) ?? await serviceInformation.FindErrorAsync(info, ct)) is { } error)
                {
                    report.Error(id, $"The Service Information of '{info.DocumentTypeId.UriEncoded}' can not be saved: {error}");
                }

                if (HasOverlappingEndpoints(info))
                {
                    report.Warning(id, $"The Service Information of '{info.DocumentTypeId.UriEncoded}' has several endpoints of one process and transport profile that are valid at the same time");
                }
            }

            foreach (var redirect in imported.Redirects)
            {
                if ((SmpServiceGroupApi.FindRedirectError(redirect.TargetHref, redirect.Certificate) ?? FindExtensionError(redirect.Extensions)
                    ?? await redirects.FindErrorAsync(redirect, ct)) is { } error)
                {
                    report.Error(id, $"The Redirect of '{redirect.DocumentTypeId.UriEncoded}' can not be saved: {error}");
                }
            }

            report.Success(id, contained ? "Will overwrite Service Group - all existing Service Information and Redirects of it will be replaced" : "Will import Service Group");
            report.Info(id, $"Read {imported.ServiceInformation.Count} Service Information and {imported.Redirects.Count} Redirect element(s) of Service Group");
        }

        var cardsToImport = new Dictionary<string, SmpBusinessCard>(StringComparer.Ordinal);
        var cardsToDelete = new HashSet<string>(StringComparer.Ordinal);
        if (directoryEnabled)
        {
            foreach (var element in root.Elements(SmpExchangeXml.ElementBusinessCard))
            {
                SmpBusinessCard card;
                try
                {
                    card = SmpExchangeXml.ReadBusinessCard(element, serviceGroupApi.Identifiers);
                }
                catch (Exception ex) when (ex is FormatException or InvalidOperationException or ArgumentException)
                {
                    report.Error(null, "Failed to read Business Card: " + ex.Message);
                    continue;
                }

                var contained = existingBusinessCards.Contains(card.Id);
                if (contained && !overwrite)
                {
                    report.Warning(card.Id, $"Ignoring already existing Business Card '{card.Id}'");
                    continue;
                }

                if (!existingServiceGroups.Contains(card.Id) && !toImport.ContainsKey(card.Id))
                {
                    report.Error(card.Id, "Business Card contains an invalid/unknown Service Group!");
                }

                if (await businessCards.FindErrorAsync(card, ct) is { } error)
                {
                    report.Error(card.Id, "The Business Card can not be saved: " + error);
                }

                if (cardsToImport.ContainsKey(card.Id))
                {
                    report.Error(card.Id, "The Business Card already contained in the file. Will overwrite the previous definition.");
                }

                cardsToImport[card.Id] = card;
                if (contained)
                {
                    cardsToDelete.Add(card.Id);
                }

                report.Success(card.Id, $"Will {(contained ? "overwrite" : "import")} Business Card");
            }
        }
        else if (root.Elements(SmpExchangeXml.ElementBusinessCard).Any())
        {
            report.Warning(null, "The Business Cards of the file are ignored because the Peppol Directory integration is disabled; existing ones stay.");
        }

        if (toImport.Count == 0 && cardsToImport.Count == 0)
        {
            report.Warning(null, directoryEnabled ? "Found neither a Service Group nor a Business Card to import." : "Found no Service Group to import.");
            return;
        }

        if (report.ContainsError)
        {
            report.Error(null, "Nothing will be imported because of the previous errors.");
            return;
        }

        if (dryRun)
        {
            report.Info(
                $"Dry run: would import {toImport.Count - toDelete.Count} and overwrite {toDelete.Count} Service Groups"
                + (directoryEnabled ? $", import {cardsToImport.Count - cardsToDelete.Count} and overwrite {cardsToDelete.Count} Business Cards" : string.Empty));
            report.Info("Dry run: nothing was changed");
            return;
        }

        // ---- the import
        foreach (var (id, imported) in toImport)
        {
            var sg = imported.ServiceGroup;
            var overwritten = toDelete.Contains(id);

            // one transaction with everything below the service group: when it fails, the old data stays as it was, and
            // nothing of a new one stays, so that the import can be repeated
            cardsToImport.Remove(id, out var card);
            try
            {
                if (overwritten)
                {
                    await serviceGroups.ReplaceAsync(sg, imported.ServiceInformation, imported.Redirects, card, ct);
                    if (card is null)
                    {
                        // a business card that stays shows the replaced document types
                        await directoryUpdater.UpdateAsync(sg.ParticipantId);
                    }
                }
                else
                {
                    await serviceGroups.CreateCompleteAsync(sg, imported.ServiceInformation, imported.Redirects, card, true, ct);
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException && !ct.IsCancellationRequested)
            {
                report.Error(id, (overwritten ? "Error overwriting the Service Group, it stays as it was: " : "Error creating the new Service Group: ") + Reason(ex), "create-servicegroup");
                continue;
            }

            if (overwritten)
            {
                report.Success(id, "Successfully deleted Service Group", "delete-servicegroup");
            }

            report.Success(id, "Successfully created Service Group", "create-servicegroup");
            foreach (var _ in imported.ServiceInformation)
            {
                report.Success(id, "Successfully created Service Information", "create-serviceinfo");
            }

            foreach (var _ in imported.Redirects)
            {
                report.Success(id, "Successfully created Redirect", "create-redirect");
            }

            if (card is not null)
            {
                ReportCard(id);
            }
        }

        // the cards of service groups that are not in the file
        foreach (var (id, card) in cardsToImport)
        {
            try
            {
                await businessCards.CreateOrUpdateAsync(card, true, ct);
                ReportCard(id);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException && !ct.IsCancellationRequested)
            {
                report.Error(id, "Failed to create Business Card: " + Reason(ex), "create-business-card");
            }
        }

        void ReportCard(string id)
        {
            if (cardsToDelete.Contains(id))
            {
                report.Success(id, "Successfully deleted Business Card", "delete-business-card");
            }

            report.Success(id, "Successfully created Business Card", "create-business-card");
        }
    }

    /// <summary>The checks of an endpoint by the PUT of the REST API: senders could not deliver to any other.</summary>
    private static string? FindEndpointError(SmpServiceInformation info)
    {
        if ((FindExtensionError(info.Extensions) ?? info.Processes.Select(p => FindExtensionError(p.Extensions)).FirstOrDefault(e => e is not null)) is { } extensionError)
        {
            return extensionError;
        }

        foreach (var endpoint in info.Processes.SelectMany(p => p.Endpoints))
        {
            if (FindExtensionError(endpoint.Extensions) is { } endpointExtensionError)
            {
                return endpointExtensionError;
            }

            if (!SmpBulkChangeApi.IsValidUrl(endpoint.EndpointReference))
            {
                return $"the endpoint reference URL '{endpoint.EndpointReference}' is missing or invalid";
            }

            if (string.IsNullOrWhiteSpace(endpoint.Certificate))
            {
                return "an endpoint has no certificate";
            }

            if (SmpBulkChangeApi.GetCertificateError(endpoint.Certificate) is { } error)
            {
                return "the certificate of an endpoint is invalid: " + error;
            }
        }

        return null;
    }

    // deeper XML could be saved, but the answer with it not be signed
    private static string? FindExtensionError(SmpExtensionList extensions)
        => extensions.Depth > SmpXmlReader.MaxExtensionDepth ? $"an extension is nested deeper than {SmpXmlReader.MaxExtensionDepth} levels" : null;

    private static bool HasOverlappingEndpoints(SmpServiceInformation info)
        => info.Processes.SelectMany(p => p.Endpoints.GroupBy(e => e.TransportProfile)).Any(g =>
        {
            var list = g.ToList();
            return list.Where((a, i) => list.Skip(i + 1).Any(b => SmpServiceGroupApi.Overlaps(a, b))).Any();
        });

    /// <summary>What the report says: the reason of an unexpected failure is only in the log.</summary>
    private string Reason(Exception ex)
    {
        if (ex is SmpServerException)
        {
            return ex.Message;
        }

        LogStepFailed(ex);
        return "an internal error, see the log";
    }

    private async Task<string> ResolveOwnerAsync(string? storedOwnerId, SmpUser defaultOwner, Dictionary<string, string> cache, ImportReport report)
    {
        var key = storedOwnerId ?? string.Empty;
        if (cache.TryGetValue(key, out var known))
        {
            return known;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<SmpUser>>();
        var owner = string.IsNullOrEmpty(storedOwnerId) ? null : await users.FindByIdAsync(storedOwnerId) ?? await users.FindByNameAsync(storedOwnerId);
        if (owner is null)
        {
            report.Warning(null, $"Failed to resolve stored owner '{storedOwnerId}' - using default owner '{defaultOwner.Id}'");
            owner = defaultOwner;
        }

        cache[key] = owner.Id;
        return owner.Id;
    }

    private async Task<SmpUser?> FindUserAsync(string idOrUserName)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<SmpUser>>();
        return await users.FindByIdAsync(idOrUserName) ?? await users.FindByNameAsync(idOrUserName);
    }

    private static void RequireAdministrator(SmpApiUser user, string action)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!user.IsAdministrator)
        {
            throw new SmpUnauthorizedException($"User '{user.UserName}' is not an administrator and therefore not allowed to {action}");
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "[REST API] A step of the import failed")]
    private partial void LogStepFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "[REST API] Failed to resolve the participant '{ParticipantId}' of a migration to a Service Group")]
    private partial void LogMigrationWithoutServiceGroup(string participantId);

    /// <summary>The report of an import (<c>ImportActionItem</c> and <c>ImportSummary</c> of phoss-SMP).</summary>
    private sealed class ImportReport(TimeProvider time, SmpTimeZone zone)
    {
        private readonly List<(DateTimeOffset Time, Level Level, string? ParticipantId, string Message)> _actions = [];
        private readonly SortedDictionary<string, (int Success, int Error)> _summary = new(StringComparer.Ordinal);

        public bool ContainsError => _actions.Exists(a => a.Level == Level.Error);

        public void Info(string message) => Add(Level.Info, null, message, null);

        public void Info(string? participantId, string message) => Add(Level.Info, participantId, message, null);

        public void Success(string? participantId, string message, string? action = null) => Add(Level.Success, participantId, message, action);

        public void Warning(string? participantId, string message) => Add(Level.Warning, participantId, message, null);

        public void Error(string? participantId, string message, string? action = null) => Add(Level.Error, participantId, message, action);

        public XDocument ToXml(DateTimeOffset started, bool overwrite, bool dryRun, SmpUser defaultOwner, long millis)
        {
            var root = new XElement(
                "importResult",
                new XAttribute("version", "1"),
                new XAttribute("importStartDateTime", SmpExchangeXml.FormatDateTime(started)),
                new XElement(
                    "settings",
                    new XAttribute("overwriteExisting", overwrite ? "true" : "false"),
                    new XAttribute("dryRun", dryRun ? "true" : "false"),
                    new XAttribute("defaultOwnerID", defaultOwner.Id),
                    new XAttribute("defaultOwnerLoginName", defaultOwner.UserName ?? string.Empty)));
            foreach (var action in _actions)
            {
                root.Add(new XElement(
                    "action",
                    new XAttribute("datetime", SmpExchangeXml.FormatDateTime(action.Time)),
                    new XAttribute("level", LevelName(action.Level)),
                    action.ParticipantId is null ? null : new XAttribute("participantID", action.ParticipantId),
                    new XElement("message", action.Message)));
            }

            var summary = new XElement("summary", new XAttribute("durationMillis", millis.ToString(CultureInfo.InvariantCulture)));
            foreach (var (level, count) in LevelCounts())
            {
                summary.Add(new XElement("errorlevel", new XAttribute("id", level), new XAttribute("count", count.ToString(CultureInfo.InvariantCulture))));
            }

            foreach (var (id, (success, error)) in _summary)
            {
                summary.Add(new XElement(
                    "action",
                    new XAttribute("id", id),
                    new XAttribute("success", success.ToString(CultureInfo.InvariantCulture)),
                    new XAttribute("error", error.ToString(CultureInfo.InvariantCulture))));
            }

            root.Add(summary);
            return new XDocument(root);
        }

        public JsonObject ToJson(DateTimeOffset started, bool overwrite, bool dryRun, SmpUser defaultOwner, long millis)
        {
            var actions = new JsonArray();
            foreach (var action in _actions)
            {
                var item = new JsonObject
                {
                    ["datetime"] = zone.ToLocal(action.Time).ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture),
                    ["level"] = LevelName(action.Level),
                };
                if (action.ParticipantId is not null)
                {
                    item["participantID"] = action.ParticipantId;
                }

                item["message"] = action.Message;
                actions.Add(item);
            }

            var levels = new JsonArray();
            foreach (var (level, count) in LevelCounts())
            {
                levels.Add(new JsonObject { ["id"] = level, ["count"] = count });
            }

            var summaryActions = new JsonArray();
            foreach (var (id, (success, error)) in _summary)
            {
                summaryActions.Add(new JsonObject { ["id"] = id, ["success"] = success, ["error"] = error });
            }

            return new JsonObject
            {
                ["version"] = "1",
                ["importStartDateTime"] = SmpExchangeXml.FormatDateTime(started),
                ["settings"] = new JsonObject
                {
                    ["overwriteExisting"] = overwrite,
                    ["dryRun"] = dryRun,
                    ["defaultOwnerID"] = defaultOwner.Id,
                    ["defaultOwnerLoginName"] = defaultOwner.UserName,
                },
                ["actions"] = actions,
                ["summary"] = new JsonObject { ["durationMillis"] = millis, ["errorlevels"] = levels, ["actions"] = summaryActions },
            };
        }

        private static string LevelName(Level level) => level switch
        {
            Level.Error => "error",
            Level.Warning => "warning",
            _ => "info",
        };

        private IEnumerable<(string Level, int Count)> LevelCounts()
            => _actions.GroupBy(a => LevelName(a.Level)).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => (g.Key, g.Count()));

        private void Add(Level level, string? participantId, string message, string? action)
        {
            _actions.Add((zone.Convert(time.GetUtcNow()), level, participantId, message));
            if (action is not null)
            {
                var (success, error) = _summary.GetValueOrDefault(action);
                _summary[action] = level == Level.Error ? (success, error + 1) : (success + 1, error);
            }
        }
    }
}
