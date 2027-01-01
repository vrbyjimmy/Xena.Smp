// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Xena.Smp.Data.Managers;
using Xena.Smp.Data.Security;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Paging;
using Xena.Smp.Server.Rest;
using Xena.Smp.Server.Security;
using Xena.Smp.Server.Sml;
using Xena.Smp.Sml;

namespace Xena.Smp.Server.Administration;

/// <summary>The participant to give away.</summary>
public sealed record OutboundMigrationRequest(string ServiceGroupId);

/// <summary>A participant to take over, and the key from the SMP that gives it away.</summary>
public sealed record InboundMigrationRequest(IdentifierRequest Participant, string? MigrationKey);

/// <summary>A migration.</summary>
public sealed record MigrationResponse(
    string Id, ParticipantMigrationDirection Direction, ParticipantMigrationState State, string ParticipantId, DateTimeOffset InitiationDateTime, string MigrationKey);

/// <summary>The service groups to check in the DNS.</summary>
public sealed record DnsCheckRequest(IReadOnlyList<string> ServiceGroupIds);

/// <summary>What the DNS says about a participant.</summary>
public sealed record DnsCheckResponse(string ServiceGroupId, DnsCheckState State, string DnsName, string? SmpUrl, string? Error);

/// <summary>The migration of participants between SMPs: as by the REST API, of own service groups, or of all for administrators. Besides the check of participants in the DNS.</summary>
internal static class SmpMigrationEndpoints
{
    // of one page of a list, and of the column: after the SML has moved the participant it would be too late
    private const int MaxDnsChecks = 100;
    private const int MigrationKeyMaxLength = 45;

    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapGet("/migrations", async (
            SmpEnumParameter<ParticipantMigrationDirection> direction, SmpEnumParameter<ParticipantMigrationState>? state, string? search, int? skip, int? take, string? sort, bool? descending,
            ParticipantMigrationManager manager, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        {
            var current = GetApiUser(user);
            var page = await manager.GetPageAsync(
                direction.Value, state?.Value, SmpUserEndpoints.GetPaging(skip, take) with { SortColumn = sort, Descending = descending ?? false }, search, current.IsAdministrator ? null : current.Id, cancellationToken);
            return new PagedResult<MigrationResponse>([.. page.Items.Select(ToResponse)], page.TotalCount);
        });

        api.MapPost("/migrations/outbound", async (
            OutboundMigrationRequest request, SmpFormReader forms, SmpMigrationApi migrations, ParticipantMigrationManager manager, ServiceGroupManager serviceGroups, ClaimsPrincipal user,
            CancellationToken cancellationToken) =>
        {
            var errors = new SmpFormErrors();
            var participant = await SmpEndpointEndpoints.ReadServiceGroupAsync(request.ServiceGroupId, forms, serviceGroups, errors, cancellationToken);
            if (participant is not null && await manager.ContainsOutboundInProgressAsync(participant, cancellationToken))
            {
                errors.Add("serviceGroupId", "InProgress", "A migration of this service group is in progress already. If you need another key, renew it there.");
            }

            errors.ThrowIfAny();
            await migrations.StartOutboundAsync(participant!, false, GetApiUser(user), cancellationToken);
            return TypedResults.Created((string?)null, await GetInProgressAsync(participant!, manager, cancellationToken));
        });

        api.MapPost("/migrations/{id}/renew", async (string id, SmpMigrationApi migrations, ParticipantMigrationManager manager, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        {
            var participant = (await ReadOutboundAsync(id, manager, cancellationToken)).ParticipantId;
            await migrations.StartOutboundAsync(participant, true, GetApiUser(user), cancellationToken);
            return await GetInProgressAsync(participant, manager, cancellationToken);
        });
        api.MapPost("/migrations/{id}/cancel", async (string id, SmpMigrationApi migrations, ParticipantMigrationManager manager, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        {
            var participant = (await ReadOutboundAsync(id, manager, cancellationToken)).ParticipantId;
            try
            {
                await migrations.CancelOutboundAsync(participant, GetApiUser(user), cancellationToken);
            }
            catch (SmpSmlException ex) when (ex.InnerException is SmlException { IsCancelMigrationUnsupported: true })
            {
                throw new SmpAdminException(
                    StatusCodes.Status409Conflict,
                    "CancelUnsupported",
                    "The SML does not support cancelling a migration (that needs DomiSML 5.1 or later), so it stays in progress. To make the key that was handed over useless, renew it.");
            }

            return TypedResults.NoContent();
        });
        api.MapPost("/migrations/{id}/finalize", async (string id, SmpMigrationApi migrations, ParticipantMigrationManager manager, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        {
            await migrations.FinalizeOutboundAsync((await ReadOutboundAsync(id, manager, cancellationToken)).ParticipantId, GetApiUser(user), cancellationToken);
            return TypedResults.NoContent();
        });

        // the record alone: the SML is not told, as in phoss-SMP
        api.MapDelete("/migrations/{id}", async (string id, ParticipantMigrationManager manager, ServiceGroupManager serviceGroups, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        {
            var migration = await manager.GetAsync(id, cancellationToken) ?? throw NoMigration();
            var current = GetApiUser(user);
            if (!current.IsAdministrator && (await serviceGroups.GetAsync(migration.ParticipantId, cancellationToken))?.OwnerId != current.Id)
            {
                throw new SmpUnauthorizedException($"The service group '{migration.ParticipantId.UriEncoded}' is another user's");
            }

            return await manager.DeleteAsync(id, cancellationToken) ? TypedResults.NoContent() : throw NoMigration();
        });

        api.MapPost("/migrations/inbound", async (InboundMigrationRequest request, SmpFormReader forms, SmpMigrationApi migrations, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        {
            var errors = new SmpFormErrors();
            var participant = forms.ReadParticipant(request.Participant, "participant", errors);
            var key = SmpFormReader.ReadRequired(request.MigrationKey, "migrationKey", "The migration key", errors);
            if (key.Length > MigrationKeyMaxLength)
            {
                errors.Add("migrationKey", "TooLong", $"The migration key may have at most {MigrationKeyMaxLength} characters");
            }

            errors.ThrowIfAny();
            try
            {
                return await migrations.MigrateInboundAsync(participant!, key, GetApiUser(user), cancellationToken);
            }
            catch (SmpSmlException ex) when (ex.InnerException is SmlException { Kind: SmlErrorKind.Communication } cause)
            {
                throw new SmpAdminException(
                    StatusCodes.Status500InternalServerError,
                    "SmlUncertain",
                    $"The SML did not answer, so it is not known whether it has assigned the participant to this SMP ({cause.Message}). Try again; if the key is refused then, create the service group by hand, without registering it in the SML.");
            }
        });

        api.MapPost("/dns-check", async (DnsCheckRequest request, SmpFormReader forms, SmpDnsChecker checker, CancellationToken cancellationToken) =>
        {
            if (request.ServiceGroupIds.Count is 0 or > MaxDnsChecks)
            {
                throw new SmpBadRequestException($"Between 1 and {MaxDnsChecks} service groups can be checked at once");
            }

            return (await checker.CheckAsync([.. request.ServiceGroupIds.Select(forms.ParseParticipant)], cancellationToken))
                .Select(e => new DnsCheckResponse(e.ParticipantId.UriEncoded, e.State, e.DnsName, e.SmpUrl, e.Error));
        });
    }

    /// <summary>The user as the REST API knows one.</summary>
    public static SmpApiUser GetApiUser(ClaimsPrincipal user)
        => new(user.FindFirstValue(ClaimTypes.NameIdentifier)!, user.Identity?.Name ?? string.Empty, user.IsInRole(SmpRoles.AdministratorId));

    private static SmpNotFoundException NoMigration() => new("The migration does not exist");

    private static MigrationResponse ToResponse(SmpParticipantMigration m) => new(m.Id, m.Direction, m.State, m.ParticipantId.UriEncoded, m.InitiationDateTime, m.MigrationKey);

    private static async Task<MigrationResponse> GetInProgressAsync(ParticipantIdentifier participant, ParticipantMigrationManager manager, CancellationToken cancellationToken)
        => ToResponse(await manager.GetOutboundInProgressAsync(participant, cancellationToken) ?? throw NoMigration());

    private static async Task<SmpParticipantMigration> ReadOutboundAsync(string id, ParticipantMigrationManager manager, CancellationToken cancellationToken)
    {
        var migration = await manager.GetAsync(id, cancellationToken) ?? throw NoMigration();
        return migration is { Direction: ParticipantMigrationDirection.Outbound, State: ParticipantMigrationState.InProgress }
            ? migration
            : throw new SmpConflictException("The migration is not in progress any more");
    }
}
