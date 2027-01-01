// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Keeps the formats of phoss-SMP and of its libraries ph-oton and ph-commons, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Xena.Smp.Data.Security;

/// <summary>
/// The codes of two-factor logins with the parameters of phoss-SMP: HMAC-SHA1, 6 digits, 30 seconds, one time slot of
/// tolerance on both sides (RFC 6238), and its recovery codes.
/// </summary>
public static class SmpTotp
{
    /// <summary>The length of a time slot in seconds.</summary>
    public const int PeriodSeconds = 30;

    private const int Tolerance = 1;
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private const string RecoveryCodeAlphabet = "abcdefghijklmnopqrstuvwxyz0123456789";

    /// <summary>The time slot of a time.</summary>
    public static long GetTimeSlot(DateTimeOffset time) => time.ToUnixTimeSeconds() / PeriodSeconds;

    /// <summary>The code of a time slot, or <c>null</c> when the secret is no Base32.</summary>
    public static string? ComputeCode(string secret, long timeSlot)
    {
        ArgumentNullException.ThrowIfNull(secret);
        if (FromBase32(secret) is not { Length: > 0 } key)
        {
            return null;
        }

        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, timeSlot);
        Span<byte> hash = stackalloc byte[HMACSHA1.HashSizeInBytes];
#pragma warning disable CA5350 // RFC 6238 and the authenticator apps use SHA-1
        HMACSHA1.HashData(key, counter, hash);
#pragma warning restore CA5350
        var number = BinaryPrimitives.ReadInt32BigEndian(hash[(hash[^1] & 0xf)..]) & 0x7fffffff;
        return (number % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
    }

    /// <summary>The time slot whose code this is, the latest one if several, or <c>null</c>.</summary>
    public static long? FindTimeSlot(string secret, string? code, DateTimeOffset now)
    {
        var given = Encoding.UTF8.GetBytes(code?.Trim() ?? string.Empty);
        var current = GetTimeSlot(now);
        long? found = null;
        for (var slot = current - Tolerance; slot <= current + Tolerance; slot++)
        {
            if (ComputeCode(secret, slot) is { } expected && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), given))
            {
                found = slot;
            }
        }

        return found;
    }

    /// <summary>A new recovery code: <c>abcd-efgh-ijkl-mnop</c>, about 82 bits.</summary>
    public static string CreateRecoveryCode()
        => string.Join('-', Enumerable.Range(0, 4).Select(_ => RandomNumberGenerator.GetString(RecoveryCodeAlphabet, 4)));

    /// <summary>The stored hash of a recovery code, ignoring case and dashes; <c>null</c> for an empty one.</summary>
    public static string? HashRecoveryCode(string? code)
    {
        var normalized = code?.Trim().ToLowerInvariant().Replace("-", string.Empty, StringComparison.Ordinal);
        return string.IsNullOrEmpty(normalized) ? null : Convert.ToHexStringLower(SHA512.HashData(Encoding.UTF8.GetBytes(normalized)));
    }

    private static byte[]? FromBase32(string text)
    {
        var bytes = new List<byte>(text.Length * 5 / 8);
        var buffer = 0;
        var bits = 0;
        foreach (var c in text.TrimEnd('='))
        {
            var value = Base32Alphabet.IndexOf(char.ToUpperInvariant(c), StringComparison.Ordinal);
            if (value < 0)
            {
                return null;
            }

            buffer = ((buffer << 5) | value) & 0xfff;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                bytes.Add((byte)(buffer >> bits));
            }
        }

        return [.. bytes];
    }
}
