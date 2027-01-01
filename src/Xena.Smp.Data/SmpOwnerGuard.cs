// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

namespace Xena.Smp.Data;

/// <summary>
/// Makes every change of a service group in the current call check its owner inside the transaction, after the lock of the
/// service group. A check before the change alone could be out of date when the change starts.
/// </summary>
public static class SmpOwnerGuard
{
    private static readonly AsyncLocal<string?> RequiredOwner = new();

    /// <summary>The user who must own a service group that is changed, or <c>null</c>.</summary>
    internal static string? RequiredOwnerId => RequiredOwner.Value;

    /// <summary>Requires the owner until the result is disposed; a change of another's service group throws <see cref="SmpUnauthorizedException"/>.</summary>
    public static IDisposable Require(string ownerId)
    {
        ArgumentException.ThrowIfNullOrEmpty(ownerId);
        var scope = new Scope(RequiredOwner.Value);
        RequiredOwner.Value = ownerId;
        return scope;
    }

    private sealed class Scope(string? previous) : IDisposable
    {
        public void Dispose() => RequiredOwner.Value = previous;
    }
}
