// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Globalization;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Xena.Smp.Data.Entities;

namespace Xena.Smp.Data.Managers;

/// <summary>The result of a finished job.</summary>
/// <param name="Id">The ID.</param>
/// <param name="JobType">The type, e.g. <c>sml-sync</c>.</param>
/// <param name="Description">What it did.</param>
/// <param name="Start">When it started.</param>
/// <param name="End">When it ended.</param>
/// <param name="Success">Whether it succeeded.</param>
/// <param name="UserId">Who started it.</param>
/// <param name="ResultType"><c>text</c> or <c>xml</c>.</param>
/// <param name="Result">The text or the XML.</param>
public sealed record SmpJobResult(
    string Id, string JobType, string Description, DateTimeOffset Start, DateTimeOffset End, bool Success, string UserId, string ResultType, string Result);

/// <summary>
/// The results of long running jobs (<c>LongRunningJobResultManagerJDBC</c>, table <c>smp_long_running_job</c>), in the
/// XML of phoss-SMP. They are in the database alone, so that every node shows them.
/// </summary>
public sealed class LongRunningJobManager(SmpManagerServices services)
{
    /// <summary>The result type of a text.</summary>
    public const string ResultText = "text";

    /// <summary>The result type of XML.</summary>
    public const string ResultXml = "xml";

    /// <summary>Stores a result.</summary>
    public async Task AddAsync(SmpJobResult job, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);
        await using var db = await services.CreateContextAsync(cancellationToken);
        db.LongRunningJobs.Add(new LongRunningJobRow { Id = job.Id, StartDateTime = job.Start, JobType = job.JobType, JobData = ToXml(job).ToString(SaveOptions.DisableFormatting) });
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The results of a type, the newest first.</summary>
    public async Task<IReadOnlyList<SmpJobResult>> GetAllAsync(string jobType, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return (await db.LongRunningJobs.AsNoTracking().Where(x => x.JobType == jobType).OrderByDescending(x => x.StartDateTime).ThenBy(x => x.Id).ToListAsync(cancellationToken)).ConvertAll(ToDomain);
    }

    /// <summary>The result of the ID, or <c>null</c>.</summary>
    public async Task<SmpJobResult?> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.LongRunningJobs.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken) is { } row ? ToDomain(row) : null;
    }

    /// <summary>Deletes a result. Returns whether it was there.</summary>
    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.LongRunningJobs.Where(x => x.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;
    }

    /// <summary>Deletes the results of a type that started before the time. Returns how many.</summary>
    public async Task<int> DeleteOlderThanAsync(string jobType, DateTimeOffset time, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.LongRunningJobs.Where(x => x.JobType == jobType && x.StartDateTime < time).ExecuteDeleteAsync(cancellationToken);
    }

    // LongRunningJobDataMicroTypeConverter of ph-oton
    private static XElement ToXml(SmpJobResult job) => new(
        "root",
        new XAttribute("id", job.Id),
        new XAttribute("jobtype", job.JobType),
        new XAttribute("startdt", Format(job.Start)),
        new XAttribute("startinguserid", job.UserId),
        new XAttribute("enddt", Format(job.End)),
        new XAttribute("execsuccess", job.Success ? "true" : "false"),
        new XElement("description", new XElement("text", new XAttribute("locale", "en"), Clean(job.Description))),
        new XElement("result", new XAttribute("type", job.ResultType), Clean(job.Result)));

    private static SmpJobResult ToDomain(LongRunningJobRow row)
    {
        var xml = XElement.Parse(row.JobData, LoadOptions.PreserveWhitespace);
        var result = xml.Element("result");
        return new SmpJobResult(
            row.Id,
            row.JobType ?? xml.Attribute("jobtype")?.Value ?? string.Empty,
            xml.Element("description")?.Value.Trim() ?? string.Empty,
            row.StartDateTime,
            DateTimeOffset.TryParse(xml.Attribute("enddt")?.Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var end) ? end : row.StartDateTime,
            xml.Attribute("execsuccess")?.Value == "true",
            xml.Attribute("startinguserid")?.Value ?? string.Empty,
            result?.Attribute("type")?.Value ?? ResultText,
            result?.Value ?? string.Empty);
    }

    private static string Format(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff", CultureInfo.InvariantCulture);

    // a message of another server can have characters that XML can not
    private static string Clean(string text) => string.Concat(text.Where(c => System.Xml.XmlConvert.IsXmlChar(c) || char.IsSurrogate(c)));
}
