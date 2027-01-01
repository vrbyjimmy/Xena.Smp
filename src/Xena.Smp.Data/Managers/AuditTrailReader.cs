// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Keeps the data of phoss-SMP and of its library ph-oton, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.EntityFrameworkCore;

namespace Xena.Smp.Data.Managers;

/// <summary>An entry of the audit trail.</summary>
/// <param name="Id">The ID; later entries have higher ones.</param>
/// <param name="DateTime">When it happened.</param>
/// <param name="UserId">Who did it; <c>$system$</c> without a login.</param>
/// <param name="Type"><c>create</c>, <c>modify</c>, <c>delete</c>, <c>undelete</c> or <c>execute</c>.</param>
/// <param name="Success">Whether it succeeded.</param>
/// <param name="Action">What was done: a JSON object <c>{"object type":[arguments]}</c>.</param>
public sealed record SmpAuditEntry(int Id, DateTimeOffset DateTime, string UserId, string Type, bool Success, string? Action);

/// <summary>What to look for in the audit trail; <c>null</c> = everything.</summary>
/// <param name="From">The first time.</param>
/// <param name="To">The time after the last one.</param>
/// <param name="UserId">The ID of the user.</param>
/// <param name="Type">The type.</param>
/// <param name="Success">Whether it succeeded.</param>
/// <param name="Text">A text in the action, ignoring case.</param>
public sealed record SmpAuditFilter(
    DateTimeOffset? From = null, DateTimeOffset? To = null, string? UserId = null, string? Type = null, bool? Success = null, string? Text = null);

/// <summary>Reads the audit trail (<c>smp_audit</c>), which <see cref="SmpDbAuditor"/> writes.</summary>
public sealed class AuditTrailReader(SmpManagerServices services)
{
    /// <summary>
    /// The newest entries of the filter with an ID below <paramref name="before"/>. The trail grows while it is read and
    /// can be long: the next page starts below the last ID of this one, and nothing counts the entries.
    /// </summary>
    public async Task<IReadOnlyList<SmpAuditEntry>> GetAsync(SmpAuditFilter filter, int? before, int take, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        await using var db = await services.CreateContextAsync(cancellationToken);
        var query = db.AuditItems.AsNoTracking();
        if (before is { } id)
        {
            query = query.Where(x => x.Id < id);
        }

        if (filter.From is { } from)
        {
            query = query.Where(x => x.DateTime >= from.ToUniversalTime());
        }

        if (filter.To is { } to)
        {
            query = query.Where(x => x.DateTime < to.ToUniversalTime());
        }

        if (!string.IsNullOrEmpty(filter.UserId))
        {
            query = query.Where(x => x.UserId == filter.UserId);
        }

        if (!string.IsNullOrEmpty(filter.Type))
        {
            query = query.Where(x => x.ActionType == filter.Type);
        }

        if (filter.Success is { } success)
        {
            query = query.Where(x => x.Success == success);
        }

        if (!string.IsNullOrWhiteSpace(filter.Text))
        {
            var text = filter.Text.Trim();
            query = query.Where(x => x.Action != null && x.Action.ToLower().Contains(EF.Parameter(text).ToLower()));
        }

        return await query.OrderByDescending(x => x.Id).Take(take)
            .Select(x => new SmpAuditEntry(x.Id, x.DateTime, x.UserId, x.ActionType, x.Success, x.Action)).ToListAsync(cancellationToken);
    }
}
