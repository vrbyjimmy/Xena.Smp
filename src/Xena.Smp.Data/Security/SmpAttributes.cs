// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Keeps the formats of phoss-SMP and of its libraries ph-oton and ph-commons, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Text.Json.Nodes;
using Xena.Smp.Extensions;

namespace Xena.Smp.Data.Security;

/// <summary>
/// The column <c>attrs</c> of the security tables: a JSON object with text values. What phoss-SMP has no column for is
/// kept there; attributes of others stay as they are.
/// </summary>
public static class SmpAttributes
{
    /// <summary>User: changes with everything that ends the logins of the user (ASP.NET Core Identity).</summary>
    public const string SecurityStamp = "xena-security-stamp";

    /// <summary>User, role: changes with every change of it (ASP.NET Core Identity).</summary>
    public const string ConcurrencyStamp = "xena-concurrency-stamp";

    /// <summary>User: the end of its lockout.</summary>
    public const string LockoutEnd = "xena-lockout-end";

    /// <summary>API token: its last use.</summary>
    public const string LastUsed = "xena-last-used";

    /// <summary>The value of an attribute, or <c>null</c>.</summary>
    public static string? Get(string? attributes, string name)
        => SmpJson.TryParse(attributes) is JsonObject json ? SmpJson.GetString(json, name) : null;

    /// <summary>The attributes with one changed, or removed for <c>null</c>; <c>null</c> when none is left.</summary>
    public static string? Set(string? attributes, string name, string? value)
    {
        var json = SmpJson.TryParse(attributes) as JsonObject ?? [];
        if (value is null)
        {
            json.Remove(name);
        }
        else
        {
            json[name] = value;
        }

        return json.Count == 0 ? null : json.ToJsonString(SmpJson.Options);
    }

    /// <summary>A list of IDs as phoss-SMP stores it: a JSON array, <c>null</c> when it is empty.</summary>
    internal static string? IdsToString(IReadOnlyCollection<string> ids)
        => ids.Count == 0 ? null : new JsonArray([.. ids.Select(id => (JsonNode?)JsonValue.Create(id))]).ToJsonString(SmpJson.Options);

    /// <summary>Reads a list of IDs.</summary>
    internal static List<string> ParseIds(string? ids)
        => SmpJson.TryParse(ids) is JsonArray json
            ? [.. json.OfType<JsonValue>().Select(v => v.TryGetValue<string>(out var id) ? id : null).OfType<string>().Distinct(StringComparer.Ordinal)]
            : [];
}
