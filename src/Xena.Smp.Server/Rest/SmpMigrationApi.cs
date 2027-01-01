// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Xena.Smp.Data;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Exchange;
using Xena.Smp.Identifiers;
using Xena.Smp.Server.Security;
using Xena.Smp.Server.PeppolDirectory;
using Xena.Smp.Server.Sml;
using Xena.Smp.Sml;

namespace Xena.Smp.Server.Rest;

/// <summary>What was done after the SML has assigned a participant to this SMP.</summary>
/// <param name="ServiceGroupCreated">Whether its service group was created.</param>
/// <param name="ServiceGroupReady">Whether there is a service group: created now, or there before.</param>
/// <param name="MigrationCreated">Whether the migration was recorded.</param>
/// <param name="OutboundMigrationFinalized">Whether the migration away from this SMP was ended; <c>null</c> when there was none.</param>
public sealed record SmpInboundMigrationResult(bool ServiceGroupCreated, bool ServiceGroupReady, bool MigrationCreated, bool? OutboundMigrationFinalized)
{
    /// <summary>Whether all was done.</summary>
    public bool Success => ServiceGroupReady && MigrationCreated && OutboundMigrationFinalized != false;
}

/// <summary>
/// The migration of participants between SMPs (<c>/migration/outbound/…</c> and <c>/migration/inbound…</c> of
/// phoss-SMP). The SMP that gives a participant away gets a migration key from the SML, hands it over, and removes the
/// service group once the other SMP has taken the participant.
/// </summary>
/// <remarks>
/// phoss-SMP lets every user migrate the participants of all others and shows all keys. Here only the owner of the
/// service group and administrators may.
/// </remarks>
public sealed partial class SmpMigrationApi(
    ServiceGroupManager serviceGroups,
    ParticipantMigrationManager migrations,
    SmpServiceGroupApi serviceGroupApi,
    SmlConnector connector,
    SmpDirectoryUpdater directoryUpdater,
    IDbContextFactory<SmpDbContext> contextFactory,
    ILogger<SmpMigrationApi> logger)
{
    /// <summary>The query parameter that replaces the key of a migration in progress.</summary>
    public const string ParamRenew = "renew";

    /// <summary>The query parameter that selects the state of listed migrations.</summary>
    public const string ParamState = "state";

    private const string ElementParticipantId = "participantID";
    private const string ElementMigrationKey = "migrationKey";
    private const string MigratePurpose = "no participant can be migrated";

    /// <summary>The migrations of a direction (<c>GET /migration/{direction}[?state=…]</c>): of an administrator all, else those of own service groups.</summary>
    public async Task<XDocument> GetListAsync(ParticipantMigrationDirection direction, string? stateId, SmpApiUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ParticipantMigrationState? state = null;
        if (!string.IsNullOrWhiteSpace(stateId))
        {
            state = ParticipantMigrationIds.StateFromId(stateId.Trim())
                ?? throw new SmpBadRequestException($"The migration state '{stateId}' is invalid. Allowed values are 'inprogress', 'cancelled' and 'migrated'");
        }

        var list = await migrations.GetAllAsync(direction, state, user.IsAdministrator ? null : user.Id, cancellationToken);
        return new XDocument(new XElement(
            "migrationList",
            new XAttribute("direction", direction.GetId()),
            state is { } s ? new XAttribute("state", s.GetId()) : null,
            new XAttribute("count", list.Count.ToString(CultureInfo.InvariantCulture)),
            list.Select(m => new XElement(
                "migration",
                new XAttribute("id", m.Id),
                new XAttribute("state", m.State.GetId()),
                new XElement(ElementParticipantId, m.ParticipantId.UriEncoded),
                new XElement("initiationDateTime", SmpExchangeXml.FormatDateTime(m.InitiationDateTime)),
                new XElement(ElementMigrationKey, m.MigrationKey)))));
    }

    /// <summary>
    /// Starts to give a participant away (<c>PUT /migration/outbound/start/{sg}</c>): the SML gets a new migration key,
    /// which is in the answer. With <paramref name="renew"/> it replaces that of a migration in progress.
    /// </summary>
    public async Task<XDocument> StartOutboundAsync(string pathServiceGroupId, bool renew, SmpApiUser user, CancellationToken cancellationToken)
    {
        var participantId = serviceGroupApi.ParseServiceGroupId(pathServiceGroupId);
        return new XDocument(new XElement(
            "migrationOutboundResponse",
            new XAttribute("success", "true"),
            new XElement(ElementParticipantId, participantId.UriEncoded),
            new XElement(ElementMigrationKey, await StartOutboundAsync(participantId, renew, user, cancellationToken))));
    }

    /// <summary>Starts to give a participant away and returns the migration key.</summary>
    /// <inheritdoc cref="StartOutboundAsync(string, bool, SmpApiUser, CancellationToken)"/>
    public async Task<string> StartOutboundAsync(ParticipantIdentifier participantId, bool renew, SmpApiUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        using var slot = await connector.EnterAsync(cancellationToken);
        var sml = await connector.ConnectAsync(MigratePurpose, cancellationToken);
        await using var clusterLock = await LockAsync(participantId, cancellationToken);
        if (!await VerifyOwnerOrAdministratorAsync(participantId, user, cancellationToken))
        {
            throw new SmpBadRequestException($"The Service Group '{participantId.UriEncoded}' does not exist");
        }

        if (!renew && await migrations.ContainsOutboundInProgressAsync(participantId, cancellationToken))
        {
            throw new SmpBadRequestException(
                $"The outbound Participant Migration of the Service Group '{participantId.UriEncoded}' is already in progress. Use the query parameter '{ParamRenew}=true' to create a new migration key and invalidate the existing one.");
        }

        // from here on nothing may be cancelled: the SML and the database have to agree
        cancellationToken.ThrowIfCancellationRequested();
        var key = SmlMigrationKey.Create();
        try
        {
            await sml.Client.PrepareMigrationAsync(sml.SmpId, participantId, key, CancellationToken.None);
        }
        catch (SmlException ex)
        {
            throw new SmpSmlException($"Failed to call prepareToMigrate on SML for Service Group '{participantId.UriEncoded}' - {ex.Message}", ex);
        }

        await migrations.ReplaceOutboundAsync(participantId, key, CancellationToken.None);
        LogDone("Started the outbound", participantId.UriEncoded);
        return key;
    }

    /// <summary>Takes a migration in progress back (<c>PUT /migration/outbound/cancel/{sg}</c>), in the SML too.</summary>
    public Task CancelOutboundAsync(string pathServiceGroupId, SmpApiUser user, CancellationToken cancellationToken)
        => CancelOutboundAsync(serviceGroupApi.ParseServiceGroupId(pathServiceGroupId), user, cancellationToken);

    /// <inheritdoc cref="CancelOutboundAsync(string, SmpApiUser, CancellationToken)"/>
    public async Task CancelOutboundAsync(ParticipantIdentifier participantId, SmpApiUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        using var slot = await connector.EnterAsync(cancellationToken);
        var sml = await connector.ConnectAsync("no participant migration can be cancelled", cancellationToken);
        await using var clusterLock = await LockAsync(participantId, cancellationToken);
        await VerifyOwnerOrAdministratorAsync(participantId, user, cancellationToken);
        var migration = await GetInProgressAsync(participantId, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await sml.Client.CancelMigrationAsync(sml.SmpId, participantId, CancellationToken.None);
        }
        catch (SmlException ex) when (ex.IsCancelMigrationUnsupported)
        {
            throw new SmpSmlException(
                $"Failed to call cancelMigration on SML for Service Group '{participantId.UriEncoded}'. The SML does not support cancelling a prepared participant migration. This requires DomiSML 5.1 or later."
                + $" The Participant Migration stays in progress. To invalidate the migration key handed over to the target SMP, call 'PUT /migration/outbound/start/{participantId.UriEncoded}?{ParamRenew}=true' instead.",
                ex);
        }
        catch (SmlException ex)
        {
            throw new SmpSmlException($"Failed to call cancelMigration on SML for Service Group '{participantId.UriEncoded}' - {ex.Message}", ex);
        }

        await migrations.SetStateAsync(migration.Id, ParticipantMigrationState.Cancelled, CancellationToken.None);
        LogDone("Cancelled the outbound", participantId.UriEncoded);
    }

    /// <summary>
    /// Ends a migration after the other SMP has taken the participant (<c>PUT /migration/outbound/finalize/{sg}</c>): the
    /// service group is deleted here, but not in the SML, where it is the other SMP's.
    /// </summary>
    public Task FinalizeOutboundAsync(string pathServiceGroupId, SmpApiUser user, CancellationToken cancellationToken)
        => FinalizeOutboundAsync(serviceGroupApi.ParseServiceGroupId(pathServiceGroupId), user, cancellationToken);

    /// <inheritdoc cref="FinalizeOutboundAsync(string, SmpApiUser, CancellationToken)"/>
    public async Task FinalizeOutboundAsync(ParticipantIdentifier participantId, SmpApiUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        ArgumentNullException.ThrowIfNull(user);
        using var slot = await connector.EnterAsync(cancellationToken);
        await using var clusterLock = await LockAsync(participantId, cancellationToken);
        await VerifyOwnerOrAdministratorAsync(participantId, user, cancellationToken);
        await GetInProgressAsync(participantId, cancellationToken);
        using var ownerGuard = user.IsAdministrator ? null : SmpOwnerGuard.Require(user.Id);

        // the record of the migration goes with the service group, in one transaction
        if (await serviceGroups.DeleteAsync(participantId, false, false, cancellationToken))
        {
            await directoryUpdater.MovedAsync(participantId);
        }

        LogDone("Finalized the outbound", participantId.UriEncoded);
    }

    /// <summary>Takes a participant over by the XML of the SMP that gives it away (<c>PUT /migration/inbound</c>).</summary>
    public Task<XDocument> MigrateInboundAsync(XDocument body, SmpApiUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        string Get(string name) => body.Root?.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value is { } text && !string.IsNullOrWhiteSpace(text)
            ? text.Trim()
            : throw new SmpBadRequestException($"The XML payload is missing the '{name}' element content.");
        return MigrateInboundAsync(Get(ElementParticipantId), Get(ElementMigrationKey), user, cancellationToken);
    }

    /// <summary>
    /// Takes a participant over (<c>PUT /migration/inbound/{sg}/{key}</c>): the SML checks the key and assigns the
    /// participant to this SMP, then the service group is created for the user.
    /// </summary>
    public async Task<XDocument> MigrateInboundAsync(string serviceGroupId, string migrationKey, SmpApiUser user, CancellationToken cancellationToken)
    {
        var result = await MigrateInboundAsync(serviceGroupApi.ParseServiceGroupId(serviceGroupId), migrationKey, user, cancellationToken);
        return new XDocument(new XElement(
            "migrationInboundResponse",
            new XAttribute("success", result.Success),
            new XAttribute("serviceGroupCreated", result.ServiceGroupCreated),
            new XAttribute("migrationCreated", result.MigrationCreated),
            result.OutboundMigrationFinalized is { } finalized ? new XAttribute("outboundMigrationFinalized", finalized) : null));
    }

    /// <summary>Takes a participant over and returns which steps were done.</summary>
    /// <inheritdoc cref="MigrateInboundAsync(string, string, SmpApiUser, CancellationToken)"/>
    public async Task<SmpInboundMigrationResult> MigrateInboundAsync(ParticipantIdentifier participantId, string migrationKey, SmpApiUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        ArgumentNullException.ThrowIfNull(user);
        using var slot = await connector.EnterAsync(cancellationToken);
        var sml = await connector.ConnectAsync(MigratePurpose, cancellationToken);
        await using var clusterLock = await LockAsync(participantId, cancellationToken);

        // a participant can also be migrated from this SMP to this SMP: the service group stays, the outbound migration ends
        SmpParticipantMigration? outbound = null;
        if (await serviceGroups.ContainsAsync(participantId, cancellationToken))
        {
            outbound = await migrations.GetOutboundInProgressAsync(participantId, cancellationToken)
                ?? throw new SmpBadRequestException($"The Service Group '{participantId.UriEncoded}' already exists.");
            await VerifyOwnerOrAdministratorAsync(participantId, user, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await sml.Client.CompleteMigrationAsync(sml.SmpId, participantId, migrationKey, CancellationToken.None);
        }
        catch (SmlException ex)
        {
            throw new SmpSmlException(
                $"Failed to confirm the migration for participant '{participantId.UriEncoded}' in SML, hence the migration failed. Please check the participant identifier and the migration key. - {ex.Message}"
                + (ex.Kind == SmlErrorKind.Communication
                    ? ". It is not known whether the SML did it; if the key is refused when you try again, create the Service Group with 'create-in-sml=false'"
                    : string.Empty),
                ex);
        }

        // the SML has moved the participant: each of the next steps is tried, and the answer tells which one failed
        var serviceGroupReady = outbound is not null
            || await TryAsync("create the service group", participantId, () => serviceGroups.CreateAsync(user.Id, participantId, null, null, false, CancellationToken.None));
        var migrationCreated = await TryAsync("record the migration", participantId, () => migrations.CreateInboundAsync(participantId, migrationKey, CancellationToken.None));
        var outboundFinalized = outbound is null
            || await TryAsync("finalize the outbound migration", participantId, () => migrations.SetStateAsync(outbound.Id, ParticipantMigrationState.Migrated, CancellationToken.None));
        LogDone("Performed the inbound", participantId.UriEncoded);
        return new SmpInboundMigrationResult(serviceGroupReady && outbound is null, serviceGroupReady, migrationCreated, outbound is null ? null : outboundFinalized);
    }

    private async Task<bool> TryAsync(string step, ParticipantIdentifier participantId, Func<Task> work)
    {
        try
        {
            await work();
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            LogStepFailed(ex, step, participantId.UriEncoded);
            return false;
        }
    }

    private async Task<SmpClusterLock> LockAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken)
        => await SmpClusterLock.TryAcquireAsync(contextFactory, SmpClusterLock.ParticipantMigration(participantId), cancellationToken)
            ?? throw new SmpServiceUnavailableException("Another migration call of this participant is running. Please try again later");

    /// <summary>Whether the service group exists; throws when it is another's.</summary>
    private async Task<bool> VerifyOwnerOrAdministratorAsync(ParticipantIdentifier participantId, SmpApiUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var serviceGroup = await serviceGroups.GetAsync(participantId, cancellationToken);
        return serviceGroup is null || user.IsAdministrator || serviceGroup.OwnerId == user.Id
            ? serviceGroup is not null
            : throw new SmpUnauthorizedException($"User '{user.UserName}' does not own '{serviceGroup.Id}'");
    }

    private async Task<SmpParticipantMigration> GetInProgressAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken)
        => await migrations.GetOutboundInProgressAsync(participantId, cancellationToken)
            ?? throw new SmpBadRequestException($"Failed to resolve outbound Participant Migration for Service Group ID '{participantId.UriEncoded}'");

    [LoggerMessage(Level = LogLevel.Information, Message = "{Done} migration of the participant '{Participant}'")]
    private partial void LogDone(string done, string participant);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to {Step} after the SML has moved the participant '{Participant}' to this SMP")]
    private partial void LogStepFailed(Exception exception, string step, string participant);
}
