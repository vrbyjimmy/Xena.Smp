// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Ports the JDBC managers of phoss-smp-backend-sql, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.EntityFrameworkCore;
using Xena.Smp.Audit;
using Xena.Smp.Data.Entities;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Paging;

namespace Xena.Smp.Data.Managers;

/// <summary>Reads and changes migrations of participants between SMPs.</summary>
public sealed class ParticipantMigrationManager(SmpManagerServices services)
{
    /// <summary>Sort column: the participant identifier (the default).</summary>
    public const string ColumnParticipantId = "participantid";

    /// <summary>Sort column: the start of the migration.</summary>
    public const string ColumnInitiationDateTime = "initiationdt";

    /// <summary>Sort column: the migration key.</summary>
    public const string ColumnMigrationKey = "migrationkey";

    /// <summary>Records a migration to another SMP; it starts in progress.</summary>
    public Task<SmpParticipantMigration> CreateOutboundAsync(ParticipantIdentifier participantId, string migrationKey, CancellationToken cancellationToken = default)
        => CreateAsync(ParticipantMigrationDirection.Outbound, ParticipantMigrationState.InProgress, participantId, migrationKey, cancellationToken);

    /// <summary>
    /// Records a migration to another SMP in place of one that is in progress: the SML knows only the last key.
    /// </summary>
    /// <exception cref="SmpNotFoundException">The service group does not exist (any more).</exception>
    public async Task<SmpParticipantMigration> ReplaceOutboundAsync(ParticipantIdentifier participantId, string migrationKey, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        ArgumentException.ThrowIfNullOrEmpty(migrationKey);
        var pid = participantId.UriEncoded;
        var migration = NewMigration(ParticipantMigrationDirection.Outbound, ParticipantMigrationState.InProgress, participantId, migrationKey);
        await using (var db = await services.CreateContextAsync(cancellationToken))
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            if (!await services.LockServiceGroupAsync(db, participantId, cancellationToken))
            {
                throw new SmpNotFoundException($"The service group with ID {pid} does not exist!");
            }

            await Filter(db.ParticipantMigrations, ParticipantMigrationDirection.Outbound, ParticipantMigrationState.InProgress).Where(x => x.ParticipantId == pid).ExecuteDeleteAsync(cancellationToken);
            db.ParticipantMigrations.Add(ToRow(migration));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(CancellationToken.None);
        }

        await AuditCreatedAsync(migration);
        return migration;
    }

    /// <summary>The outbound migration of the participant that is in progress, or <c>null</c>.</summary>
    public async Task<SmpParticipantMigration?> GetOutboundInProgressAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        var pid = participantId.UriEncoded;
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await Filter(db.ParticipantMigrations.AsNoTracking(), ParticipantMigrationDirection.Outbound, ParticipantMigrationState.InProgress)
            .Where(x => x.ParticipantId == pid).OrderByDescending(x => x.InitiationDateTime).FirstOrDefaultAsync(cancellationToken) is { } row ? ToDomain(row) : null;
    }

    /// <summary>The migrations of a direction and state (<c>null</c> = all) by participant; with an owner only those of the service groups of the owner.</summary>
    public async Task<IReadOnlyList<SmpParticipantMigration>> GetAllAsync(
        ParticipantMigrationDirection direction, ParticipantMigrationState? state, string? ownerId, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var query = OfOwner(db, Filter(db.ParticipantMigrations.AsNoTracking(), direction, state), ownerId);
        return (await query.OrderBy(x => x.ParticipantId).ThenBy(x => x.InitiationDateTime).ThenBy(x => x.Id).ToListAsync(cancellationToken)).ConvertAll(ToDomain);
    }

    /// <summary>Records a migration to this SMP; it is done at once.</summary>
    public Task<SmpParticipantMigration> CreateInboundAsync(ParticipantIdentifier participantId, string migrationKey, CancellationToken cancellationToken = default)
        => CreateAsync(ParticipantMigrationDirection.Inbound, ParticipantMigrationState.Migrated, participantId, migrationKey, cancellationToken);

    /// <summary>Changes the state of a migration. Returns whether it is there.</summary>
    public async Task<bool> SetStateAsync(string id, ParticipantMigrationState state, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var stateId = state.GetId();
        var found = await db.ParticipantMigrations.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.State, stateId), cancellationToken) > 0;
        await services.Auditor.AuditAsync(AuditActionType.Modify, found, AuditObjectTypes.ParticipantMigration, "set-migration-state", id, stateId);
        return found;
    }

    /// <summary>Deletes a migration. Returns whether it was there.</summary>
    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var deleted = await db.ParticipantMigrations.Where(x => x.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;
        await services.Auditor.AuditAsync(AuditActionType.Delete, deleted, AuditObjectTypes.ParticipantMigration, id);
        return deleted;
    }

    /// <summary>The migration of the ID, or <c>null</c>.</summary>
    public async Task<SmpParticipantMigration?> GetAsync(string? id, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.ParticipantMigrations.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken) is { } row ? ToDomain(row) : null;
    }

    /// <summary>Whether an outbound migration of the participant is in progress.</summary>
    public Task<bool> ContainsOutboundInProgressAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default)
        => ContainsAsync(ParticipantMigrationDirection.Outbound, ParticipantMigrationState.InProgress, participantId, cancellationToken);

    /// <summary>Whether the participant was migrated to this SMP.</summary>
    public Task<bool> ContainsInboundAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default)
        => ContainsAsync(ParticipantMigrationDirection.Inbound, null, participantId, cancellationToken);

    /// <summary>
    /// One page of the migrations of a direction, and of a state when one is given, whose participant or migration key
    /// contains the search text (ignoring case). With an owner only those of the service groups of the owner.
    /// </summary>
    public async Task<PagedResult<SmpParticipantMigration>> GetPageAsync(
        ParticipantMigrationDirection direction,
        ParticipantMigrationState? state,
        PagingSpec paging,
        string? searchText = null,
        string? ownerId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var query = OfOwner(db, Filter(db.ParticipantMigrations.AsNoTracking(), direction, state), ownerId);
        if (QueryHelper.ContainsPattern(searchText) is { } pattern)
        {
            query = query.Where(x => EF.Functions.ILike(x.ParticipantId, pattern, QueryHelper.Escape) || EF.Functions.ILike(x.MigrationKey, pattern, QueryHelper.Escape));
        }

        var total = await query.LongCountAsync(cancellationToken);
        if (paging.IsEmptyPage || total == 0)
        {
            return new PagedResult<SmpParticipantMigration>([], total);
        }

        var ordered = (paging.SortColumn, paging.Descending) switch
        {
            (ColumnInitiationDateTime, false) => query.OrderBy(x => x.InitiationDateTime),
            (ColumnInitiationDateTime, true) => query.OrderByDescending(x => x.InitiationDateTime),
            (ColumnMigrationKey, false) => query.OrderBy(x => x.MigrationKey),
            (ColumnMigrationKey, true) => query.OrderByDescending(x => x.MigrationKey),
            (_, true) => query.OrderByDescending(x => x.ParticipantId),
            _ => query.OrderBy(x => x.ParticipantId),
        };
        var rows = await ordered.ThenBy(x => x.Id).Skip(paging.Skip).Take(paging.Take).ToListAsync(cancellationToken);
        return new PagedResult<SmpParticipantMigration>(rows.ConvertAll(ToDomain), total);
    }

    private async Task<SmpParticipantMigration> CreateAsync(
        ParticipantMigrationDirection direction,
        ParticipantMigrationState state,
        ParticipantIdentifier participantId,
        string migrationKey,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        ArgumentException.ThrowIfNullOrEmpty(migrationKey);
        var migration = NewMigration(direction, state, participantId, migrationKey);
        await using var db = await services.CreateContextAsync(cancellationToken);
        db.ParticipantMigrations.Add(ToRow(migration));
        await db.SaveChangesAsync(cancellationToken);
        await AuditCreatedAsync(migration);
        return migration;
    }

    private SmpParticipantMigration NewMigration(ParticipantMigrationDirection direction, ParticipantMigrationState state, ParticipantIdentifier participantId, string migrationKey)
        => new(Guid.NewGuid().ToString(), direction, state, participantId, services.UtcNow, migrationKey);

    private static ParticipantMigrationRow ToRow(SmpParticipantMigration migration) => new()
    {
        Id = migration.Id,
        Direction = migration.Direction.GetId(),
        State = migration.State.GetId(),
        ParticipantId = migration.ParticipantId.UriEncoded,
        InitiationDateTime = migration.InitiationDateTime,
        MigrationKey = migration.MigrationKey,
    };

    private Task AuditCreatedAsync(SmpParticipantMigration migration) => services.Auditor.AuditAsync(
        AuditActionType.Create, true, AuditObjectTypes.ParticipantMigration, migration.Id, migration.Direction.GetId(), migration.ParticipantId.UriEncoded, migration.InitiationDateTime);

    private async Task<bool> ContainsAsync(ParticipantMigrationDirection direction, ParticipantMigrationState? state, ParticipantIdentifier participantId, CancellationToken cancellationToken)
    {
        var pid = participantId.UriEncoded;
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await Filter(db.ParticipantMigrations, direction, state).AnyAsync(x => x.ParticipantId == pid, cancellationToken);
    }

    private static IQueryable<ParticipantMigrationRow> Filter(IQueryable<ParticipantMigrationRow> query, ParticipantMigrationDirection direction, ParticipantMigrationState? state)
    {
        var directionId = direction.GetId();
        query = query.Where(x => x.Direction == directionId);
        if (state is { } s)
        {
            var stateId = s.GetId();
            query = query.Where(x => x.State == stateId);
        }

        return query;
    }

    private static IQueryable<ParticipantMigrationRow> OfOwner(SmpDbContext db, IQueryable<ParticipantMigrationRow> query, string? ownerId)
        => ownerId is null
            ? query
            : query.Where(x => db.Ownerships.Any(o => o.UserName == ownerId && o.ParticipantScheme + SmpIdentifierHelper.UrlSchemeValueSeparator + o.ParticipantValue == x.ParticipantId));

    private static SmpParticipantMigration ToDomain(ParticipantMigrationRow row) => new(
        row.Id,
        ParticipantMigrationIds.DirectionFromId(row.Direction) ?? throw new InvalidOperationException($"Unknown migration direction '{row.Direction}'"),
        ParticipantMigrationIds.StateFromId(row.State) ?? throw new InvalidOperationException($"Unknown migration state '{row.State}'"),
        SmpIdentifierHelper.ParseParticipant(row.ParticipantId) ?? throw new InvalidOperationException($"Invalid participant identifier '{row.ParticipantId}'"),
        row.InitiationDateTime,
        row.MigrationKey);
}
