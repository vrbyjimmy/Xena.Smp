using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xena.Smp.Server;

namespace Xena.Smp.Tests;

/// <summary>Logins, log levels, statistics, the database, e-mails, the environment and the network tools.</summary>
[TestClass]
public sealed class ServerApiTests : ManagementApiTestBase
{
    private static async Task<AdminApiClient> LoginAsync(SmpTestHost host)
    {
        var client = new AdminApiClient(host.Client);
        await client.LoginAsync(AdminName, Password);
        return client;
    }

    [TestMethod]
    public async Task Logins_AreListedOnAllNodes_AndCanBeEnded()
    {
        var other = await StartAsync();
        var (first, second) = (await LoginAsync(Host), await LoginAsync(other));
        var logins = (await first.GetAsync("/api/logins")).AsArray();
        Assert.HasCount(2, logins);
        Assert.AreEqual(1, logins.Count(l => (bool)l!["isCurrent"]!));
        Assert.IsTrue(logins.All(l => (string?)l!["userName"] == AdminName));

        // it ends at once, on the other node too
        var id = (string)logins.Single(l => !(bool)l!["isCurrent"]!)!["id"]!;
        await first.CallAsync(HttpMethod.Delete, "/api/logins/" + id, expected: HttpStatusCode.NoContent);
        await second.RefusedAsync(HttpStatusCode.Unauthorized, "NotLoggedIn", HttpMethod.Get, "/api/session");
        await first.CallAsync(HttpMethod.Delete, "/api/logins/" + id, expected: HttpStatusCode.NotFound);
        Assert.HasCount(1, (await first.GetAsync("/api/logins")).AsArray());

        // a change of the password ends the others, and keeps this one in the list
        await second.LoginAsync(AdminName, Password);
        await first.CallAsync(HttpMethod.Put, "/api/account/password", new { currentPassword = Password, newPassword = "Other-Pass2" }, HttpStatusCode.NoContent);
        var left = (await first.GetAsync("/api/logins")).AsArray();
        Assert.IsTrue((bool)left.Single()!["isCurrent"]!);
    }

    [TestMethod]
    public async Task Logins_AreHiddenByTheConfiguration()
    {
        var host = await StartAsync(new() { ["Smp:Administration:ShowSessions"] = "false", ["Smp:Administration:NetworkTools"] = "false" });
        var admin = await LoginAsync(host);
        await admin.CallAsync(HttpMethod.Get, "/api/logins", expected: HttpStatusCode.NotFound);
        await admin.CallAsync(HttpMethod.Post, "/api/tools/ports", new { host = "127.0.0.1", ports = "1" }, HttpStatusCode.NotFound);
        await admin.CallAsync(HttpMethod.Post, "/api/tools/http", new { url = "https://example.org/", @as = "sml" }, HttpStatusCode.NotFound);
    }

    [TestMethod]
    public async Task LogLevel_CountsAtOnce_AndOnTheOtherNodesSoon()
    {
        var settings = new Dictionary<string, string?> { ["Logging:LogLevel:Default"] = "Warning", ["Logging:LogLevel:Own"] = "Error", ["Logging:Capture:LogLevel:Own"] = "Critical", ["Logging:Capture:LogLevel:Th"] = "Warning", ["Logging:LogLevel:Quiet"] = "Error" };
        var capture = new Capture();
        var host = await StartAsync(settings, services: s => s.AddSingleton<ILoggerProvider>(capture));
        var other = await StartAsync(settings);
        var admin = await LoginAsync(host);
        var logger = host.Get<ILoggerFactory>().CreateLogger("Own.Part");
        Assert.IsFalse(logger.IsEnabled(LogLevel.Error));

        var levels = (await admin.CallAsync(HttpMethod.Put, "/api/log-levels", new { category = "own", level = "debug" })).AsArray();
        var own = levels.Single(l => (string?)l!["category"] == "own")!;
        Assert.AreEqual("error", (string?)own["configured"]);
        Assert.IsTrue((bool)own["isSet"]!);
        Assert.IsTrue(logger.IsEnabled(LogLevel.Debug));
        Assert.IsFalse(logger.IsEnabled(LogLevel.Trace));
        logger.LogDebug("seen");
        Assert.Contains("seen", capture.Messages);

        await other.Get<SmpLogLevelWatcher>().ReadAsync(CancellationToken.None);
        Assert.IsTrue(other.Get<SmpLogLevels>().Levels.ContainsKey("OWN"));
        levels = (await admin.CallAsync(HttpMethod.Put, "/api/log-levels", new { category = "Own", level = (string?)null })).AsArray();
        Assert.IsFalse(levels.Any(l => (bool)l!["isSet"]!));
        Assert.IsFalse(logger.IsEnabled(LogLevel.Error));
        foreach (var wrong in new[] { "a b", "*.Sml.*" })
        {
            await admin.RefusedAsync(HttpStatusCode.BadRequest, "InvalidCategory", HttpMethod.Put, "/api/log-levels", new { category = wrong, level = "debug" });
        }

        // a rule of the provider alone does not win, and a broken one in the database does no harm
        await admin.CallAsync(HttpMethod.Put, "/api/log-levels", new { category = "Third", level = "trace" });
        Assert.IsTrue(host.Get<ILoggerFactory>().CreateLogger("Third.Part").IsEnabled(LogLevel.Trace));

        // all others are those without a rule
        await admin.CallAsync(HttpMethod.Put, "/api/log-levels", new { category = "", level = "debug" });
        Assert.IsTrue(host.Get<ILoggerFactory>().CreateLogger("Loud").IsEnabled(LogLevel.Debug));
        Assert.IsFalse(host.Get<ILoggerFactory>().CreateLogger("Quiet").IsEnabled(LogLevel.Warning));
        host.Get<SmpLogLevels>().Set(new Dictionary<string, string> { ["*.*"] = "Debug" });
        Assert.IsFalse(host.Get<ILoggerFactory>().CreateLogger("Fourth").IsEnabled(LogLevel.Debug));
    }

    [TestMethod]
    public async Task StatisticsDatabaseAndSystem_AreTold()
    {
        var host = await StartAsync();
        var admin = await LoginAsync(host);
        using (await host.Client.GetAsync("/iso6523-actorid-upis::9915:nobody"))
        {
            // counted
        }

        var statistics = await admin.GetAsync("/api/statistics");
        var request = statistics["requests"]!.AsArray().Single(r => (string?)r!["status"] == "404")!;
        Assert.AreEqual("GET", (string?)request["method"]);
        Assert.AreEqual(1, (int)request["count"]!);
        Assert.Contains("Read the log levels", statistics["tasks"]!.ToJsonString());

        var database = await admin.GetAsync("/api/database");
        Assert.StartsWith("PostgreSQL", (string)database["version"]!);
        Assert.IsGreaterThan(0, (long)database["size"]!);
        Assert.Contains("LoginsAndLogLevels", database["migrations"]!.ToJsonString());
        Assert.Contains("xena-smp-predefined-data", database["migrations"]!.ToJsonString());

        Environment.SetEnvironmentVariable("XENA_TEST_PASSWORD", "hidden-1");
        Environment.SetEnvironmentVariable("XENA_TEST_TEXT", "shown-1");
        var system = (await admin.GetAsync("/api/system-information")).ToJsonString();
        Assert.Contains("shown-1", system);
        Assert.Contains(".NET", system);
        Assert.DoesNotContain("hidden-1", system);
        Assert.DoesNotContain("__Secure-xena-smp", system);

        var without = await StartAsync(new() { ["Smp:Administration:ShowEnvironmentVariables"] = "false" });
        Assert.DoesNotContain("shown-1", (await (await LoginAsync(without)).GetAsync("/api/system-information")).ToJsonString());
    }

    [TestMethod]
    [DataRow("PGPASSWORD", "x", true)]
    [DataRow("SMTP_PWD", "x", true)]
    [DataRow("DATABASE", "Host=db;Password=x", true)]
    [DataRow("PROXY", "http://user:x@proxy/", true)]
    [DataRow("Cookie", "x", true)]
    [DataRow("PATH", "/usr/bin", false)]
    public void Secrets_AreFound(string name, string value, bool isSecret) => Assert.AreEqual(isSecret, Server.Administration.SmpSystemInformation.IsSecret(name, value));

    [TestMethod]
    public async Task Errors_AreSentByMail_OnceAnHour_AndAgainWhenItFailed()
    {
        using var smtp = new FakeSmtp();
        var host = await StartAsync(new()
        {
            ["Smp:Mail:Host"] = "127.0.0.1", ["Smp:Mail:Port"] = smtp.Port.ToString(System.Globalization.CultureInfo.InvariantCulture), ["Smp:Mail:StartTls"] = "false",
            ["Smp:Mail:From"] = "smp@example.org", ["Smp:Mail:To"] = "a@example.org, b@example.org",
        });
        var admin = await LoginAsync(host);
        var mailer = host.Get<SmpErrorMailer>();
        var logger = host.Get<ILoggerFactory>().CreateLogger("My.Part");
        logger.LogWarning("not this");
        logger.LogError(new InvalidOperationException("the reason"), "It broke");
        await mailer.SendErrorsAsync(CancellationToken.None);
        logger.LogError(new InvalidOperationException("the reason"), "It broke again");
        await mailer.SendErrorsAsync(CancellationToken.None);
        var mail = smtp.Mails.Single();
        foreach (var part in new[] { "a@example.org", "b@example.org", "My.Part", "It broke", "the reason" })
        {
            Assert.Contains(part, mail);
        }

        Assert.DoesNotContain("not this", mail);
        Assert.DoesNotContain("again", mail);

        smtp.IsRefusing = true;
        logger.LogError(new EventId(7), "Another one");
        await mailer.SendErrorsAsync(CancellationToken.None);
        var failed = (await admin.GetAsync("/api/mails"))["failed"]!.AsArray().Single()!;
        Assert.Contains("Another one", (string)failed["body"]!);
        await admin.CallAsync(HttpMethod.Post, $"/api/mails/{failed["id"]}/send", expected: HttpStatusCode.ServiceUnavailable);
        await admin.CallAsync(HttpMethod.Post, "/api/mails/test", expected: HttpStatusCode.ServiceUnavailable);
        smtp.IsRefusing = false;
        await admin.CallAsync(HttpMethod.Post, $"/api/mails/{failed["id"]}/send", expected: HttpStatusCode.NoContent);
        await admin.CallAsync(HttpMethod.Post, "/api/mails/test", expected: HttpStatusCode.NoContent);
        Assert.IsEmpty((await admin.GetAsync("/api/mails"))["failed"]!.AsArray());
        Assert.HasCount(3, smtp.Mails);
        await admin.CallAsync(HttpMethod.Delete, "/api/mails/x", expected: HttpStatusCode.NotFound);

        // another cause at the same place of the log is another error
        logger.LogError(new InvalidOperationException("the reason"), "It broke");
        logger.LogError(new TimeoutException("too slow"), "It broke");
        smtp.NeedsLogin = true;
        await mailer.SendErrorsAsync(CancellationToken.None);
        var body = (string)(await admin.GetAsync("/api/mails"))["failed"]!.AsArray().Single()!["body"]!;
        Assert.Contains("too slow", body);
        Assert.DoesNotContain("the reason", body);
        smtp.NeedsLogin = false;

        // the last errors go out when the server stops
        logger.LogError(new EventId(8), "The last one");
        await mailer.StopAsync(CancellationToken.None);
        Assert.Contains("The last one", smtp.Mails[^1]);
    }

    [TestMethod]
    public async Task Errors_ThatWereHeldBack_AreToldAfterTheHour()
    {
        using var smtp = new FakeSmtp();
        var clock = new TestClock();
        var host = await StartAsync(
            new()
            {
                ["Smp:Mail:Host"] = "127.0.0.1", ["Smp:Mail:Port"] = smtp.Port.ToString(System.Globalization.CultureInfo.InvariantCulture), ["Smp:Mail:StartTls"] = "false",
                ["Smp:Mail:From"] = "smp@example.org", ["Smp:Mail:To"] = "a@example.org",
            },
            services: s => s.AddSingleton<TimeProvider>(clock));
        var mailer = host.Get<SmpErrorMailer>();
        var logger = host.Get<ILoggerFactory>().CreateLogger("My.Part");
        logger.LogError("The harmless one");
        await mailer.SendErrorsAsync(CancellationToken.None);
        logger.LogError("The serious one");
        logger.LogError("The serious one");
        await mailer.SendErrorsAsync(CancellationToken.None);
        Assert.HasCount(1, smtp.Mails);
        clock.Now += TimeSpan.FromHours(1);
        await mailer.SendErrorsAsync(CancellationToken.None);
        Assert.HasCount(2, smtp.Mails);
        Assert.Contains("The serious one", smtp.Mails[1]);
        Assert.Contains("2 times since", smtp.Mails[1]);
        await mailer.SendErrorsAsync(CancellationToken.None);
        Assert.HasCount(2, smtp.Mails);

        // one that is cut off by the stop is sent at the end
        logger.LogError("Cut off");
        using var stopped = new CancellationTokenSource();
        smtp.OnConnect = stopped.Cancel;
        await Assert.ThrowsAsync<OperationCanceledException>(() => mailer.SendErrorsAsync(stopped.Token));
        smtp.OnConnect = null;
        await mailer.StopAsync(CancellationToken.None);
        Assert.Contains("Cut off", smtp.Mails[^1]);
    }

    [TestMethod]
    public async Task PeriodicService_ThatFailsWhileTheServerStops_DoesNotFailTheStop()
    {
        using var service = new FailingAtStop();
        await service.StartAsync(CancellationToken.None);
        await service.Started.Task;
        await service.StopAsync(CancellationToken.None);
        Assert.IsTrue(service.ExecuteTask!.IsCompletedSuccessfully);
    }

    private sealed class FailingAtStop() : SmpPeriodicService("Failing", TimeSpan.FromHours(1), new SmpPeriodicTasks(), TimeProvider.System, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance)
    {
        public TaskCompletionSource Started { get; } = new();

        protected override bool RunsAtStart => true;

        protected override async Task RunAsync(CancellationToken cancellationToken)
        {
            Started.SetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw new InvalidOperationException("no database");
        }
    }

    [TestMethod]
    public async Task NetworkTools_TellWhatTheServerReaches()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var (open, closed) = (((IPEndPoint)listener.LocalEndpoint).Port, TestGarnet.GetFreePort());
        var host = await StartAsync();
        var admin = await LoginAsync(host);
        var ports = (await admin.CallAsync(HttpMethod.Post, "/api/tools/ports", new { host = "127.0.0.1", ports = $"{open}, {closed}" }))["ports"]!.AsArray();
        Assert.IsTrue((bool)ports[0]!["isOpen"]!);
        Assert.IsFalse((bool)ports[1]!["isOpen"]!);
        Assert.IsNotNull(ports[1]!["error"]);
        await admin.RefusedAsync(HttpStatusCode.BadRequest, "InvalidPorts", HttpMethod.Post, "/api/tools/ports", new { host = "127.0.0.1", ports = "0" });
        await admin.RefusedAsync(HttpStatusCode.BadRequest, "InvalidUrl", HttpMethod.Post, "/api/tools/http", new { url = "file:///etc/passwd", @as = "sml" });

        await admin.RefusedAsync(HttpStatusCode.BadRequest, "UnknownHost", HttpMethod.Post, "/api/tools/ports", new { host = "0.0.0.0", ports = "80" });
        Assert.Contains("this machine", (string)(await admin.CallAsync(HttpMethod.Post, "/api/tools/http", new { url = "http://user:hidden@169.254.169.254/x?y", @as = "sml" }))["error"]!);
        Assert.DoesNotContain("hidden", (await admin.GetAsync("/api/audit")).ToJsonString());

        // the tests have no network
        var answer = await admin.CallAsync(HttpMethod.Post, "/api/tools/http", new { url = "https://sml.example.org/", @as = "otherSmp" });
        Assert.IsNotNull(answer["error"]);
        Assert.IsNull(answer["status"]);
    }

    [ProviderAlias("Capture")]
    private sealed class Capture : ILoggerProvider, ILogger
    {
        public List<string> Messages { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public void Dispose()
        {
            // nothing to free
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
    }

    /// <summary>A mail server that keeps what it gets.</summary>
    private sealed class FakeSmtp : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

        public FakeSmtp()
        {
            _listener.Start();
            _ = RunAsync();
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public bool IsRefusing { get; set; }

        public bool NeedsLogin { get; set; }

        public Action? OnConnect { get; set; }

        public List<string> Mails { get; } = [];

        public void Dispose() => _listener.Dispose();

        private async Task RunAsync()
        {
            try
            {
                while (true)
                {
                    using var client = await _listener.AcceptTcpClientAsync();
                    await ServeAsync(client);
                }
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
            {
                // the test has ended
            }
        }

        private async Task ServeAsync(TcpClient client)
        {
            try
            {
                using var reader = new StreamReader(client.GetStream(), Encoding.UTF8);
                await using var writer = new StreamWriter(client.GetStream(), new UTF8Encoding(false)) { NewLine = "\r\n", AutoFlush = true };
                OnConnect?.Invoke();
                await writer.WriteLineAsync("220 test");
                while (await reader.ReadLineAsync() is { } line)
                {
                    if (line == "DATA")
                    {
                        await writer.WriteLineAsync("354 go on");
                        var mail = new StringBuilder();
                        while (await reader.ReadLineAsync() is { } text && text != ".")
                        {
                            mail.AppendLine(text);
                        }

                        Mails.Add(mail.ToString());
                    }

                    await writer.WriteLineAsync(line.StartsWith("MAIL", StringComparison.Ordinal) && NeedsLogin ? "530 log in" : line.StartsWith("MAIL", StringComparison.Ordinal) && IsRefusing ? "550 no" : line == "QUIT" ? "221 bye" : "250 ok");
                }
            }
            catch (IOException)
            {
                // the client went away; the next one is served
            }
        }
    }
}
