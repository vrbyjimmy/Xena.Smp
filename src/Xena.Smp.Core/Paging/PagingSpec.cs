// Xena.Smp - .NET port of phoss-SMP. Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

namespace Xena.Smp.Paging;

/// <summary>
/// One page of a list: rows to skip and take, the column to sort by (the ID of a column of the list, e.g.
/// <c>participantid</c>) and the direction.
/// </summary>
/// <param name="Skip">Rows to skip, at least 0.</param>
/// <param name="Take">Rows to take; 0 is an empty page.</param>
/// <param name="SortColumn">The ID of the sort column, or <c>null</c> for the default order of the list.</param>
/// <param name="Descending">Whether to sort descending.</param>
public sealed record PagingSpec(int Skip, int Take, string? SortColumn = null, bool Descending = false)
{
    /// <summary>Whether the page holds no row.</summary>
    public bool IsEmptyPage => Take <= 0;

    /// <summary>The page of the zero-based index.</summary>
    public static PagingSpec OfPage(int pageIndex, int pageSize, string? sortColumn = null, bool descending = false)
        => new((int)Math.Clamp((long)pageIndex * pageSize, 0, int.MaxValue), pageSize, sortColumn, descending);
}

/// <summary>A page of results with the total count of all matching rows.</summary>
/// <typeparam name="T">The row type.</typeparam>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, long TotalCount);
