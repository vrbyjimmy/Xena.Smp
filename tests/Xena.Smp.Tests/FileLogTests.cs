// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xena.Smp.Server;

namespace Xena.Smp.Tests;

/// <summary>The log in files: the days, the sizes, what is deleted, and the settings.</summary>
[TestClass]
public sealed class FileLogTests
{
    private readonly string _root = Directory.CreateTempSubdirectory("xena-smp-log-").FullName;
    private readonly Clock _clock = new() { Now = new DateTimeOffset(2027, 1, 1, 23, 59, 0, TimeSpan.Zero) };

    [TestCleanup]
    public void DeleteFiles() => Directory.Delete(_root, true);

    [TestMethod]
    public void EntriesHaveTimeLevelCategoryAndException()
    {
        using (var log = new SmpFileLog(_root, "smp", 14, 1024 * 1024, _clock))
        {
            var logger = log.CreateLogger("Xena.Test");
            logger.LogWarning("Login of '{User}' failed", "a\r\n2027-01-01 00:00:00.000 INFO  forged");
            logger.LogError(new InvalidOperationException("boom\n2027-01-01 00:00:00.000 INFO  forged"), "It failed");
        }

        CollectionAssert.AreEqual(
            new[]
            {
                "2027-01-01 23:59:00.000 WARN  Xena.Test: Login of 'a\\n2027-01-01 00:00:00.000 INFO  forged' failed",
                "2027-01-01 23:59:00.000 ERROR Xena.Test: It failed",
                "    System.InvalidOperationException: boom",
                "    2027-01-01 00:00:00.000 INFO  forged",
            },
            File.ReadAllLines(Path.Combine(_root, "smp-20270101.log")));
    }

    [TestMethod]
    public void FullFileIsFollowedByAnotherOneAlsoAfterARestart()
    {
        for (var start = 0; start < 2; start++)
        {
            using var log = new SmpFileLog(_root, "smp", 14, 10_000, _clock);
            var logger = log.CreateLogger("Test");
            for (var i = 0; i < 150; i++)
            {
                logger.LogInformation("{Index} {Text}", i, new string('x', 100));
            }
        }

        var files = Directory.GetFiles(_root).Order(StringComparer.Ordinal).Select(f => new FileInfo(f)).ToList();
        Assert.IsGreaterThan(3, files.Count);
        Assert.IsTrue(files.All(f => f.Length < 10_200));
        // only the last one is not full: the restart has gone on with the file that was there
        Assert.AreEqual(1, files.Count(f => f.Length < 10_000));
        Assert.AreEqual(300, files.Sum(f => File.ReadLines(f.FullName).Count()));
        Assert.IsTrue(File.Exists(Path.Combine(_root, "smp-20270101-1.log")));
    }

    [TestMethod]
    public void NewDayHasItsOwnFileAndOldDaysAreDeleted()
    {
        string[] old = ["smp-20261218.log", "smp-20261219.log", "smp-20261219-3.log"];
        string[] kept = ["smp-20261220.log", "other-20200101.log", "smp-notes.log", "smp-20200101-copy.log"];
        foreach (var name in old.Concat(kept))
        {
            File.WriteAllText(Path.Combine(_root, name), name);
        }

        using (var log = new SmpFileLog(_root, "smp", 14, 1024 * 1024, _clock))
        {
            var logger = log.CreateLogger("Test");
            logger.LogInformation("before midnight");
            _clock.Now = _clock.Now.AddMinutes(2);
            logger.LogInformation("after midnight");
        }

        CollectionAssert.AreEquivalent(kept.Concat(["smp-20270101.log", "smp-20270102.log"]).ToArray(), Directory.GetFiles(_root).Select(Path.GetFileName).ToArray());
        StringAssert.EndsWith(File.ReadLines(Path.Combine(_root, "smp-20270102.log")).Single(), "after midnight");
    }

    [TestMethod]
    [DataRow(1_000_000)]
    [DataRow(int.MaxValue)]
    public void VeryManyDaysKeepEverything(int days)
    {
        File.WriteAllText(Path.Combine(_root, "smp-00010101.log"), "old");
        using (var log = new SmpFileLog(_root, "smp", days, 1024, _clock))
        {
            log.CreateLogger("Test").LogInformation("kept");
        }

        Assert.HasCount(2, Directory.GetFiles(_root));
    }

    [TestMethod]
    public void FolderThatCanNotBeWrittenDoesNotStopTheServer()
    {
        var path = Path.Combine(_root, "file");
        File.WriteAllText(path, "no folder");
        using (var log = new SmpFileLog(path, "smp", 14, 1024, _clock))
        {
            log.CreateLogger("Test").LogError("lost");
            log.CreateLogger("Test").LogError("lost too");
        }

        Assert.AreEqual("no folder", File.ReadAllText(path));
    }

    [TestMethod]
    public void EntriesAfterTheEndAreIgnored()
    {
        var log = new SmpFileLog(_root, "smp", 14, 1024, _clock);
        var logger = log.CreateLogger("Test");
        log.Dispose();
        log.Dispose();
        logger.LogError("too late");
        Assert.IsEmpty(Directory.GetFiles(_root));
    }

    [TestMethod]
    public void SettingsOfTheServerWriteIntoTheLogsFolder()
    {
        // the settings the server is delivered with
        var configuration = new ConfigurationBuilder().AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json")).Build();
        Log(configuration, "Xena", LogLevel.Information);
        StringAssert.EndsWith(File.ReadLines(Directory.GetFiles(Path.Combine(_root, "logs"), "smp-*.log").Single()).Single(), "INFO  Xena: hello");
    }

    [TestMethod]
    public void FilesCanHaveTheirOwnLevel()
    {
        var configuration = Configure(("Logging:LogLevel:Default", "Information"), ("Logging:File:LogLevel:Default", "Warning"), ("Logging:File:Path", Path.Combine(_root, "own")));
        Log(configuration, "Xena", LogLevel.Information);
        Assert.IsFalse(Directory.Exists(Path.Combine(_root, "own")));
        Log(configuration, "Xena", LogLevel.Warning);
        Assert.HasCount(1, Directory.GetFiles(Path.Combine(_root, "own")));
    }

    [TestMethod]
    public void WithoutAPathThereAreNoFiles()
    {
        Log(Configure(("Logging:File:Path", "")), "Xena", LogLevel.Error);
        Assert.IsEmpty(Directory.GetFileSystemEntries(_root));
    }

    [TestMethod]
    [DataRow("RetainedDays")]
    [DataRow("MaxFileMegabytes")]
    public void WrongSettingIsRefused(string name)
        => Assert.ThrowsExactly<InvalidOperationException>(() => Log(Configure(("Logging:File:Path", "logs"), ($"Logging:File:{name}", "0")), "Xena", LogLevel.Error));

    private static IConfiguration Configure(params (string Key, string Value)[] settings)
        => new ConfigurationBuilder().AddInMemoryCollection(settings.ToDictionary(s => s.Key, s => (string?)s.Value)).Build();

    private void Log(IConfiguration configuration, string category, LogLevel level)
    {
        var services = new ServiceCollection();
        services.AddLogging(l => l.AddConfiguration(configuration.GetSection("Logging")).AddSmpFileLog(configuration, _root));
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<ILoggerFactory>().CreateLogger(category).Log(level, "hello");
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
