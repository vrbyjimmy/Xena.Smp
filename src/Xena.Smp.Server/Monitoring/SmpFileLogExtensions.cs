// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Xena.Smp.Server;

/// <summary>Adds the log in files.</summary>
public static class SmpFileLogExtensions
{
    /// <summary>
    /// Adds the log in files of <c>Logging:File</c>: <c>Path</c> is the folder, in that of the application unless it is absolute,
    /// <c>RetainedDays</c> (14) and <c>MaxFileMegabytes</c> (10) limit what is kept. Without a path there are no files.
    /// </summary>
    /// <exception cref="InvalidOperationException">A setting is wrong.</exception>
    public static ILoggingBuilder AddSmpFileLog(this ILoggingBuilder logging, IConfiguration configuration, string contentRoot)
    {
        var section = configuration.GetSection("Logging:File");
        var path = section["Path"];
        if (string.IsNullOrWhiteSpace(path))
        {
            return logging;
        }

        var days = section.GetValue("RetainedDays", 14);
        var megabytes = section.GetValue("MaxFileMegabytes", 10);
        if (days < 1 || megabytes < 1)
        {
            throw new InvalidOperationException("Logging:File:RetainedDays and Logging:File:MaxFileMegabytes must be at least 1");
        }

        // made by the container, so that it is disposed, and what waits is written, when the server stops
        logging.Services.AddSingleton<ILoggerProvider>(_ => new SmpFileLog(Path.Combine(contentRoot, path.Trim()), "smp", days, megabytes * 1024L * 1024L, TimeProvider.System));
        return logging;
    }
}
