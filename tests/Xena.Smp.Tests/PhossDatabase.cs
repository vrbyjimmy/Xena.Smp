namespace Xena.Smp.Tests;

/// <summary>
/// Databases that phoss-SMP made: its release 8.8.1 and the version with Access Points, both with the same data, entered
/// through its administration and REST API. The files <c>phoss-*.json</c> are what it answered with them.
/// </summary>
internal static class PhossDatabase
{
    /// <summary>phoss-SMP 8.8.1: the schema <c>smp</c>, the time zone Europe/Vienna.</summary>
    public const string Release = "8.8.1";

    /// <summary>phoss-SMP with Access Points: the schema <c>public</c>, UTC.</summary>
    public const string AccessPoints = "access-points";

    public const string AdminName = "admin@helger.com";

    public const string AdminPassword = "password";

    /// <summary>An administrator with a two-factor login.</summary>
    public const string TwoFactorName = "jana@example.org";

    public const string TwoFactorPassword = "Jana-Secret1";

    /// <summary>The user with the API token, who owns the participant C.</summary>
    public const string TokenUserName = "petr@example.org";

    public const string TokenUserPassword = "Petr-Secret1";

    public const string Token = "takeover-token-of-petr-0123456789";

    public static string TimeZone(string source) => source == Release ? "Europe/Vienna" : "UTC";

    public static string Schema(string source) => source == Release ? "smp" : "public";

    /// <summary>The secret of the two-factor login.</summary>
    public static string TwoFactorSecret(string source) => source == Release ? "TM5L4RHYEJFFVV6V7FOR6JE5Y2RCOC7K" : "Q227WQDRVGQTSNKX44664KI2QMZMAFO6";

    public static string RecoveryCode(string source) => source == Release ? "6j97-vaub-5gkw-0bqz" : "v2uw-lmud-1gir-k27r";

    /// <summary>A copy of the database; <paramref name="version"/> 41 and 42 run the scripts of the next phoss-SMP on it.</summary>
    public static async Task<TestDatabase> CreateAsync(string source, int version = 39, bool useSchema = true)
    {
        var database = await TestDatabase.CreateAsync(initialize: false);
        await database.ExecuteOnServerAsync(ReadResource($"phoss-{source}.sql"), here: true);
        if (useSchema)
        {
            // as the README says: a connection through PgBouncer can not bring its own
            await database.ExecuteOnServerAsync($"ALTER DATABASE {database.Name} SET search_path = {Schema(source)}");
        }

        var scripts = ReadResource("phoss-smp-schema.sql").Split("\n-- V");
        for (var v = 40; v <= version; v++)
        {
            var script = scripts.Single(s => s.StartsWith($"{v}__", StringComparison.Ordinal));
            await database.ExecuteOnServerAsync("-- V" + script, here: true);
            await database.ExecuteOnServerAsync(
                $"INSERT INTO flyway_schema_history SELECT {v}, '{v}', 'x', 'SQL', 'x', 0, 'postgres', now(), 1, true", here: true);
        }

        return database;
    }

    public static string ReadResource(string name)
    {
        using var reader = new StreamReader(typeof(PhossDatabase).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException(name));
        return reader.ReadToEnd();
    }
}
