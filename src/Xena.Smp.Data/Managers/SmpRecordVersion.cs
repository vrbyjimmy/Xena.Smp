// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Security.Cryptography;
using System.Text.Json;

namespace Xena.Smp.Data.Managers;

/// <summary>
/// The version of what a form edits, a hash of its values: an outdated form must not undo what someone else has changed.
/// The concurrency stamps would not do, as each login changes them.
/// </summary>
public static class SmpRecordVersion
{
    /// <summary>The version of the values and of the IDs, whose order does not count.</summary>
    public static string Of(IEnumerable<string> ids, params IEnumerable<string?> values)
        => Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new[] { ids.Order(StringComparer.Ordinal), values })).AsSpan(0, 16));

    /// <summary>Refuses a change of an outdated version.</summary>
    /// <exception cref="SmpOutdatedException">The versions differ.</exception>
    public static void Check(string current, string expected)
    {
        if (current != expected)
        {
            throw new SmpOutdatedException("It was changed by someone else since you opened it. Load it again and repeat your change.");
        }
    }
}
