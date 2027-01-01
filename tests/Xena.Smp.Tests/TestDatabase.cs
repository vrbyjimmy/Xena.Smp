using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xena.Smp.Data;
using Xena.Smp.Data.Security;
using Xena.Smp.Domain;
using Xena.Smp.Hooks;
using Xena.Smp.Identifiers;

namespace Xena.Smp.Tests;

/// <summary>
/// A database of its own on the PostgreSQL of XENA_SMP_TEST_POSTGRES, dropped at the end. The SMP connects to it through
/// the PgBouncer of XENA_SMP_TEST_PGBOUNCER, as deployed (see tests/pgbouncer).
/// </summary>
internal sealed class TestDatabase : IAsyncDisposable
{
    private readonly string _server;
    private readonly string _name = "xena_smp_test_" + Guid.NewGuid().ToString("N");

    private TestDatabase()
    {
        _server = Environment.GetEnvironmentVariable("XENA_SMP_TEST_POSTGRES") is { Length: > 0 } value
            ? value
            : "Host=localhost;Port=5432;Username=postgres;Password=postgres";
        var pgBouncer = Environment.GetEnvironmentVariable("XENA_SMP_TEST_PGBOUNCER") is { Length: > 0 } bouncer
            ? bouncer
            : "Host=localhost;Port=6432;Username=postgres;Password=postgres";
        ConnectionString = new NpgsqlConnectionStringBuilder(pgBouncer) { Database = _name }.ConnectionString;
        var services = new ServiceCollection()
            .AddSingleton<TimeProvider>(Clock)
            .AddSingleton<IRegistrationHook>(Hook)
            .AddSingleton<ISmpChangeListener>(Listener)
            .AddLogging()
            .AddSmpData(ConnectionString);
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddSmpIdentity();
        Services = services.BuildServiceProvider();
    }

    public string ConnectionString { get; }

    public string Name => _name;

    public TestClock Clock { get; } = new();

    public TestHook Hook { get; } = new();

    public TestListener Listener { get; } = new();

    public ServiceProvider Services { get; }

    public static async Task<TestDatabase> CreateAsync(bool initialize = true, bool create = true, string? characters = null)
    {
        var database = new TestDatabase();
        if (create)
        {
            await database.ExecuteOnServerAsync($"CREATE DATABASE {database._name}" + (characters is null ? string.Empty : $" TEMPLATE template0 ENCODING 'UTF8' LC_COLLATE '{characters}' LC_CTYPE '{characters}'"));
        }

        if (initialize)
        {
            await database.Get<SmpDatabaseInitializer>().InitializeAsync();
        }

        return database;
    }

    public T Get<T>()
        where T : notnull
        => Services.GetRequiredService<T>();

    public Task<SmpDbContext> OpenAsync() => Get<IDbContextFactory<SmpDbContext>>().CreateDbContextAsync();

    /// <summary>Runs SQL as another program would.</summary>
    public async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>The first column of a query as text.</summary>
    public async Task<List<string>> QueryAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();
        while (await reader.ReadAsync())
        {
            values.Add(reader.IsDBNull(0) ? "NULL" : Convert.ToString(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)!);
        }

        return values;
    }

    /// <summary>The actions of the audit trail in order, a failed one with a leading "!".</summary>
    public async Task<List<string>> GetAuditAsync()
    {
        await using var db = await OpenAsync();
        return await db.AuditItems.OrderBy(x => x.Id).Select(x => (x.Success ? "" : "!") + x.ActionType + " " + x.Action).ToListAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        await using (var connection = new NpgsqlConnection(ConnectionString))
        {
            NpgsqlConnection.ClearPool(connection);
        }

        await ExecuteOnServerAsync($"DROP DATABASE IF EXISTS {_name} WITH (FORCE)");
    }

    /// <summary>Makes the database refuse every write, as a replica does.</summary>
    public async Task RefuseWritesAsync()
    {
        await ExecuteOnServerAsync($"ALTER DATABASE \"{_name}\" SET default_transaction_read_only = on");

        // the connections of the pooler are made anew to get the setting
        await ExecuteOnServerAsync($"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{_name}'");
        for (var i = 0; ; i++)
        {
            try
            {
                if ((await QueryAsync("SHOW transaction_read_only")).Single() == "on")
                {
                    return;
                }
            }
            catch (NpgsqlException) when (i < 100)
            {
                // a connection that was ended
            }

            Assert.IsLessThan(100, i, "The database still takes writes");
            await Task.Delay(50);
        }
    }

    /// <summary>Runs SQL without PgBouncer, in the database "postgres" or in this one.</summary>
    public async Task ExecuteOnServerAsync(string sql, bool here = false)
    {
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(_server) { Database = here ? _name : "postgres", Pooling = false }.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}

/// <summary>A clock that stands until a test moves it.</summary>
internal sealed class TestClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 7, 1, 10, 20, 30, 123, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Now;

    public DateTimeOffset Advance()
    {
        Now = Now.AddMinutes(1);
        return Now;
    }
}

/// <summary>Records the calls to the SML and fails when told to.</summary>
internal sealed class TestHook : IRegistrationHook, IRegistration
{
    public Task<IRegistration?> PrepareAsync(CancellationToken cancellationToken = default) => Task.FromResult<IRegistration?>(this);

    public void Dispose()
    {
    }

    public List<string> Calls { get; } = [];

    public bool Fail { get; set; }

    public Exception? UndoFailure { get; set; }

    /// <summary>Runs inside the registration, e.g. to let the database fail after it.</summary>
    public Func<Task>? DuringCall { get; set; }

    public Task<Func<Task>> CreateServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default) => CallAsync("create", participantId);

    public Task<Func<Task>> DeleteServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default) => CallAsync("delete", participantId);

    public Task SetRegistrationAsync(ParticipantIdentifier participantId, bool register, CancellationToken cancellationToken = default) => CallAsync(register ? "register" : "unregister", participantId);

    private async Task<Func<Task>> CallAsync(string call, ParticipantIdentifier participantId)
    {
        Calls.Add(call + " " + participantId);
        if (Fail)
        {
            throw new RegistrationHookException("The SML refused");
        }

        if (DuringCall is { } action)
        {
            await action();
        }

        return () => UndoAsync("undo-" + call, participantId);
    }

    private Task UndoAsync(string call, ParticipantIdentifier participantId)
    {
        Calls.Add(call + " " + participantId);
        return UndoFailure is null ? Task.CompletedTask : Task.FromException(UndoFailure);
    }
}

/// <summary>Records the notifications.</summary>
internal sealed class TestListener : ISmpChangeListener
{
    public List<string> Calls { get; } = [];

    public Task ServiceGroupCreatedAsync(SmpServiceGroup serviceGroup, bool createdInSml) => AddAsync($"sg-created {serviceGroup.Id} {createdInSml}");

    public Task ServiceGroupUpdatedAsync(ParticipantIdentifier participantId) => AddAsync($"sg-updated {participantId}");

    public Task ServiceGroupDeletedAsync(ParticipantIdentifier participantId, bool deletedInSml) => AddAsync($"sg-deleted {participantId} {deletedInSml}");

    public Task ServiceInformationSavedAsync(SmpServiceInformation serviceInformation, bool created) => AddAsync($"si-saved {serviceInformation.Id} {created}");

    public Task ServiceInformationDeletedAsync(ParticipantIdentifier participantId, DocumentTypeIdentifier documentTypeId) => AddAsync($"si-deleted {participantId}-{documentTypeId}");

    public Task RedirectSavedAsync(SmpRedirect redirect, bool created) => AddAsync($"redirect-saved {redirect.Id} {created}");

    public Task RedirectDeletedAsync(ParticipantIdentifier participantId, DocumentTypeIdentifier documentTypeId) => AddAsync($"redirect-deleted {participantId}-{documentTypeId}");

    public Task BusinessCardSavedAsync(SmpBusinessCard businessCard, bool syncToDirectory) => AddAsync($"card-saved {businessCard.Id} {syncToDirectory}");

    public Task BusinessCardDeletedAsync(ParticipantIdentifier participantId, bool syncToDirectory) => AddAsync($"card-deleted {participantId} {syncToDirectory}");

    public Task EndpointsChangedAsync() => AddAsync("endpoints-changed");

    private Task AddAsync(string call)
    {
        Calls.Add(call);
        return Task.CompletedTask;
    }
}
