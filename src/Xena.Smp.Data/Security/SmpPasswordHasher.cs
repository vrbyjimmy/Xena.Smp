// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Keeps the formats of phoss-SMP and of its libraries ph-oton and ph-commons, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Xena.Smp.Data.Entities;

namespace Xena.Smp.Data.Security;

/// <summary>
/// The passwords in the formats of phoss-SMP, so that its users keep theirs. New passwords, and old ones at the next
/// login, get <see cref="DefaultAlgorithm"/>.
/// </summary>
public sealed class SmpPasswordHasher : IPasswordHasher<SmpUser>
{
    /// <summary>The algorithm of new passwords.</summary>
    public const string DefaultAlgorithm = "PBKDF2_SHA256_100000_48";

    private const char Separator = '$';
    private const int SaltBytes = 32;
    private const int HashBytes = 48;

    /// <summary>One text of the three columns, for ASP.NET Core Identity; <c>null</c> for a user without a password.</summary>
    internal static string? Join(string algorithm, string salt, string hash)
        => hash.Length == 0 ? null : string.Join(Separator, algorithm, salt, hash);

    /// <summary>The three columns of a text of <see cref="Join"/>.</summary>
    internal static (string Algorithm, string Salt, string Hash) Split(string? passwordHash)
    {
        if (string.IsNullOrEmpty(passwordHash))
        {
            return (DefaultAlgorithm, string.Empty, string.Empty);
        }

        var parts = passwordHash.Split(Separator);
        return parts.Length == 3 ? (parts[0], parts[1], parts[2]) : throw new FormatException("This is no password hash of the SMP");
    }

    /// <inheritdoc/>
    public string HashPassword(SmpUser user, string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        return Join(DefaultAlgorithm, Convert.ToHexStringLower(salt), Convert.ToHexStringLower(Compute(DefaultAlgorithm, salt, password)!))!;
    }

    /// <inheritdoc/>
    public PasswordVerificationResult VerifyHashedPassword(SmpUser user, string hashedPassword, string providedPassword)
    {
        ArgumentNullException.ThrowIfNull(providedPassword);
        var isValid = false;
        var isDefault = false;
        try
        {
            var (algorithm, salt, hash) = Split(hashedPassword);
            isDefault = algorithm == DefaultAlgorithm;
            isValid = Compute(algorithm, Convert.FromHexString(salt), providedPassword) is { } computed
                && CryptographicOperations.FixedTimeEquals(computed, Convert.FromHexString(hash));
        }
        catch (FormatException)
        {
            // a damaged hash fits no password
        }

        if (isValid)
        {
            return isDefault ? PasswordVerificationResult.Success : PasswordVerificationResult.SuccessRehashNeeded;
        }

        if (!isDefault)
        {
            // the old algorithms are fast: the time must not tell that the user exists
            _ = Compute(DefaultAlgorithm, new byte[SaltBytes], providedPassword);
        }

        return PasswordVerificationResult.Failed;
    }

    /// <summary>The hash of a password, or <c>null</c> for an unknown algorithm.</summary>
    private static byte[]? Compute(string algorithm, byte[] salt, string password)
    {
        var bytes = Encoding.UTF8.GetBytes(password);
        return algorithm switch
        {
            DefaultAlgorithm => Rfc2898DeriveBytes.Pbkdf2(bytes, salt, 100_000, HashAlgorithmName.SHA256, HashBytes),
            "PBKDF2_SHA256_1000_48" => Rfc2898DeriveBytes.Pbkdf2(bytes, salt, 1000, HashAlgorithmName.SHA256, HashBytes),
            "PBKDF2_1000_48" => Rfc2898DeriveBytes.Pbkdf2(bytes, salt, 1000, HashAlgorithmName.SHA1, HashBytes),

            // the oldest one ignores the salt
            "SHA-512" => SHA512.HashData(bytes),
            _ => null,
        };
    }
}
