using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace Rooznama.Services;

// How an event repeats, shaped like an iCalendar RRULE (RFC 5545), which is what Google Calendar stores. The anchor of a rule
// (the weekday, the day of the month, the month and day of a year) is never stored: it is always the event's own start, exactly as
// in an RRULE, so changing an event's date never leaves a rule pointing at the old one. Nothing here depends on the UI.

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RecurrenceFrequency { None, Daily, Weekly, Monthly, Yearly }

/// <summary>
/// The calendar a monthly or yearly rule counts in. Google can only repeat by the Gregorian calendar (an RRULE); a Shamsi or
/// Hijri rule stays a local rule and is sent as separate events when syncing.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RecurrenceCalendar { Gregorian, Jalali, Hijri }

/// <summary>Which day a monthly rule picks, the same four choices Google Calendar's custom repetition has.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MonthlyPattern { DayOfMonth, LastDayOfMonth, NthWeekday, LastWeekday }

/// <summary>The year, month and day of a date in some calendar; null when that calendar has no date for the day.</summary>
public delegate (int Year, int Month, int Day)? CalendarFields(DateTime date);

public static class CalendarFieldsFor
{
    static readonly PersianCalendar Pc = new();

    public static CalendarFields Of(RecurrenceCalendar calendar, Func<DateTime, HijriDate?> hijri)
    {
        switch (calendar)
        {
            case RecurrenceCalendar.Jalali: return Jalali;
            case RecurrenceCalendar.Hijri: return d => hijri(d) is { } h ? (h.Year, h.Month, h.Day) : null;
            default: return Gregorian;
        }
    }

    static (int Year, int Month, int Day)? Gregorian(DateTime d) => (d.Year, d.Month, d.Day);

    static (int Year, int Month, int Day)? Jalali(DateTime d)
    {
        try { return (Pc.GetYear(d), Pc.GetMonth(d), Pc.GetDayOfMonth(d)); }
        catch (ArgumentOutOfRangeException) { return null; }
    }
}

public sealed class RecurrenceRule
{
    static readonly string[] DayCodes = { "SU", "MO", "TU", "WE", "TH", "FR", "SA" };   // index = (int)DayOfWeek
    const int MaxDaysScanned = 40000;                                                    // ~110 years, for a rule that counts occurrences

    [JsonPropertyName("frequency")] public RecurrenceFrequency Frequency { get; set; } = RecurrenceFrequency.None;
    /// <summary>Every N days / weeks / months / years.</summary>
    [JsonPropertyName("interval")] public int Interval { get; set; } = 1;
    /// <summary>Only monthly and yearly rules look at it; the others count days, which are the same everywhere.</summary>
    [JsonPropertyName("calendar")] public RecurrenceCalendar Calendar { get; set; } = RecurrenceCalendar.Gregorian;
    /// <summary>Weekly rules: the weekdays. Empty means the weekday of the event's start.</summary>
    [JsonPropertyName("weekDays")] public List<DayOfWeek>? WeekDays { get; set; }
    [JsonPropertyName("monthlyPattern")] public MonthlyPattern MonthlyPattern { get; set; } = MonthlyPattern.DayOfMonth;
    /// <summary>The last day (a date, inclusive) an occurrence may start on; null = no end date.</summary>
    [JsonPropertyName("until")] public DateTime? Until { get; set; }
    /// <summary>How many occurrences there are in all, the first one included; null = no limit. Never together with <see cref="Until"/>.</summary>
    [JsonPropertyName("count")] public int? Count { get; set; }

    [JsonIgnore] public bool IsRepeating => Frequency != RecurrenceFrequency.None;

    public RecurrenceRule Clone()
    {
        var c = (RecurrenceRule)MemberwiseClone();
        c.WeekDays = WeekDays is null ? null : new List<DayOfWeek>(WeekDays);
        return c;
    }

    /// <summary>Puts the rule in a state every other method can rely on (called when an event is saved).</summary>
    public void Normalize(DateTime start)
    {
        Interval = Math.Clamp(Interval, 1, 999);
        if (Frequency == RecurrenceFrequency.Weekly)
            WeekDays = (WeekDays is { Count: > 0 } ? WeekDays : new List<DayOfWeek> { start.DayOfWeek }).Distinct().OrderBy(d => ((int)d + 6) % 7).ToList();
        else
            WeekDays = null;
        if (Frequency != RecurrenceFrequency.Monthly) MonthlyPattern = MonthlyPattern.DayOfMonth;
        if (Frequency is not (RecurrenceFrequency.Monthly or RecurrenceFrequency.Yearly)) Calendar = RecurrenceCalendar.Gregorian;
        if (Count is < 1) Count = null;
        if (Count is not null) Until = null;
        if (Until is { } u) Until = u.Date;
    }

    // ---------- which days ----------
    static DateTime MondayOf(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    /// <summary>true when <paramref name="day"/> is one of the days the rule picks, for an event that starts on <paramref name="startDay"/>.</summary>
    public bool Matches(DateTime day, DateTime startDay, CalendarFields fields)
    {
        day = day.Date;
        startDay = startDay.Date;
        if (!IsRepeating || day < startDay) return false;
        if (Until is { } u && day > u.Date) return false;
        int interval = Math.Max(1, Interval);

        switch (Frequency)
        {
            case RecurrenceFrequency.Daily:
                return (day - startDay).Days % interval == 0;

            case RecurrenceFrequency.Weekly:
            {
                var days = WeekDays is { Count: > 0 } ? (IReadOnlyList<DayOfWeek>)WeekDays : new[] { startDay.DayOfWeek };
                if (!days.Contains(day.DayOfWeek)) return false;
                return (MondayOf(day) - MondayOf(startDay)).Days / 7 % interval == 0;   // weeks start on Monday, like an RRULE's default WKST
            }

            case RecurrenceFrequency.Monthly:
            {
                if (fields(day) is not { } cur || fields(startDay) is not { } st) return false;
                int months = (cur.Year - st.Year) * 12 + (cur.Month - st.Month);
                if (months % interval != 0) return false;
                return MonthlyPattern switch
                {
                    MonthlyPattern.LastDayOfMonth => fields(day.AddDays(1)) is { } next && next.Month != cur.Month,
                    MonthlyPattern.NthWeekday => day.DayOfWeek == startDay.DayOfWeek && (cur.Day - 1) / 7 == (st.Day - 1) / 7,
                    MonthlyPattern.LastWeekday => day.DayOfWeek == startDay.DayOfWeek && fields(day.AddDays(7)) is { } week && week.Month != cur.Month,
                    _ => cur.Day == st.Day   // a month that has no such day (the 31st, 30 Esfand) is skipped, as in an RRULE
                };
            }

            case RecurrenceFrequency.Yearly:
            {
                if (fields(day) is not { } cur || fields(startDay) is not { } st) return false;
                return cur.Month == st.Month && cur.Day == st.Day && (cur.Year - st.Year) % interval == 0;
            }
        }
        return false;
    }

    /// <summary>The days in [from, to) the rule picks. A rule with a count starts counting at the event's start, however far back that is.</summary>
    public IEnumerable<DateTime> Days(DateTime start, DateTime from, DateTime to, CalendarFields fields)
    {
        var s = start.Date;
        var last = (to > from ? to.AddTicks(-1) : from).Date;
        var first = from.Date;
        if (!IsRepeating || last < s) yield break;

        if (Count is { } count)
        {
            int n = 0, scanned = 0;
            for (var d = s; d <= last && n < count && scanned++ < MaxDaysScanned; d = d.AddDays(1))
            {
                if (!Matches(d, s, fields)) continue;
                n++;
                if (d >= first) yield return d;
            }
            yield break;
        }

        int guard = 0;
        for (var d = first < s ? s : first; d <= last && guard++ < MaxDaysScanned; d = d.AddDays(1))
            if (Matches(d, s, fields)) yield return d;
    }

    // ---------- Google: a rule it cannot express ----------
    /// <summary>
    /// true for a monthly or yearly rule counted in the Shamsi or Hijri calendar. Google has no such rule, so it gets the
    /// Gregorian days as an RDATE list (<see cref="ToRdate"/>) and the rule itself as an extended property
    /// (<see cref="ToProperty"/>), which Google keeps and ignores and this app reads back.
    /// </summary>
    [JsonIgnore]
    public bool NeedsRdate => Frequency is RecurrenceFrequency.Monthly or RecurrenceFrequency.Yearly && Calendar != RecurrenceCalendar.Gregorian;

    /// <summary>
    /// The RDATE line (the days after the first one, up to <paramref name="horizonEnd"/>), or null when the rule is an RRULE or
    /// does not repeat. The list is made again at every sync, which also moves it forward and follows a changed Hijri source.
    /// </summary>
    public string? ToRdate(DateTime start, bool isAllDay, CalendarFields fields, DateTime horizonEnd, TimeZoneInfo? timeZone = null)
    {
        if (!NeedsRdate) return null;
        var days = Days(start, start.Date.AddDays(1), horizonEnd.Date.AddDays(1), fields).ToList();
        if (days.Count == 0) return null;

        if (isAllDay) return "RDATE;VALUE=DATE:" + string.Join(",", days.Select(d => d.ToString("yyyyMMdd", CultureInfo.InvariantCulture)));

        var tz = timeZone ?? TimeZoneInfo.Local;
        return "RDATE:" + string.Join(",", days.Select(d =>
        {
            var local = DateTime.SpecifyKind(d + start.TimeOfDay, DateTimeKind.Unspecified);
            DateTime utc;
            try { utc = TimeZoneInfo.ConvertTimeToUtc(local, tz); }
            catch (ArgumentException) { utc = local; }   // a time that does not exist (the hour skipped by daylight saving)
            return utc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        }));
    }

    static readonly System.Text.Json.JsonSerializerOptions PropertyOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>The rule as compact JSON for Google's <c>extendedProperties.private</c> (key <see cref="PropertyKey"/>).</summary>
    public string ToProperty() => System.Text.Json.JsonSerializer.Serialize(this, PropertyOptions);

    public const string PropertyKey = "rooznamaRule";

    /// <summary>Reads what <see cref="ToProperty"/> wrote; null when it is missing or damaged.</summary>
    public static RecurrenceRule? FromProperty(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return System.Text.Json.JsonSerializer.Deserialize<RecurrenceRule>(json, PropertyOptions); }
        catch (System.Text.Json.JsonException) { return null; }
    }

    // ---------- iCalendar RRULE ----------
    /// <summary>
    /// The RRULE Google Calendar understands, or null when it cannot (no repetition, or a Shamsi / Hijri monthly or yearly rule,
    /// which is sent as separate events instead). <paramref name="start"/> supplies the anchor, exactly as DTSTART does.
    /// </summary>
    public string? ToRrule(DateTime start, bool isAllDay, TimeZoneInfo? timeZone = null)
    {
        if (!IsRepeating) return null;
        if (Frequency is RecurrenceFrequency.Monthly or RecurrenceFrequency.Yearly && Calendar != RecurrenceCalendar.Gregorian) return null;

        var sb = new StringBuilder("RRULE:FREQ=");
        sb.Append(Frequency.ToString().ToUpperInvariant());
        if (Interval > 1) sb.Append(";INTERVAL=").Append(Interval.ToString(CultureInfo.InvariantCulture));

        switch (Frequency)
        {
            case RecurrenceFrequency.Weekly:
                var days = WeekDays is { Count: > 0 } ? WeekDays : new List<DayOfWeek> { start.DayOfWeek };
                sb.Append(";BYDAY=").Append(string.Join(",", days.Select(d => DayCodes[(int)d])));
                break;
            case RecurrenceFrequency.Monthly:
                switch (MonthlyPattern)
                {
                    case MonthlyPattern.LastDayOfMonth: sb.Append(";BYMONTHDAY=-1"); break;
                    case MonthlyPattern.NthWeekday: sb.Append(";BYDAY=").Append(((start.Day - 1) / 7 + 1).ToString(CultureInfo.InvariantCulture)).Append(DayCodes[(int)start.DayOfWeek]); break;
                    case MonthlyPattern.LastWeekday: sb.Append(";BYDAY=-1").Append(DayCodes[(int)start.DayOfWeek]); break;
                    default: sb.Append(";BYMONTHDAY=").Append(start.Day.ToString(CultureInfo.InvariantCulture)); break;
                }
                break;
        }

        if (Count is { } c) sb.Append(";COUNT=").Append(c.ToString(CultureInfo.InvariantCulture));
        else if (Until is { } u) sb.Append(";UNTIL=").Append(FormatUntil(u.Date, isAllDay, timeZone));
        return sb.ToString();
    }

    // an all-day event takes a date; a timed one a UTC moment, and the last day must count to its end
    static string FormatUntil(DateTime day, bool isAllDay, TimeZoneInfo? tz)
    {
        if (isAllDay) return day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var endOfDay = DateTime.SpecifyKind(day.AddDays(1).AddSeconds(-1), DateTimeKind.Unspecified);
        DateTime utc;
        try { utc = TimeZoneInfo.ConvertTimeToUtc(endOfDay, tz ?? TimeZoneInfo.Local); }
        catch (ArgumentException) { utc = endOfDay; }
        return utc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Reads an RRULE (with or without the "RRULE:" prefix) into a rule. Returns null for what this app cannot express (several
    /// days of the month, a BYSETPOS, hourly repetition, ...), so the caller can keep that event read-only instead of changing it.
    /// </summary>
    public static RecurrenceRule? FromRrule(string? text, DateTime start, bool isAllDay, TimeZoneInfo? timeZone = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var body = text.Trim();
        if (body.StartsWith("RRULE:", StringComparison.OrdinalIgnoreCase)) body = body[6..];

        var parts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var piece in body.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = piece.IndexOf('=');
            if (eq <= 0) return null;
            parts[piece[..eq].Trim()] = piece[(eq + 1)..].Trim();
        }
        if (parts.Keys.Any(k => !SupportedKeys.Contains(k))) return null;
        if (!parts.TryGetValue("FREQ", out var freqText)) return null;

        var rule = new RecurrenceRule
        {
            Frequency = freqText.ToUpperInvariant() switch
            {
                "DAILY" => RecurrenceFrequency.Daily,
                "WEEKLY" => RecurrenceFrequency.Weekly,
                "MONTHLY" => RecurrenceFrequency.Monthly,
                "YEARLY" => RecurrenceFrequency.Yearly,
                _ => RecurrenceFrequency.None
            }
        };
        if (rule.Frequency == RecurrenceFrequency.None) return null;

        if (parts.TryGetValue("INTERVAL", out var iv))
        {
            if (!int.TryParse(iv, NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n < 1) return null;
            rule.Interval = n;
        }
        if (parts.TryGetValue("COUNT", out var cv))
        {
            if (!int.TryParse(cv, NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n < 1) return null;
            rule.Count = n;
        }
        if (parts.TryGetValue("UNTIL", out var uv))
        {
            if (rule.Count is not null || ParseUntil(uv, timeZone) is not { } day) return null;
            rule.Until = day;
        }

        parts.TryGetValue("BYDAY", out var byDay);
        parts.TryGetValue("BYMONTHDAY", out var byMonthDay);
        parts.TryGetValue("BYMONTH", out var byMonth);

        switch (rule.Frequency)
        {
            case RecurrenceFrequency.Daily:
                if (byDay is not null || byMonthDay is not null || byMonth is not null) return null;
                break;

            case RecurrenceFrequency.Weekly:
                if (byMonthDay is not null || byMonth is not null) return null;
                rule.WeekDays = new List<DayOfWeek> { start.DayOfWeek };
                if (byDay is not null)
                {
                    var days = new List<DayOfWeek>();
                    foreach (var code in byDay.Split(',', StringSplitOptions.RemoveEmptyEntries))
                    {
                        int i = Array.IndexOf(DayCodes, code.Trim().ToUpperInvariant());
                        if (i < 0) return null;   // "2MO" in a weekly rule, or garbage
                        days.Add((DayOfWeek)i);
                    }
                    if (days.Count == 0) return null;
                    rule.WeekDays = days;
                }
                break;

            case RecurrenceFrequency.Monthly:
                if (byMonth is not null || (byDay is not null && byMonthDay is not null)) return null;
                if (byDay is not null)
                {
                    if (!TryParseOrdinalDay(byDay, out int ordinal, out var dow) || dow != start.DayOfWeek) return null;
                    if (ordinal == -1) rule.MonthlyPattern = MonthlyPattern.LastWeekday;
                    else if (ordinal == (start.Day - 1) / 7 + 1) rule.MonthlyPattern = MonthlyPattern.NthWeekday;
                    else return null;
                }
                else if (byMonthDay is not null)
                {
                    if (!int.TryParse(byMonthDay, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int md)) return null;
                    if (md == -1) rule.MonthlyPattern = MonthlyPattern.LastDayOfMonth;
                    else if (md != start.Day) return null;
                }
                break;

            case RecurrenceFrequency.Yearly:
                if (byDay is not null) return null;
                if (byMonth is not null && !(int.TryParse(byMonth, NumberStyles.None, CultureInfo.InvariantCulture, out int m) && m == start.Month)) return null;
                if (byMonthDay is not null && !(int.TryParse(byMonthDay, NumberStyles.None, CultureInfo.InvariantCulture, out int d) && d == start.Day)) return null;
                break;
        }

        rule.Normalize(start);
        return rule;
    }

    static readonly HashSet<string> SupportedKeys = new(StringComparer.OrdinalIgnoreCase)
        { "FREQ", "INTERVAL", "COUNT", "UNTIL", "BYDAY", "BYMONTHDAY", "BYMONTH", "WKST" };

    // "2SA", "-1SU" (one value only)
    static bool TryParseOrdinalDay(string text, out int ordinal, out DayOfWeek day)
    {
        ordinal = 0;
        day = default;
        text = text.Trim().ToUpperInvariant();
        if (text.Length < 3 || text.Contains(',')) return false;
        int i = Array.IndexOf(DayCodes, text[^2..]);
        if (i < 0) return false;
        day = (DayOfWeek)i;
        return int.TryParse(text[..^2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out ordinal) && ordinal != 0;
    }

    // "20271231" or "20271231T205959Z" (UTC, turned back into the event's local day) or without the Z (already local)
    static DateTime? ParseUntil(string text, TimeZoneInfo? tz)
    {
        text = text.Trim();
        if (DateTime.TryParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return date.Date;
        if (text.EndsWith('Z') &&
            DateTime.TryParseExact(text, "yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var utc))
        {
            try { return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz ?? TimeZoneInfo.Local).Date; }
            catch (ArgumentException) { return utc.Date; }
        }
        if (DateTime.TryParseExact(text, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)) return local.Date;
        return null;
    }
}
