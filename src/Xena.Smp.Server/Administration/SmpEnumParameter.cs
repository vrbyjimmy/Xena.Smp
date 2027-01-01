// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Xena.Smp.Server.Administration;

/// <summary>An enumeration value as a query parameter, in the same text as in the JSON: an enumeration itself would need the letters of C#.</summary>
public readonly record struct SmpEnumParameter<T>(T Value)
    where T : struct, Enum
{
    /// <summary>Reads the parameter.</summary>
    [SuppressMessage("Design", "CA1000:Do not declare static members on generic types", Justification = "Minimal APIs look for it here")]
    public static bool TryParse(string? text, out SmpEnumParameter<T> result)
    {
        foreach (var value in Enum.GetValues<T>())
        {
            if (JsonNamingPolicy.CamelCase.ConvertName(value.ToString()) == text)
            {
                result = new SmpEnumParameter<T>(value);
                return true;
            }
        }

        result = default;
        return false;
    }
}
