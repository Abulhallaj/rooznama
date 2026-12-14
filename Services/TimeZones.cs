namespace Rooznama.Services;

/// <summary>
/// Time zones the way Google Calendar and iCalendar name them: IANA ids such as "Asia/Tehran". Windows has its own ids, so the
/// event stores the IANA id and this class turns it into a <see cref="TimeZoneInfo"/> when a calculation needs one.
/// </summary>
public static class TimeZones
{
    /// <summary>The IANA id of an id in either form; an id that cannot be converted is returned as it is.</summary>
    public static string ToIana(string id) =>
        id.Contains('/') || !TimeZoneInfo.TryConvertWindowsIdToIanaId(id, out var iana) || iana is null ? id : iana;

    /// <summary>The zone of this computer, as an IANA id.</summary>
    public static string LocalId => ToIana(TimeZoneInfo.Local.Id);

    /// <summary>The zone for an id in either form; null when it is empty or unknown.</summary>
    public static TimeZoneInfo? Find(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException) { }
        if (TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out var windows) && windows is not null)
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(windows); }
            catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException) { }
        }
        return null;
    }

    /// <summary>The same moment on the clock of another zone; a time that does not exist there (the hour skipped by daylight saving) is returned unchanged.</summary>
    public static DateTime Convert(DateTime wall, TimeZoneInfo from, TimeZoneInfo to)
    {
        if (from.Id == to.Id) return wall;
        try { return TimeZoneInfo.ConvertTime(DateTime.SpecifyKind(wall, DateTimeKind.Unspecified), from, to); }
        catch (ArgumentException) { return wall; }
    }

    /// <summary>An event time (clock of the event's zone) on the clock of this computer.</summary>
    public static DateTime ToLocal(DateTime wall, string? eventZoneId) =>
        Find(eventZoneId) is { } zone ? Convert(wall, zone, TimeZoneInfo.Local) : wall;

    /// <summary>A time on the clock of this computer on the clock of the event's zone.</summary>
    public static DateTime FromLocal(DateTime local, string? eventZoneId) =>
        Find(eventZoneId) is { } zone ? Convert(local, TimeZoneInfo.Local, zone) : local;
}
