// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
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

    /// <summary>Whether it can be the name of loggers: the rules of .NET fail for all loggers with a second <c>*</c>.</summary>
    public static bool IsValidCategory(string category)
    {
        ArgumentNullException.ThrowIfNull(category);
        return category.Length <= 255 && category.Count(c => c == '*') <= 1 && !category.Any(c => char.IsWhiteSpace(c) || char.IsControl(c));
    }

    /// <summary>Uses other levels from now on.</summary>
    public void Set(IReadOnlyDictionary<string, string> levels)
    {
        ArgumentNullException.ThrowIfNull(levels);
        lock (_lock)
        {
            // one of a later version is left out
            var parsed = levels.Where(l => IsValidCategory(l.Key) && Enum.TryParse<LogLevel>(l.Value, out _)).ToDictionary(l => l.Key, l => Enum.Parse<LogLevel>(l.Value), StringComparer.OrdinalIgnoreCase);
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
            // .NET takes a rule of a provider before those for all: where one is for these loggers, the provider gets the level too
            string?[] providers = [null, .. Configured.Where(r => r.ProviderName is not null && r.Filter is null && Covers(r.CategoryName, category)).Select(r => r.ProviderName).Distinct(StringComparer.Ordinal)];
            foreach (var rule in options.Rules.Where(r => r.Filter is null && string.Equals(r.CategoryName ?? string.Empty, category, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                options.Rules.Remove(rule);
            }

            foreach (var provider in providers)
            {
                options.Rules.Add(new LoggerFilterRule(provider, category.Length == 0 ? null : category, level, null));
            }
        }
    }

    private static bool Covers(string? rule, string category)
    {
        var parts = (rule ?? string.Empty).Split('*');
        return category.StartsWith(parts[0], StringComparison.OrdinalIgnoreCase) && (parts.Length == 1 || category.EndsWith(parts[1], StringComparison.OrdinalIgnoreCase));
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
