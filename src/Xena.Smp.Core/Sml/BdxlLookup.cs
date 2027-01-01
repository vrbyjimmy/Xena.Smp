// Xena.Smp - .NET port of phoss-SMP. Copyright 2026-2027 Jakub Vrbata.
// Ports the DNS lookup of peppol-smp-client (https://github.com/phax/peppol-commons), Copyright Philip Helger.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Xena.Smp.Identifiers;

namespace Xena.Smp.Sml;

/// <summary>A NAPTR record.</summary>
public sealed record NaptrRecord(int Order, int Preference, string Flags, string Service, string RegularExpression);

/// <summary>Finds the SMP of a participant in the DNS (OASIS BDXL 1.0 and the Peppol SML specification).</summary>
public static class BdxlLookup
{
    /// <summary>The service of the NAPTR records of an SMP.</summary>
    public const string Service = "Meta:SMP";

    private const string Base32Alphabet = "abcdefghijklmnopqrstuvwxyz234567";

    /// <summary>
    /// The DNS name of a participant: the Base32 of the SHA-256 of its value, the scheme (if any) and the zone, all in
    /// small letters, e.g. <c>xukhfqabqziki3ykvr2fhr4snfa3pf5vpq6k4tonv3lmvsy5arvq.iso6523-actorid-upis.participant.sml.example.org</c>.
    /// </summary>
    public static string GetDnsName(ParticipantIdentifier participantId, string dnsZone)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(dnsZone);
        var hash = ToBase32(SHA256.HashData(Encoding.UTF8.GetBytes(participantId.Value.ToLowerInvariant())));
        return hash + (string.IsNullOrEmpty(participantId.Scheme) ? string.Empty : "." + participantId.Scheme.ToLowerInvariant()) + "." + dnsZone.Trim().Trim('.');
    }

    /// <summary>The URL of the SMP by the best record of <see cref="Service"/>, or <c>null</c> when no record has one.</summary>
    public static string? GetSmpUrl(string dnsName, IEnumerable<NaptrRecord> records)
        => records
            .Where(r => string.Equals(r.Flags, "U", StringComparison.OrdinalIgnoreCase) && string.Equals(r.Service, Service, StringComparison.OrdinalIgnoreCase))
            .OrderBy(r => r.Order)
            .ThenBy(r => r.Preference)
            .Select(r => Apply(r.RegularExpression, dnsName))
            .FirstOrDefault(url => url is not null);

    /// <summary>Applies the substitution of a NAPTR record (<c>!^.*$!https://smp.example.org!</c>); <c>null</c> when it is invalid or does not match.</summary>
    public static string? Apply(string substitution, string text)
    {
        ArgumentNullException.ThrowIfNull(substitution);
        ArgumentNullException.ThrowIfNull(text);
        if (substitution.Length < 4)
        {
            return null;
        }

        var parts = substitution[1..].Split(substitution[0]);
        if (parts.Length != 3 || parts[0].Length == 0)
        {
            return null;
        }

        try
        {
            // the records come from outside: an expression must not run for long
            var options = RegexOptions.CultureInvariant | (parts[2].Contains('i', StringComparison.OrdinalIgnoreCase) ? RegexOptions.IgnoreCase : RegexOptions.None);
            var match = Regex.Match(text, parts[0], options, TimeSpan.FromMilliseconds(100));
            var url = match.Success ? Regex.Replace(parts[1], @"\\([0-9])", m => match.Groups[m.Groups[1].Value].Value, RegexOptions.None, TimeSpan.FromMilliseconds(100)) : null;
            return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? url : null;
        }
        catch (Exception ex) when (ex is ArgumentException or RegexMatchTimeoutException)
        {
            return null;
        }
    }

    // RFC 4648 without padding
    private static string ToBase32(byte[] bytes)
    {
        var result = new StringBuilder((bytes.Length * 8 / 5) + 1);
        int buffer = 0, bits = 0;
        foreach (var b in bytes)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                result.Append(Base32Alphabet[(buffer >> bits) & 31]);
            }

            buffer &= (1 << bits) - 1;
        }

        return bits > 0 ? result.Append(Base32Alphabet[(buffer << (5 - bits)) & 31]).ToString() : result.ToString();
    }
}
