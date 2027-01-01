// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.EntityFrameworkCore;

namespace Xena.Smp.Data;

/// <summary>Checks rows against the lengths of their columns without saving them.</summary>
internal static class SmpRowChecker
{
    /// <summary>Why the row, or one below it, can not be saved, or <c>null</c>. The context must not be used to save afterwards.</summary>
    public static string? FindError(SmpDbContext db, object row)
    {
        db.Add(row);
        foreach (var entry in db.ChangeTracker.Entries())
        {
            foreach (var property in entry.Properties)
            {
                // PostgreSQL counts characters, not UTF-16 units
                if (property.Metadata.GetMaxLength() is { } max && property.CurrentValue is string text && text.Length > max && text.EnumerateRunes().Count() > max)
                {
                    return $"The value of '{property.Metadata.Name}' may have at most {max} characters";
                }
            }
        }

        return null;
    }
}
