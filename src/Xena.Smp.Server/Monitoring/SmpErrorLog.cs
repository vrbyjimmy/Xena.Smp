// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Xena.Smp.Server;

/// <summary>An error from the log.</summary>
public sealed record SmpLoggedError(DateTimeOffset Time, string Category, int EventId, string Message, string? Exception)
{
    /// <summary>The place of the code: many errors of different causes are logged by the same one, so that of the exception counts too.</summary>
    public string Place { get; init; } = string.Empty;
}

/// <summary>Keeps the errors that are logged until <see cref="SmpErrorMailer"/> has sent them. It has no logger itself, as the loggers wait for it.</summary>
public sealed class SmpErrorLog(IOptions<SmpServerOptions> options, TimeProvider time) : ILoggerProvider
{
    private const int MaxCount = 1000;

    private readonly TimeProvider _time = time;
    private readonly bool _isUsed = options.Value.Mail.IsConfigured;
    private readonly ConcurrentQueue<SmpLoggedError> _errors = new();

    /// <summary>Takes the errors out.</summary>
    public IReadOnlyList<SmpLoggedError> Take()
    {
        var errors = new List<SmpLoggedError>();
        while (errors.Count < MaxCount && _errors.TryDequeue(out var error))
        {
            errors.Add(error);
        }

        return errors;
    }

    private static string GetPlace(Exception? exception)
    {
        var cause = exception?.GetBaseException();
        return cause is null ? string.Empty : $"{cause.GetType().FullName} {cause.StackTrace?.Split('\n', 2)[0].Trim()}";
    }

    /// <inheritdoc/>
    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    /// <inheritdoc/>
    public void Dispose()
    {
        // nothing to free
    }

    private sealed class Logger(SmpErrorLog log, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel) => log._isUsed && logLevel is (LogLevel.Error or LogLevel.Critical);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            // when there are too many, the first ones tell more
            if (log._isUsed && logLevel is (LogLevel.Error or LogLevel.Critical) && log._errors.Count < MaxCount)
            {
                log._errors.Enqueue(new SmpLoggedError(log._time.GetUtcNow(), category, eventId.Id, formatter(state, exception), exception?.ToString()) { Place = GetPlace(exception) });
            }
        }
    }
}
