// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Xena.Smp.Server;

/// <summary>An e-mail that could not be sent.</summary>
public sealed record SmpFailedMail(string Id, DateTimeOffset Time, string Subject, string Body, string Error);

/// <summary>
/// Sends the errors of the log by e-mail (<c>SMPInternalErrorHandler</c> of phoss-SMP). Errors of the same place are
/// sent once an hour. An e-mail that can not be sent is kept in the memory of this node, and administrators can try again.
/// </summary>
public sealed partial class SmpErrorMailer(SmpErrorLog errors, IOptions<SmpServerOptions> options, SmpPeriodicTasks tasks, TimeProvider time, ILogger<SmpErrorMailer> logger)
    : SmpPeriodicService("Send the errors by e-mail", TimeSpan.FromMinutes(1), tasks, time, logger)
{
    private const int MaxFailed = 100;
    private const int MaxMessages = 20;
    private static readonly TimeSpan Silence = TimeSpan.FromHours(1);

    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(5);

    private readonly TimeProvider _time = time;
    private readonly SmpServerOptions _options = options.Value;
    private readonly Dictionary<(string Category, int EventId, string Place), (DateTimeOffset Sent, List<SmpLoggedError> Left, int LeftCount)> _sent = [];
    private string? _interrupted;
    private readonly ConcurrentDictionary<string, SmpFailedMail> _failed = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>The e-mails that could not be sent, the newest first.</summary>
    public IReadOnlyList<SmpFailedMail> Failed => [.. _failed.Values.OrderByDescending(m => m.Time)];

    /// <summary>Sends what was logged since the last time.</summary>
    public async Task SendErrorsAsync(CancellationToken cancellationToken)
    {
        if (!_options.Mail.IsConfigured)
        {
            return;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            var now = _time.GetUtcNow();
            var body = new StringBuilder();
            var count = 0;
            foreach (var group in errors.Take().GroupBy(e => (e.Category, e.EventId, e.Place)))
            {
                var isKnown = _sent.TryGetValue(group.Key, out var last);
                if (isKnown && now - last.Sent < Silence)
                {
                    // some of them are told later: without the exception (Smp:Rest:LogExceptions) only the text says what differs
                    last.Left.AddRange(group.ExceptBy(last.Left.Select(e => e.Message), e => e.Message).Take(MaxMessages - last.Left.Count));
                    _sent[group.Key] = (last.Sent, last.Left, last.LeftCount + group.Count());
                    continue;
                }

                count += group.Count();
                Append(body, [.. last.Left ?? [], .. group], group.Count(), last.LeftCount);
                _sent[group.Key] = (now, [], 0);
            }

            // what was held back and did not come again
            foreach (var (key, last) in _sent.Where(s => now - s.Value.Sent >= Silence).ToList())
            {
                _sent.Remove(key);
                if (last.LeftCount > 0)
                {
                    count += last.LeftCount;
                    Append(body, last.Left, 0, last.LeftCount);
                }
            }

            if (_interrupted is not null)
            {
                body.Append(_interrupted);
                count++;
            }

            if (count > 0)
            {
                _interrupted = body.ToString();
                var subject = string.Create(CultureInfo.InvariantCulture, $"{_options.Appearance.ApplicationName}: {count} {(count == 1 ? "error" : "errors")} on {Environment.MachineName}");
                await TrySendAsync(subject, _interrupted, cancellationToken);
                _interrupted = null;
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Sends an e-mail that only tells that it works.</summary>
    /// <exception cref="SmpServiceUnavailableException">It could not be sent.</exception>
    public Task SendTestAsync(CancellationToken cancellationToken)
        => SendOrThrowAsync($"{_options.Appearance.ApplicationName}: test", $"This e-mail was sent from {Environment.MachineName} by an administrator, to see whether it arrives.", cancellationToken);

    /// <summary>Sends a failed e-mail again.</summary>
    /// <exception cref="SmpNotFoundException">There is none of the ID.</exception>
    /// <exception cref="SmpServiceUnavailableException">It could not be sent again.</exception>
    public async Task RetryAsync(string id, CancellationToken cancellationToken)
    {
        // taken out first, so that it is not sent twice
        if (!_failed.TryRemove(id, out var mail))
        {
            throw NoMail(id);
        }

        try
        {
            await SendOrThrowAsync(mail.Subject, mail.Body, cancellationToken);
        }
        catch (Exception ex)
        {
            _failed[id] = mail with { Error = ex.Message };
            throw;
        }
    }

    /// <summary>Forgets a failed e-mail.</summary>
    public bool Forget(string id) => _failed.TryRemove(id, out _);

    /// <summary>There is no failed e-mail of the ID.</summary>
    public static SmpNotFoundException NoMail(string id) => new($"There is no failed e-mail '{id}' on the server {Environment.MachineName} that answered. Each server keeps its own; load the page again");

    /// <inheritdoc/>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);

        // what was logged last may tell why the server stops
        using var limited = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limited.CancelAfter(StopTimeout);
        try
        {
            await SendErrorsAsync(limited.Token);
        }
        catch (OperationCanceledException)
        {
            // the mail server is too slow
        }
    }

    /// <inheritdoc/>
    public override void Dispose()
    {
        _lock.Dispose();
        base.Dispose();
    }

    /// <inheritdoc/>
    protected override Task RunAsync(CancellationToken cancellationToken) => SendErrorsAsync(cancellationToken);

    private static void Append(StringBuilder body, IReadOnlyList<SmpLoggedError> group, int count, int left)
    {
        body.Append(group[0].Category);
        if (count > 0)
        {
            body.Append(CultureInfo.InvariantCulture, $", {count} times");
        }

        if (left > 0)
        {
            body.Append(CultureInfo.InvariantCulture, $", {left} times since the last e-mail");
        }

        body.Append("\r\n");
        foreach (var error in group.DistinctBy(e => e.Message).Take(2 * MaxMessages))
        {
            body.Append(CultureInfo.InvariantCulture, $"{error.Time.UtcDateTime:yyyy-MM-dd HH:mm:ss} UTC  {error.Message}\r\n");
        }

        if (group.FirstOrDefault(e => e.Exception is not null) is { } first)
        {
            body.Append(first.Exception).Append("\r\n");
        }

        body.Append("\r\n");
    }

    private async Task TrySendAsync(string subject, string body, CancellationToken cancellationToken)
    {
        try
        {
            await SendOrThrowAsync(subject, body, cancellationToken);
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or OperationCanceledException))
        {
            // no error: that would be sent by e-mail again
            LogNotSent(ex.Message);
            var mail = new SmpFailedMail(Guid.NewGuid().ToString(), _time.GetUtcNow(), subject, body, ex.Message);
            _failed[mail.Id] = mail;
            foreach (var old in Failed.Skip(MaxFailed))
            {
                _failed.TryRemove(old.Id, out _);
            }
        }
    }

    private async Task SendOrThrowAsync(string subject, string body, CancellationToken cancellationToken)
    {
        var mail = _options.Mail;
        if (!mail.IsConfigured)
        {
            throw new SmpPreconditionFailedException("No e-mails are configured (Smp:Mail)");
        }

        using var message = new MimeMessage { Subject = subject, Body = new TextPart("plain") { Text = body } };
        message.From.Add(new MailboxAddress(string.IsNullOrWhiteSpace(mail.FromName) ? _options.Appearance.ApplicationName : mail.FromName, MailboxAddress.Parse(mail.From).Address));
        message.To.AddRange(InternetAddressList.Parse(mail.To));
        try
        {
            using var client = new SmtpClient { Timeout = (int)mail.Timeout.TotalMilliseconds };
            var security = mail.Ssl ? SecureSocketOptions.SslOnConnect : mail.StartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.None;
            await client.ConnectAsync(mail.Host, mail.Port ?? (mail.Ssl ? 465 : mail.StartTls ? 587 : 25), security, cancellationToken);
            if (!string.IsNullOrEmpty(mail.UserName))
            {
                await client.AuthenticateAsync(mail.UserName, mail.Password ?? string.Empty, cancellationToken);
            }

            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
        }
        catch (Exception ex) when (ex is CommandException or ProtocolException or AuthenticationException or ServiceNotAuthenticatedException or SslHandshakeException or SocketException or IOException or TimeoutException or NotSupportedException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new SmpServiceUnavailableException($"The e-mail could not be sent by '{mail.Host}': {ex.Message}");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Reason}")]
    private partial void LogNotSent(string reason);
}
