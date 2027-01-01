// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace Xena.Smp.Sml;

/// <summary>The counts of a comparison of the service groups with the SML.</summary>
public sealed record SmlSyncResult(
    DateTimeOffset Start,
    DateTimeOffset End,
    string SmlId,
    string SmpId,
    int SmlPageCount,
    int SmlParticipantCount,
    int LocalParticipantCount,
    int MissingInSmlCount,
    int OrphansInSmlCount)
{
    /// <summary>Whether the SML has none of the local participants: what an SMP looks like that was unregistered and registered again.</summary>
    public bool AreAllLocalParticipantsMissing => LocalParticipantCount > 0 && MissingInSmlCount == LocalParticipantCount;
}

/// <summary>Compares the local participants with the pages of the SML.</summary>
public sealed class SmlSyncDiffer
{
    private readonly HashSet<string> _notSeen;
    private readonly List<string> _all = [];
    private readonly List<string> _unknown = [];

    /// <summary>Starts with the local participants (URI encoded).</summary>
    public SmlSyncDiffer(IEnumerable<string> localIds)
    {
        _notSeen = new HashSet<string>(localIds, StringComparer.Ordinal);
        LocalCount = _notSeen.Count;
    }

    /// <summary>The number of local participants at the start.</summary>
    public int LocalCount { get; }

    /// <summary>All participants of the SML.</summary>
    public IReadOnlyList<string> AllInSml => _all;

    /// <summary>Takes a participant of the SML.</summary>
    public void Add(string id)
    {
        _all.Add(id);
        if (!_notSeen.Remove(id))
        {
            _unknown.Add(id);
        }
    }

    /// <summary>
    /// The differences. Reading the SML takes time, in which service groups are created and deleted: with the local
    /// participants of now these are not reported.
    /// </summary>
    public (IReadOnlyList<string> MissingInSml, IReadOnlyList<string> OrphansInSml) GetDifferences(IReadOnlySet<string> localIdsNow)
    {
        ArgumentNullException.ThrowIfNull(localIdsNow);
        return ([.. _notSeen.Where(localIdsNow.Contains).Order(StringComparer.Ordinal)], [.. _unknown.Where(id => !localIdsNow.Contains(id))]);
    }
}

/// <summary>The report of a comparison: a ZIP file with a summary and the lists of participants, one per line, as that of phoss-SMP.</summary>
public static class SmlSyncReport
{
    /// <summary>The entry of the summary.</summary>
    public const string EntrySummary = "summary.xml";

    /// <summary>The entry of all participants the SML has: what is needed to register them again.</summary>
    public const string EntryAllInSml = "all-in-sml.txt";

    /// <summary>The entry of the participants missing in the SML.</summary>
    public const string EntryMissingInSml = "missing-in-sml.txt";

    /// <summary>The entry of the participants only the SML has.</summary>
    public const string EntryOrphansInSml = "orphans-in-sml.txt";

    /// <summary>Makes the summary.</summary>
    public static XElement CreateSummary(SmlSyncResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return new XElement(
            "sml-sync-report",
            new XAttribute("version", "1.0"),
            new XElement("run", new XAttribute("start", Format(result.Start)), new XAttribute("end", Format(result.End)), new XAttribute("duration", System.Xml.XmlConvert.ToString(result.End - result.Start))),
            new XElement("sml", new XAttribute("id", result.SmlId)),
            new XElement("smp", new XAttribute("id", result.SmpId)),
            new XElement(
                "counts",
                new XAttribute("sml-pages", result.SmlPageCount),
                new XAttribute("sml-participants", result.SmlParticipantCount),
                new XAttribute("local-participants", result.LocalParticipantCount),
                new XAttribute("missing-in-sml", result.MissingInSmlCount),
                new XAttribute("orphans-in-sml", result.OrphansInSmlCount)),
            result.AreAllLocalParticipantsMissing
                ? new XElement(
                    "note",
                    "All local participants are missing at the SML. Unregistering an SMP from the SML deletes all of its participants, so this is the signature of an SMP that was unregistered and re-registered - and not of a broken SML connection.")
                : null);
    }

    /// <summary>Reads the summary.</summary>
    /// <exception cref="FormatException">It is none.</exception>
    public static SmlSyncResult ReadSummary(XElement summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        string Get(string element, string attribute) => summary.Element(element)?.Attribute(attribute)?.Value ?? throw new FormatException($"The summary has no {element}/@{attribute}");
        int Count(string attribute) => int.Parse(Get("counts", attribute), CultureInfo.InvariantCulture);
        DateTimeOffset Time(string attribute) => DateTimeOffset.Parse(Get("run", attribute), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
        return new SmlSyncResult(
            Time("start"), Time("end"), Get("sml", "id"), Get("smp", "id"),
            Count("sml-pages"), Count("sml-participants"), Count("local-participants"), Count("missing-in-sml"), Count("orphans-in-sml"));
    }

    /// <summary>Makes the ZIP file.</summary>
    public static byte[] CreateZip(SmlSyncResult result, IEnumerable<string> allInSml, IEnumerable<string> missingInSml, IEnumerable<string> orphansInSml)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            WriteLines(zip, EntrySummary, [CreateSummary(result).ToString()]);
            WriteLines(zip, EntryAllInSml, allInSml);
            WriteLines(zip, EntryMissingInSml, missingInSml);
            WriteLines(zip, EntryOrphansInSml, orphansInSml);
        }

        return stream.ToArray();
    }

    /// <summary>Reads a list of the ZIP file.</summary>
    /// <exception cref="InvalidDataException">The entry is not there.</exception>
    public static IReadOnlyList<string> ReadLines(byte[] zipFile, string entryName)
    {
        using var zip = new ZipArchive(new MemoryStream(zipFile, false), ZipArchiveMode.Read);
        var entry = zip.GetEntry(entryName) ?? throw new InvalidDataException($"The report has no '{entryName}'");
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        var lines = new List<string>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 0)
            {
                lines.Add(line);
            }
        }

        return lines;
    }

    private static void WriteLines(ZipArchive zip, string entryName, IEnumerable<string> lines)
    {
        using var writer = new StreamWriter(zip.CreateEntry(entryName).Open(), new UTF8Encoding(false));
        foreach (var line in lines)
        {
            writer.Write(line);
            writer.Write('\n');
        }
    }

    private static string Format(DateTimeOffset time) => time.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
}

/// <summary>How the differences of a report are repaired.</summary>
public enum SmlRepairAction
{
    /// <summary>Registers the missing participants in the SML (ID <c>registermissing</c>).</summary>
    RegisterMissing,

    /// <summary>Removes the participants without a service group from the SML (ID <c>removeorphans</c>).</summary>
    RemoveOrphans,

    /// <summary>Creates the service groups of the participants that only the SML has (ID <c>createlocally</c>).</summary>
    CreateLocally,
}

/// <summary>The IDs of the repair actions, as those of phoss-SMP.</summary>
public static class SmlRepairActions
{
    /// <summary>The ID of the action.</summary>
    public static string GetId(this SmlRepairAction action) => action switch
    {
        SmlRepairAction.RegisterMissing => "registermissing",
        SmlRepairAction.RemoveOrphans => "removeorphans",
        _ => "createlocally",
    };

    /// <summary>The list of the report with the participants of the action.</summary>
    public static string GetReportEntry(this SmlRepairAction action)
        => action == SmlRepairAction.RegisterMissing ? SmlSyncReport.EntryMissingInSml : SmlSyncReport.EntryOrphansInSml;
}
