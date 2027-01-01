// Xena.Smp - .NET port of phoss-SMP. Copyright 2026-2027 Jakub Vrbata.
// Ports the migration key of peppol-sml-client (https://github.com/phax/peppol-commons), Copyright Philip Helger.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Security.Cryptography;

namespace Xena.Smp.Sml;

/// <summary>
/// The key of a participant migration: 24 random characters with at least two capital letters, small letters, digits and
/// special characters, as the SML demands.
/// </summary>
public static class SmlMigrationKey
{
    /// <summary>The length of a key, the longest the SML takes.</summary>
    public const int Length = 24;

    /// <summary>The special characters the SML takes.</summary>
    public const string SpecialCharacters = "@#$%()[]{}*^-!~|+=";

    private const string Upper = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private const string Lower = "abcdefghijklmnopqrstuvwxyz";
    private const string Digits = "0123456789";
    private const int MinimumOfEachKind = 2;

    /// <summary>A new key.</summary>
    public static string Create()
    {
        var key = new char[Length];
        var index = 0;
        foreach (var kind in new[] { Upper, Lower, Digits, SpecialCharacters })
        {
            for (var i = 0; i < MinimumOfEachKind; i++)
            {
                key[index++] = Pick(kind);
            }
        }

        while (index < Length)
        {
            key[index++] = Pick(Upper + Lower + Digits + SpecialCharacters);
        }

        RandomNumberGenerator.Shuffle<char>(key);
        return new string(key);
    }

    private static char Pick(string characters) => characters[RandomNumberGenerator.GetInt32(characters.Length)];
}
