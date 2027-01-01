// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Http;
using Xena.Smp.Server.Rest;

namespace Xena.Smp.Server.Administration;

/// <summary>A name with its value. <c>IsSecret</c>: there is one, but it is not told.</summary>
public sealed record SystemInformationValue(string Name, string? Value, bool IsSecret = false);

/// <summary>A part of the information about the server.</summary>
public sealed record SystemInformationSection(string Title, IReadOnlyList<SystemInformationValue> Values);

/// <summary>What the process of this node tells about itself and its machine.</summary>
public static class SmpSystemInformation
{
    // besides those of the configuration
    private static readonly string[] SecretParts = ["Key", "Pass", "Pwd", "Auth", "Cookie", "Session", "Signature", "Private", "Cert", "Database_Url"];

    /// <summary>Reads it.</summary>
    public static IReadOnlyList<SystemInformationSection> Read(HttpContext context, bool withEnvironmentVariables)
    {
        ArgumentNullException.ThrowIfNull(context);
        List<SystemInformationSection> sections = [Application(), Memory(), Threads(), Network(), Request(context), Libraries(), TrustedAuthorities()];
        if (withEnvironmentVariables)
        {
            sections.Add(EnvironmentVariables());
        }

        return sections;
    }

    /// <summary>Whether the value of an environment variable or a header is not to be shown.</summary>
    public static bool IsSecret(string name, string? value)
    {
        ArgumentNullException.ThrowIfNull(name);
        return SmpSystemEndpoints.IsSecret(name, value) || Array.Exists(SecretParts, s => name.Contains(s, StringComparison.OrdinalIgnoreCase))
            || value?.Contains("password=", StringComparison.OrdinalIgnoreCase) == true;
    }

    private static SystemInformationValue Of(string name, object? value)
    {
        var text = value switch { DateTime time => time.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture), IFormattable f => f.ToString(null, CultureInfo.InvariantCulture), _ => value?.ToString() };
        return new SystemInformationValue(name, text);
    }

    private static SystemInformationValue Hide(string name, string? value) => IsSecret(name, value) ? new SystemInformationValue(name, null, !string.IsNullOrEmpty(value)) : new SystemInformationValue(name, value);

    private static string Megabytes(long bytes) => (bytes / 1024d / 1024d).ToString("N1", CultureInfo.InvariantCulture) + " MB";

    private static SystemInformationSection Application()
    {
        using var process = Process.GetCurrentProcess();
        return new("Application",
        [
            Of("Server", Environment.MachineName),
            Of("Version", SmpBuild.Version),
            Of("Build", SmpBuild.Number),
            Of("Started", process.StartTime.ToUniversalTime()),
            Of("Processor time", process.TotalProcessorTime.ToString("c", CultureInfo.InvariantCulture)),
            Of("Process", Environment.ProcessId),
            Of("User", Environment.UserName),
            Of("Folder", Environment.CurrentDirectory),
            Of("Runtime", RuntimeInformation.FrameworkDescription),
            Of("Runtime identifier", RuntimeInformation.RuntimeIdentifier),
            Of("Operating system", RuntimeInformation.OSDescription),
            Of("Architecture", RuntimeInformation.ProcessArchitecture),
            Of("Processors", Environment.ProcessorCount),
            Of("Time zone of the machine", TimeZoneInfo.Local.Id),
            Of("Language", CultureInfo.CurrentCulture.Name is { Length: > 0 } culture ? culture : "invariant"),
        ]);
    }

    private static SystemInformationSection Memory()
    {
        var info = GC.GetGCMemoryInfo();
        return new("Memory",
        [
            Of("Used by the process", Megabytes(Environment.WorkingSet)),
            Of("Used by objects", Megabytes(GC.GetTotalMemory(false))),
            Of("Reserved for objects", Megabytes(info.TotalCommittedBytes)),
            Of("Available to the process", Megabytes(info.TotalAvailableMemoryBytes)),
            Of("Garbage collector", GCSettings.IsServerGC ? "server" : "workstation"),
            .. Enumerable.Range(0, GC.MaxGeneration + 1).Select(g => Of($"Collections of generation {g}", GC.CollectionCount(g))),
        ]);
    }

    private static SystemInformationSection Threads()
    {
        ThreadPool.GetAvailableThreads(out var workers, out _);
        ThreadPool.GetMaxThreads(out var maxWorkers, out _);
        using var process = Process.GetCurrentProcess();
        return new("Threads",
        [
            Of("Threads of the process", process.Threads.Count),
            Of("Threads of the pool", ThreadPool.ThreadCount),
            Of("Busy threads of the pool", maxWorkers - workers),
            Of("Waiting work", ThreadPool.PendingWorkItemCount),
            Of("Completed work", ThreadPool.CompletedWorkItemCount),
            Of("Lock contentions", Monitor.LockContentionCount),
        ]);
    }

    private static SystemInformationSection Network()
    {
        try
        {
            return new("Network", [.. NetworkInterface.GetAllNetworkInterfaces().OrderBy(n => n.Name, StringComparer.Ordinal)
                .Select(n => Of(n.Name, $"{n.OperationalStatus}, {string.Join(", ", n.GetIPProperties().UnicastAddresses.Select(a => a.Address))}"))]);
        }
        catch (NetworkInformationException ex)
        {
            return new("Network", [Of("Error", ex.Message)]);
        }
    }

    private static SystemInformationSection Request(HttpContext context) => new("This request, as it arrived",
    [
        Of("Protocol", context.Request.Protocol),
        Of("Address", $"{context.Request.Scheme}://{context.Request.Host}{context.Request.PathBase}{context.Request.Path}"),
        Of("Client", context.Connection.RemoteIpAddress),
        .. context.Request.Headers.OrderBy(h => h.Key, StringComparer.OrdinalIgnoreCase).Select(h => Hide(h.Key, h.Value.ToString())),
    ]);

    private static SystemInformationSection Libraries() => new("Libraries",
        [.. AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic).Select(a => a.GetName()).DistinctBy(n => n.Name).OrderBy(n => n.Name, StringComparer.OrdinalIgnoreCase).Select(n => Of(n.Name ?? "?", n.Version))]);

    private static SystemInformationSection TrustedAuthorities()
    {
        const string Title = "Authorities that the system trusts";
        try
        {
            using var store = new X509Store(StoreName.Root, StoreLocation.LocalMachine, OpenFlags.ReadOnly);
            var values = new List<SystemInformationValue>();
            foreach (var certificate in store.Certificates)
            {
                using (certificate)
                {
                    values.Add(Of(certificate.Subject, $"until {certificate.NotAfter.ToUniversalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}"));
                }
            }

            return new(Title, [.. values.OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase)]);
        }
        catch (CryptographicException ex)
        {
            return new(Title, [Of("Error", ex.Message)]);
        }
    }

    private static SystemInformationSection EnvironmentVariables() => new("Environment variables",
        [.. Environment.GetEnvironmentVariables().Cast<DictionaryEntry>().Select(e => Hide((string)e.Key, e.Value as string)).OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase)]);
}
