// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Xena.Smp.Server;

/// <summary>
/// Writes the log into files: one a day, further ones of the same day when one is full, and those of old days are deleted.
/// A thread of its own writes them, so that no request waits for the disk. It has no logger itself, as the loggers wait for it.
/// </summary>
/// <remarks>Its levels are those of <c>Logging:File:LogLevel</c>, or else of <c>Logging:LogLevel</c>.</remarks>
[ProviderAlias("File")]
public sealed class SmpFileLog : ILoggerProvider
{
    private const int MaxWaiting = 10000;
    private const string DayFormat = "yyyyMMdd";

    private readonly string _folder;
    private readonly string _prefix;
    private readonly int _retainedDays;
    private readonly long _maxFileSize;
    private readonly TimeProvider _time;
    private readonly BlockingCollection<(DateTime Time, string Text)> _entries = new(MaxWaiting);
    private readonly Thread _writer;
    private int _lost;
    private StreamWriter? _file;
    private string? _fileDay;
    private int _fileIndex;
    private long _retryAt;
    private bool _hasFailed;

    /// <summary>Starts the log.</summary>
    /// <param name="folder">The folder of the files; it is made when it is missing.</param>
    /// <param name="prefix">The start of the names of the files, before the day.</param>
    /// <param name="retainedDays">How many days are kept, today included.</param>
    /// <param name="maxFileSize">The size in bytes after which the next file of the day begins.</param>
    /// <param name="time">The clock; the days are those of its local time zone.</param>
    public SmpFileLog(string folder, string prefix, int retainedDays, long maxFileSize, TimeProvider time)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(retainedDays, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxFileSize, 1);
        _folder = folder;
        _prefix = prefix;
        _retainedDays = retainedDays;
        _maxFileSize = maxFileSize;
        _time = time;
        _writer = new Thread(Write) { IsBackground = true, Name = "Log files" };
        _writer.Start();
    }

    /// <inheritdoc/>
    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    /// <summary>Writes what still waits and closes the file.</summary>
    public void Dispose()
    {
        if (!_entries.IsAddingCompleted)
        {
            _entries.CompleteAdding();
            _writer.Join(TimeSpan.FromSeconds(5));
        }
    }

    private static string GetLevel(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRACE",
        LogLevel.Debug => "DEBUG",
        LogLevel.Information => "INFO ",
        LogLevel.Warning => "WARN ",
        LogLevel.Error => "ERROR",
        _ => "CRIT ",
    };

    private void Add(LogLevel level, string category, string message, Exception? exception)
    {
        var time = _time.GetLocalNow().DateTime;

        // the line breaks of a message are shown, not written: nothing from outside can look like another entry
        var text = $"{time.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)} {GetLevel(level)} {category}: {message.ReplaceLineEndings("\\n")}";
        if (exception is not null)
        {
            // indented, for the same reason
            text += Environment.NewLine + "    " + exception.ToString().ReplaceLineEndings(Environment.NewLine + "    ");
        }

        try
        {
            // the server never waits for the disk
            if (!_entries.TryAdd((time, text)))
            {
                Interlocked.Increment(ref _lost);
            }
        }
        catch (InvalidOperationException)
        {
            // the server has stopped
        }
    }

    private void Write()
    {
        foreach (var (time, text) in _entries.GetConsumingEnumerable())
        {
            // a folder that can not be written is tried again after a minute, not with every entry
            if (_hasFailed && Environment.TickCount64 < _retryAt)
            {
                Interlocked.Increment(ref _lost);
                continue;
            }

            try
            {
                Write(time, text);
                _hasFailed = false;
            }
            catch (Exception e)
            {
                // whatever it is: the log must not end the server
                CloseFile();
                Interlocked.Increment(ref _lost);
                if (!_hasFailed)
                {
                    Console.Error.WriteLine($"The log can not be written into the folder '{_folder}': {e.Message}");
                }

                _hasFailed = true;
                _retryAt = Environment.TickCount64 + 60_000;
            }
        }

        CloseFile();
    }

    private void Write(DateTime time, string text)
    {
        var day = time.ToString(DayFormat, CultureInfo.InvariantCulture);
        if (_file is null || _fileDay != day || _file.BaseStream.Length >= _maxFileSize)
        {
            OpenFile(time, day);
        }

        var lost = Volatile.Read(ref _lost);
        if (lost > 0)
        {
            _file!.WriteLine($"({lost} entries are missing here: they could not be written)");
            _file.Flush();
            Interlocked.Add(ref _lost, -lost);
        }

        _file!.WriteLine(text);
        _file.Flush();
    }

    private void OpenFile(DateTime time, string day)
    {
        CloseFile();
        Directory.CreateDirectory(_folder);
        if (_fileDay != day)
        {
            _fileDay = day;
            _fileIndex = 0;
            // more days than there ever were: all are kept
            var today = DateOnly.FromDateTime(time);
            DeleteOldFiles(_retainedDays > today.DayNumber ? DateOnly.MinValue : today.AddDays(1 - _retainedDays));
        }

        // goes on with the last file of the day, unless it is full
        string path;
        while (new FileInfo(path = GetPath(day, _fileIndex)) is { Exists: true } file && file.Length >= _maxFileSize)
        {
            _fileIndex++;
        }

        _file = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete), new UTF8Encoding(false));
    }

    private string GetPath(string day, int index) => Path.Combine(_folder, index == 0 ? $"{_prefix}-{day}.log" : $"{_prefix}-{day}-{index}.log");

    private void DeleteOldFiles(DateOnly oldest)
    {
        foreach (var path in Directory.GetFiles(_folder, $"{_prefix}-*.log"))
        {
            // only names this log gives: <prefix>-<day>.log and <prefix>-<day>-<number>.log
            var parts = Path.GetFileNameWithoutExtension(path)[(_prefix.Length + 1)..].Split('-');
            if (parts.Length > 2 || (parts.Length == 2 && !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out _))
                || !DateOnly.TryParseExact(parts[0], DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) || day >= oldest)
            {
                continue;
            }

            try
            {
                File.Delete(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // someone has it open: it goes the next day
            }
        }
    }

    private void CloseFile()
    {
        try
        {
            _file?.Dispose();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // the disk is full
        }

        _file = null;
    }

    private sealed class Logger(SmpFileLog log, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                log.Add(logLevel, category, formatter(state, exception), exception);
            }
        }
    }
}
