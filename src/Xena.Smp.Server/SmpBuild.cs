// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Reflection;

namespace Xena.Smp.Server;

/// <summary>Which build of the server this is.</summary>
public static class SmpBuild
{
    private const int CommitLength = 8;

    private static readonly Assembly Server = typeof(SmpBuild).Assembly;

    private static readonly string InformationalVersion = Server.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    /// <summary>The version, e.g. <c>1.2.3</c>.</summary>
    public static string Version { get; } = InformationalVersion.Split('+')[0];

    /// <summary>The number of the build (<c>-p:BuildNumber=</c>); of a build without one the start of its commit, or <c>null</c>.</summary>
    public static string? Number { get; } = GetNumber(
        Server.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "BuildNumber")?.Value, InformationalVersion);

    /// <summary>The version with the number of the build, for people.</summary>
    public static string Text { get; } = Number is null ? Version : $"{Version} (build {Number})";

    internal static string? GetNumber(string? buildNumber, string informationalVersion)
    {
        if (!string.IsNullOrWhiteSpace(buildNumber))
        {
            return buildNumber.Trim();
        }

        var commit = informationalVersion.Split('+', 2) is [_, { Length: > 0 } c] ? c : null;
        return commit?[..Math.Min(CommitLength, commit.Length)];
    }
}
