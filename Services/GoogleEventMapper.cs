using System.Net;
using System.Text.RegularExpressions;

namespace Rooznama.Services;

/// <summary>A Google event in the terms the calendar shows: times on the clock of this computer, a plain-text description, Rooznama reminders.</summary>
public sealed record MappedGoogleEvent(
    string Id, string Title, DateTime Start, DateTime End, bool IsAllDay, bool Repeats, string? Description, string? ColorId,
    IReadOnlyList<EventReminder> Reminders, string CalendarName, string? CalendarColor);

public static partial class GoogleEventMapper
{
    /// <summary>
    /// Turns a cached event into what the calendar shows; null when it has no usable start or (with a window) does not overlap it.
    /// An all-day event keeps its dates, its end being the day after its last day (as Google sends it). A timed event goes to the clock
    /// of <paramref name="clock"/>, this computer's zone by default; its own zone is not needed to show it.
    /// </summary>
    public static MappedGoogleEvent? Map(GoogleCachedCalendar calendar, RemoteEvent e, DateTime? windowFrom = null, DateTime? windowTo = null, TimeZoneInfo? clock = null)
    {
        clock ??= TimeZoneInfo.Local;
        if (e.Start is null) return null;

        bool allDay = e.Start.Date is not null;
        DateTime start, end;
        if (allDay)
        {
            start = e.Start.Date!.Value.ToDateTime(TimeOnly.MinValue);
            end = e.End?.Date is { } d ? d.ToDateTime(TimeOnly.MinValue) : start.AddDays(1);
            if (end <= start) end = start.AddDays(1);
        }
        else
        {
            if (e.Start.DateTimeValue is not { } s) return null;
            start = OnClock(s, clock);
            end = e.End?.DateTimeValue is { } t ? OnClock(t, clock) : start;
            if (end < start) end = start;
        }

        // the same overlap rule as the personal events: it also keeps an event of no length that starts inside the window
        if (windowFrom is { } from && windowTo is { } to && !(start < to && (end > from || start >= from))) return null;

        return new MappedGoogleEvent(
            Id: calendar.Id + "|" + e.Id,
            Title: e.Summary ?? "",
            Start: start,
            End: end,
            IsAllDay: allDay,
            Repeats: !string.IsNullOrEmpty(e.RecurringEventId),
            Description: Describe(e),
            ColorId: EventColors.Find(e.ColorId) is not null ? e.ColorId : null,
            Reminders: MapReminders(calendar, e, allDay),
            CalendarName: calendar.Name,
            CalendarColor: calendar.BackgroundColor);
    }

    static DateTime OnClock(DateTimeOffset t, TimeZoneInfo clock) =>
        DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(t, clock).DateTime, DateTimeKind.Unspecified);

    // the calendar has no location field, so the place goes on the first line of the description
    static string? Describe(RemoteEvent e)
    {
        var parts = new[] { e.Location, PlainText(e.Description) }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()).ToList();
        return parts.Count == 0 ? null : string.Join("\n", parts);
    }

    // Google descriptions may carry a little HTML (links, line breaks, lists); the calendar shows plain text
    static string? PlainText(string? html)
    {
        if (string.IsNullOrEmpty(html)) return html;
        var text = LineBreakTag().Replace(html, "\n");
        text = AnyTag().Replace(text, "");
        text = WebUtility.HtmlDecode(text).Replace("\r\n", "\n");
        return ManyNewlines().Replace(text, "\n\n").Trim();
    }

    // Only notifications (popup) are shown by Rooznama; emails are Google's to send. An event that uses the calendar's defaults, or says nothing
    // about reminders, gets those. Minutes mean the same in both: before the start, and for an all-day event before 00:00 of its first day.
    static IReadOnlyList<EventReminder> MapReminders(GoogleCachedCalendar calendar, RemoteEvent e, bool allDay)
    {
        var source = e.Reminders is { UseDefault: false } own ? own.Overrides : calendar.DefaultReminders;
        var reminders = (source ?? new List<RemoteReminder>())
            .Where(r => r.Method == "popup")
            .Select(r => new EventReminder { Method = ReminderMethod.Popup, Minutes = r.Minutes });
        return ReminderPlanner.Normalize(reminders, allDay);
    }

    // the start and end of a paragraph, list item or heading, and a line break: each becomes a newline
    [GeneratedRegex(@"<\s*(?:br|/?p|/?div|/?li|/?h[1-6])\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreakTag();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex AnyTag();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex ManyNewlines();
}
