// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).
using System.Security.Cryptography;

namespace Xena.Smp.Server;

/// <summary>Tells whether files have changed.</summary>
internal static class SmpFileState
{
    /// <summary>
    /// The state of small files by their content. Their times tell nothing when they are mounted from a secret of
    /// Kubernetes: these are links to a folder that is replaced as a whole.
    /// </summary>
    public static string Get(params IEnumerable<string?> paths)
        => string.Join('\n', paths.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => Get(p!)));

    private static string Get(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(file));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ex.GetType().Name;
        }
    }
}
