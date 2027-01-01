// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

namespace Xena.Smp;

/// <summary>
/// The time zone of the SMP (<c>smp.timezone</c> of phoss-SMP). The database has times without a zone, and some texts of
/// requests have none either: both are local times of this zone.
/// </summary>
public sealed class SmpTimeZone(TimeZoneInfo zone)
{
    /// <summary>UTC, the default.</summary>
    public static readonly SmpTimeZone Utc = new(TimeZoneInfo.Utc);

    private readonly TimeZoneInfo _zone = zone ?? throw new ArgumentNullException(nameof(zone));

    /// <summary>The ID of the zone, e.g. <c>Europe/Prague</c>.</summary>
    public string Id => _zone.Id;

    /// <summary>Whether the zone is UTC.</summary>
    public bool IsUtc { get; } = zone.Equals(TimeZoneInfo.Utc);

    /// <summary>The zone of an ID of the IANA database (or of Windows); nothing = UTC.</summary>
    /// <exception cref="InvalidOperationException">There is no such zone.</exception>
    public static SmpTimeZone Of(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Trim() is "UTC" or "Z" or "Etc/UTC")
        {
            return Utc;
        }

        return TimeZoneInfo.TryFindSystemTimeZoneById(id.Trim(), out var zone)
            ? new SmpTimeZone(zone)
            : throw new InvalidOperationException($"Unknown time zone '{id}'");
    }

    /// <summary>The same time with the offset of the zone.</summary>
    public DateTimeOffset Convert(DateTimeOffset time) => IsUtc ? time.ToUniversalTime() : TimeZoneInfo.ConvertTime(time, _zone);

    /// <summary>The local time of the zone, as the database has it.</summary>
    public DateTime ToLocal(DateTimeOffset time) => DateTime.SpecifyKind(Convert(time).DateTime, DateTimeKind.Unspecified);

    /// <summary>
    /// The time of a local time of the zone. In the hour that comes twice at the end of the summer time it is the later
    /// one; a time in the hour left out at its start is as much later (both as phoss-SMP prints them).
    /// </summary>
    public DateTimeOffset FromLocal(DateTime local)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (IsUtc)
        {
            return new DateTimeOffset(local, TimeSpan.Zero);
        }

        // in the gap GetUtcOffset gives the offset before it: the same moment, told with the offset after it
        var offset = _zone.GetUtcOffset(local);
        if (local.Ticks - offset.Ticks < 0 || local.Ticks - offset.Ticks > DateTime.MaxValue.Ticks)
        {
            // the first and the last day that exist
            return new DateTimeOffset(local, TimeSpan.Zero);
        }

        var time = new DateTimeOffset(local, offset);
        return _zone.IsInvalidTime(local) ? Convert(time) : time;
    }

    /// <summary>The start of a day in the zone.</summary>
    public DateTimeOffset StartOf(DateOnly day) => FromLocal(day.ToDateTime(TimeOnly.MinValue));
}
