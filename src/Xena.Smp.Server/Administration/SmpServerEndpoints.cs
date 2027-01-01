// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xena.Smp.Audit;
using Xena.Smp.Data;
using Xena.Smp.Data.Managers;

namespace Xena.Smp.Server.Administration;

/// <summary>A login. <c>IsCurrent</c>: the one that asks.</summary>
public sealed record LoginResponse(string Id, string UserId, string UserName, DateTimeOffset Login, DateTimeOffset LastAccess, string? Address, string? UserAgent, bool IsCurrent);

/// <summary>A log level.</summary>
/// <param name="Category">The start of the names of the loggers; empty = all others.</param>
/// <param name="Provider">The one it is for, e.g. <c>Console</c>; <c>null</c> = all.</param>
/// <param name="Level">The level that counts.</param>
/// <param name="Configured">That of the configuration; <c>null</c> = it has none.</param>
/// <param name="IsSet">Whether an administrator has set it.</param>
public sealed record LogLevelResponse(string Category, string? Provider, LogLevel Level, LogLevel? Configured, bool IsSet);

/// <summary>A log level to set; <c>null</c> = that of the configuration again.</summary>
public sealed record LogLevelRequest(string Category, LogLevel? Level);

/// <summary>What this node has counted since its start.</summary>
public sealed record StatisticsResponse(
    string Node, DateTimeOffset Since, IReadOnlyList<SmpCallStatistics> Requests, IReadOnlyList<SmpCallStatistics> Calls, long CacheInvalidations, IReadOnlyList<PeriodicTaskResponse> Tasks);

/// <summary>Work that this node repeats.</summary>
public sealed record PeriodicTaskResponse(string Name, int IntervalSeconds, DateTimeOffset? LastRun, string? Error);

/// <summary>A change of the database structure or of its data.</summary>
public sealed record DatabaseMigrationResponse(string Id, string Kind, DateTimeOffset? Time, bool Success, string? Error);

/// <summary>The database.</summary>
public sealed record DatabaseResponse(string Version, long Size, int ConnectionCount, int? MaxConnections, IReadOnlyList<DatabaseMigrationResponse> Migrations);

/// <summary>The errors by e-mail.</summary>
public sealed record MailResponse(string Node, bool IsConfigured, string? Host, string? From, string? To, IReadOnlyList<SmpFailedMail> Failed);

/// <summary>What runs and how: logins, log levels, statistics, the database, e-mails and the environment, for administrators.</summary>
internal static class SmpServerEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        MapLogins(api);
        MapLogLevels(api);
        MapMails(api);
        api.MapGet("/statistics", (SmpStatistics statistics, SmpPeriodicTasks tasks) => new StatisticsResponse(
            Environment.MachineName, statistics.Since, statistics.Get(false), statistics.Get(true), statistics.CacheInvalidations,
            [.. tasks.All.Select(t => new PeriodicTaskResponse(t.Name, (int)t.Interval.TotalSeconds, t.LastRun, t.Error))]));
        api.MapGet("/database", ReadDatabaseAsync);
        api.MapGet("/system-information", (HttpContext context, IOptions<SmpServerOptions> options) => SmpSystemInformation.Read(context, options.Value.Administration.ShowEnvironmentVariables));
    }

    private static void MapLogins(IEndpointRouteBuilder api)
    {
        api.MapGet("/logins", async (HttpContext context, AdminSessionManager sessions, TimeProvider time, IOptions<SmpServerOptions> options, CancellationToken cancellationToken) =>
        {
            var administration = Check(options);
            var now = time.GetUtcNow();
            var current = SmpLoginCookies.GetSessionId(context.User);
            return (await sessions.GetAllAsync(now - administration.SessionTimeout, now - administration.LongestSession, cancellationToken))
                .Select(s => new LoginResponse(s.Id, s.UserId, s.UserName, s.Login, s.LastAccess, s.Address, s.UserAgent, s.Id == current));
        });
        api.MapDelete("/logins/{id}", async (string id, AdminSessionManager sessions, ISmpAuditor auditor, IOptions<SmpServerOptions> options, CancellationToken cancellationToken) =>
        {
            Check(options);
            var userId = await sessions.EndAsync(id, cancellationToken) ?? throw new SmpNotFoundException("The login has ended already");
            await auditor.AuditAsync(AuditActionType.Execute, true, "end-login", userId);
            return TypedResults.NoContent();
        });

        static SmpAdministrationOptions Check(IOptions<SmpServerOptions> options)
            => options.Value.Administration is { ShowSessions: true } administration ? administration : throw new SmpNotFoundException("The logins are not shown (Smp:Administration:ShowSessions)");
    }

    private static void MapLogLevels(IEndpointRouteBuilder api)
    {
        api.MapGet("/log-levels", (SmpLogLevels levels, IOptionsMonitor<LoggerFilterOptions> filter) => Read(levels, filter));
        api.MapPut("/log-levels", async (LogLevelRequest request, LogLevelManager manager, SmpLogLevelWatcher watcher, SmpLogLevels levels, IOptionsMonitor<LoggerFilterOptions> filter, CancellationToken cancellationToken) =>
        {
            var category = request.Category.Trim();
            if (category.Length > 255 || category.Any(char.IsWhiteSpace))
            {
                throw new SmpAdminException(StatusCodes.Status400BadRequest, [new SmpAdminError("InvalidCategory", "The name of a logger has no spaces and at most 255 characters") { Field = "category" }]);
            }

            await manager.SetAsync(category, request.Level?.ToString(), cancellationToken);
            await watcher.ReadAsync(cancellationToken);
            return Read(levels, filter);
        });
    }

    private static List<LogLevelResponse> Read(SmpLogLevels levels, IOptionsMonitor<LoggerFilterOptions> filter)
    {
        // the options are made when they are asked for, and the rules of the configuration with them
        var minimum = filter.CurrentValue.MinLevel;
        var set = levels.Levels;
        var configured = levels.Configured.Where(r => r.Filter is null && r.LogLevel is not null)
            .Select(r => (Category: r.CategoryName ?? string.Empty, Provider: r.ProviderName, Level: r.LogLevel!.Value)).ToList();
        var all = configured.Where(r => !set.ContainsKey(r.Category)).Select(r => new LogLevelResponse(r.Category, r.Provider, r.Level, r.Level, false))
            .Concat(set.Select(l => new LogLevelResponse(
                l.Key, null, l.Value, configured.Where(r => r.Provider is null && string.Equals(r.Category, l.Key, StringComparison.OrdinalIgnoreCase)).Select(r => (LogLevel?)r.Level).LastOrDefault(), true)))
            .ToList();
        if (!all.Exists(l => l.Category.Length == 0 && l.Provider is null))
        {
            all.Add(new LogLevelResponse(string.Empty, null, minimum, minimum, false));
        }

        return [.. all.OrderBy(l => l.Category, StringComparer.OrdinalIgnoreCase).ThenBy(l => l.Provider, StringComparer.OrdinalIgnoreCase)];
    }

    private static void MapMails(IEndpointRouteBuilder api)
    {
        api.MapGet("/mails", (SmpErrorMailer mailer, IOptions<SmpServerOptions> options) =>
        {
            var mail = options.Value.Mail;
            return new MailResponse(Environment.MachineName, mail.IsConfigured, mail.Host, mail.From, mail.To, mailer.Failed);
        });
        api.MapPost("/mails/test", async (SmpErrorMailer mailer, CancellationToken cancellationToken) =>
        {
            await mailer.SendTestAsync(cancellationToken);
            return TypedResults.NoContent();
        });
        api.MapPost("/mails/{id}/send", async (string id, SmpErrorMailer mailer, CancellationToken cancellationToken) =>
        {
            await mailer.RetryAsync(id, cancellationToken);
            return TypedResults.NoContent();
        });
        api.MapDelete("/mails/{id}", (string id, SmpErrorMailer mailer) => mailer.Forget(id) ? TypedResults.NoContent() : throw new SmpNotFoundException($"There is no failed e-mail '{id}' on this server"));
    }

    private static async Task<DatabaseResponse> ReadDatabaseAsync(IDbContextFactory<SmpDbContext> contextFactory, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var version = await db.Database.SqlQueryRaw<string>("SELECT version() AS \"Value\"").SingleAsync(cancellationToken);
        var size = await db.Database.SqlQueryRaw<long>("SELECT pg_database_size(current_database()) AS \"Value\"").SingleAsync(cancellationToken);
        var connections = await db.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE datname = current_database()").SingleAsync(cancellationToken);
        var limit = await db.Database.SqlQueryRaw<int>("SELECT current_setting('max_connections')::int AS \"Value\"").SingleAsync(cancellationToken);

        // the time is the start of the ID of a migration of the structure
        var structure = (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).Select(m => new DatabaseMigrationResponse(m, "structure", null, true, null));
        var data = await db.SysMigrations.AsNoTracking().OrderBy(m => m.Id).ToListAsync(cancellationToken);
        return new DatabaseResponse(version, size, connections, limit, [.. structure, .. data.Select(m => new DatabaseMigrationResponse(m.MigrationId, "data", m.ExecutionDateTime, m.Success, m.ErrorMessage))]);
    }
}
