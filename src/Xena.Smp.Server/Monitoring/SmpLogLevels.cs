// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Xena.Smp.Data.Managers;

namespace Xena.Smp.Server;

/// <summary>
/// Puts the log levels that administrators have set over those of the configuration, without a restart. It has no logger
/// itself, as the loggers wait for it.
/// </summary>
public sealed class SmpLogLevels : IPostConfigureOptions<LoggerFilterOptions>, IOptionsChangeTokenSource<LoggerFilterOptions>, IDisposable
{
    private readonly Lock _lock = new();
    private volatile CancellationTokenSource _change = new();

    /// <summary>The levels that were set, by the start of the names of the loggers; the empty one is for all others.</summary>
    public IReadOnlyDictionary<string, LogLevel> Levels { get; private set; } = new Dictionary<string, LogLevel>();

    /// <summary>The rules of the configuration.</summary>
    public IReadOnlyList<LoggerFilterRule> Configured { get; private set; } = [];

    /// <inheritdoc/>
    public string Name => Options.DefaultName;

    /// <summary>Uses other levels from now on.</summary>
    public void Set(IReadOnlyDictionary<string, string> levels)
    {
        ArgumentNullException.ThrowIfNull(levels);
        lock (_lock)
        {
            // one of a later version is left out
            var parsed = levels.Where(l => Enum.TryParse<LogLevel>(l.Value, out _)).ToDictionary(l => l.Key, l => Enum.Parse<LogLevel>(l.Value), StringComparer.OrdinalIgnoreCase);
            if (parsed.Count == Levels.Count && parsed.All(l => Levels.TryGetValue(l.Key, out var level) && level == l.Value))
            {
                return;
            }

            Levels = parsed;

            // not disposed: a listener may just be registering itself
            var change = _change;
            _change = new CancellationTokenSource();
            change.Cancel();
        }
    }

    /// <inheritdoc/>
    public void PostConfigure(string? name, LoggerFilterOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Configured = [.. options.Rules];
        foreach (var (category, level) in Levels)
        {
            // those for one provider alone would win else
            foreach (var rule in options.Rules.Where(r => string.Equals(r.CategoryName ?? string.Empty, category, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                options.Rules.Remove(rule);
            }

            options.Rules.Add(new LoggerFilterRule(null, category.Length == 0 ? null : category, level, null));
        }
    }

    /// <inheritdoc/>
    public IChangeToken GetChangeToken() => new CancellationChangeToken(_change.Token);

    /// <inheritdoc/>
    public void Dispose() => _change.Dispose();
}

/// <summary>Reads the log levels of the database, so that all nodes follow a change.</summary>
public sealed class SmpLogLevelWatcher(LogLevelManager manager, SmpLogLevels levels, SmpPeriodicTasks tasks, TimeProvider time, ILogger<SmpLogLevelWatcher> logger)
    : SmpPeriodicService("Read the log levels", TimeSpan.FromMinutes(1), tasks, time, logger)
{
    /// <inheritdoc/>
    protected override bool RunsAtStart => true;

    /// <summary>Reads them now.</summary>
    public async Task ReadAsync(CancellationToken cancellationToken) => levels.Set(await manager.GetAsync(cancellationToken));

    /// <inheritdoc/>
    protected override Task RunAsync(CancellationToken cancellationToken) => ReadAsync(cancellationToken);
}
