// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Xena.Smp.Data.Entities;
using Xena.Smp.Paging;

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

    private const string ResultStart = "<result";

    // the start of the XML with everything but the result; a longer description is cut
    private const int HeadLength = 8192;

    /// <summary>Stores a result.</summary>
    public async Task AddAsync(SmpJobResult job, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);
        await using var db = await services.CreateContextAsync(cancellationToken);
        db.LongRunningJobs.Add(new LongRunningJobRow { Id = job.Id, StartDateTime = job.Start, JobType = job.JobType, JobData = ToXml(job, services.TimeZone).ToString(SaveOptions.DisableFormatting) });
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The results of a type, the newest first.</summary>
    public async Task<IReadOnlyList<SmpJobResult>> GetAllAsync(string jobType, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return (await db.LongRunningJobs.AsNoTracking().Where(x => x.JobType == jobType).OrderByDescending(x => x.StartDateTime).ThenBy(x => x.Id).ToListAsync(cancellationToken)).ConvertAll(r => ToDomain(r, services.TimeZone));
    }

    /// <summary>A page of the results of the types (<c>null</c> = all), the newest first, without the results themselves: these can be long.</summary>
    public async Task<PagedResult<SmpJobResult>> GetPageAsync(PagingSpec paging, IReadOnlyCollection<string>? jobTypes = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paging);
        await using var db = await services.CreateContextAsync(cancellationToken);
        var query = db.LongRunningJobs.AsNoTracking();
        if (jobTypes is not null)
        {
            var types = jobTypes.ToArray();
            query = query.Where(x => types.Contains(x.JobType));
        }

        var count = await query.LongCountAsync(cancellationToken);
        var rows = paging.IsEmptyPage ? []
            : await query.OrderByDescending(x => x.StartDateTime).ThenBy(x => x.Id).Skip(paging.Skip).Take(paging.Take)
                // the texts in the XML have "&lt;" for "<": this is the start of the element
                .Select(x => new { x.Id, x.StartDateTime, x.JobType, Head = x.JobData.Substring(0, HeadLength) })
                .ToListAsync(cancellationToken);
        return new PagedResult<SmpJobResult>(rows.ConvertAll(r => ReadHead(services.TimeZone, r.Id, r.StartDateTime, r.JobType, CutResult(r.Head))), count);
    }

    /// <summary>The result of the ID, or <c>null</c>.</summary>
    /// <param name="id">The ID.</param>
    /// <param name="cancellationToken">Cancels it.</param>
    /// <param name="withoutResultOf">Jobs of this type that succeeded come without their result, which is not even read.</param>
    public async Task<SmpJobResult?> GetAsync(string id, CancellationToken cancellationToken = default, string? withoutResultOf = null)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        if (withoutResultOf is not null
            && await db.LongRunningJobs.Where(x => x.Id == id && x.JobType == withoutResultOf).Select(x => new { x.StartDateTime, x.JobType, Head = x.JobData.Substring(0, HeadLength) }).SingleOrDefaultAsync(cancellationToken) is { } found
            && ReadHead(services.TimeZone, id, found.StartDateTime, found.JobType, CutResult(found.Head)) is { Success: true } job)
        {
            return job;
        }

        return await db.LongRunningJobs.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken) is { } row ? ToDomain(row, services.TimeZone) : null;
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
    private static XElement ToXml(SmpJobResult job, SmpTimeZone zone) => new(
        "root",
        new XAttribute("id", job.Id),
        new XAttribute("jobtype", job.JobType),
        new XAttribute("startdt", Format(job.Start, zone)),
        new XAttribute("startinguserid", job.UserId),
        new XAttribute("enddt", Format(job.End, zone)),
        new XAttribute("execsuccess", job.Success ? "true" : "false"),
        new XElement("description", new XElement("text", new XAttribute("locale", "en"), Clean(job.Description))),
        new XElement("result", new XAttribute("type", job.ResultType), Clean(job.Result)));

    private static SmpJobResult ToDomain(LongRunningJobRow row, SmpTimeZone zone)
    {
        var xml = XElement.Parse(row.JobData, LoadOptions.PreserveWhitespace);
        var result = xml.Element("result");
        return new SmpJobResult(
            row.Id,
            row.JobType ?? xml.Attribute("jobtype")?.Value ?? string.Empty,
            xml.Element("description")?.Value.Trim() ?? string.Empty,
            row.StartDateTime,
            ParseTime(xml.Attribute("enddt")?.Value, zone) ?? row.StartDateTime,
            xml.Attribute("execsuccess")?.Value == "true",
            xml.Attribute("startinguserid")?.Value ?? string.Empty,
            result?.Attribute("type")?.Value ?? ResultText,
            result?.Value ?? string.Empty);
    }

    private static string CutResult(string head) => head.IndexOf(ResultStart, StringComparison.Ordinal) is > 0 and var i ? head[..i] : head;

    /// <summary>The job of the start of its XML, which ends before the result.</summary>
    private static SmpJobResult ReadHead(SmpTimeZone zone, string id, DateTimeOffset start, string? jobType, string head)
    {
        var job = new SmpJobResult(id, jobType ?? string.Empty, string.Empty, start, start, false, string.Empty, ResultText, string.Empty);
        try
        {
            using var reader = XmlReader.Create(new StringReader(head));
            reader.MoveToContent();
            job = job with
            {
                JobType = jobType ?? reader.GetAttribute("jobtype") ?? string.Empty,
                End = ParseTime(reader.GetAttribute("enddt"), zone) ?? start,
                Success = reader.GetAttribute("execsuccess") == "true",
                UserId = reader.GetAttribute("startinguserid") ?? string.Empty,
            };
            while (reader.ReadToFollowing("description"))
            {
                while (reader.Read() && reader.NodeType != XmlNodeType.EndElement)
                {
                    if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
                    {
                        return job with { Description = reader.Value.Trim() };
                    }
                }
            }

            return job;
        }
        catch (XmlException)
        {
            // cut off where nothing more is needed
            return job;
        }
    }

    private static string Format(DateTimeOffset time, SmpTimeZone zone) => zone.ToLocal(time).ToString("yyyy-MM-dd'T'HH:mm:ss.fff", CultureInfo.InvariantCulture);

    private static DateTimeOffset? ParseTime(string? text, SmpTimeZone zone)
        => DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var time)
            ? time.Kind == DateTimeKind.Utc ? zone.Convert(time) : zone.FromLocal(time) : null;

    // a message of another server can have characters that XML can not
    private static string Clean(string text) => string.Concat(text.Where(c => XmlConvert.IsXmlChar(c) || char.IsSurrogate(c)));
}
