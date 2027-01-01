// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Keeps the formats of phoss-SMP and of its libraries ph-oton and ph-commons, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Xena.Smp.Extensions;

namespace Xena.Smp.Data.Security;

/// <summary>The current access token of an API token.</summary>
/// <param name="Token">The token itself (phoss-SMP), or its hash with <see cref="SmpAccessTokens.HashMarker"/>.</param>
/// <param name="NotBefore">The start of its validity.</param>
/// <param name="NotAfter">The end of its validity, or <c>null</c>.</param>
/// <param name="Revoked">Whether it was revoked.</param>
/// <param name="RevocationDateTime">When it was revoked.</param>
internal sealed record SmpAccessToken(string Token, DateTimeOffset NotBefore, DateTimeOffset? NotAfter, bool Revoked, DateTimeOffset? RevocationDateTime);

/// <summary>
/// The column <c>accesstokens</c> of <c>smp_secusertoken</c>: a JSON array of access tokens, of which only the last one
/// counts. phoss-SMP stores the token itself. A token made here is stored as its SHA-256 hash with a marker in front;
/// both kinds are accepted.
/// </summary>
public static class SmpAccessTokens
{
    /// <summary>The start of the field <c>token</c> when it holds the SHA-256 hash of the token (lower-case hex).</summary>
    public const string HashMarker = "{SHA-256}";

    private const string DateFormat = "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF";

    /// <summary>The stored form of a token text.</summary>
    public static string Hash(string secret) => HashMarker + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    /// <summary>The column of a new API token.</summary>
    internal static string Create(string secret, DateTimeOffset now, DateTimeOffset? notAfter, SmpTimeZone zone)
    {
        // phoss-SMP can not read an end before the start
        var token = new JsonObject { ["token"] = Hash(secret), ["notbefore"] = ToText(notAfter < now ? notAfter.Value : now, zone) };
        if (notAfter is { } end)
        {
            token["notafter"] = ToText(end, zone);
        }

        token["revocation"] = new JsonObject { ["revoked"] = false };
        return new JsonArray(token).ToJsonString(SmpJson.Options);
    }

    /// <summary>The current access token, or <c>null</c> when there is none that can be read.</summary>
    internal static SmpAccessToken? GetCurrent(string? accessTokens, SmpTimeZone zone)
    {
        if (SmpJson.TryParse(accessTokens) is not JsonArray { Count: > 0 } list || list[^1] is not JsonObject json
            || SmpJson.GetString(json, "token") is not { Length: > 0 } token
            || ParseDate(SmpJson.GetString(json, "notbefore"), zone) is not { } notBefore)
        {
            return null;
        }

        var notAfterText = SmpJson.GetString(json, "notafter");
        var notAfter = ParseDate(notAfterText, zone);
        if (notAfterText is not null && notAfter is null)
        {
            // never valid for ever by mistake
            return null;
        }

        var revocation = json["revocation"] as JsonObject;
        var revoked = revocation is null || SmpJson.GetString(revocation, "revoked") != "false";
        return new SmpAccessToken(token, notBefore, notAfter, revoked, revocation is null ? null : ParseDate(SmpJson.GetString(revocation, "dt"), zone));
    }

    /// <summary>The column after the revocation of the current access token, or <c>null</c> when there is none to revoke.</summary>
    internal static string? Revoke(string? accessTokens, string userId, DateTimeOffset now, string reason, SmpTimeZone zone)
    {
        if (GetCurrent(accessTokens, zone) is not { Revoked: false } current)
        {
            return null;
        }

        var list = (JsonArray)SmpJson.TryParse(accessTokens)!;
        var json = (JsonObject)list[^1]!;
        json["notafter"] = ToText(now < current.NotBefore ? current.NotBefore : now, zone);
        json["revocation"] = new JsonObject { ["revoked"] = true, ["userid"] = userId, ["dt"] = ToText(now, zone), ["reason"] = reason };
        return list.ToJsonString(SmpJson.Options);
    }

    /// <summary>Whether the stored form is of the token text.</summary>
    internal static bool IsOf(string stored, string secret)
    {
        // a stored hash is compared with a hash only: who reads it in the database can not use it as a token
        var expected = stored.StartsWith(HashMarker, StringComparison.Ordinal) ? Hash(secret) : secret;
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(stored), Encoding.UTF8.GetBytes(expected));
    }

    private static string ToText(DateTimeOffset time, SmpTimeZone zone) => zone.ToLocal(time).ToString(DateFormat, CultureInfo.InvariantCulture);

    private static DateTimeOffset? ParseDate(string? text, SmpTimeZone zone)
    {
        if (text is null)
        {
            return null;
        }

        // Java writes up to 9 digits of a second, .NET reads 7
        var dot = text.IndexOf('.', StringComparison.Ordinal);
        if (dot >= 0)
        {
            var end = dot + 1;
            while (end < text.Length && char.IsAsciiDigit(text[end]))
            {
                end++;
            }

            text = text[..Math.Min(end, dot + 8)] + text[end..];
        }

        return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var time)
            ? time.Kind == DateTimeKind.Utc ? zone.Convert(time) : zone.FromLocal(time) : null;
    }
}
