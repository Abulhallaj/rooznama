namespace Rooznama.Services;

public record CalendarEvent(string Title, DateTime Start, DateTime End)
{
    /// <summary>Id inside the provider that made the event (null for providers without editing).</summary>
    public string? Id { get; init; }
    /// <summary>"personal" today; later for example "google".</summary>
    public string Source { get; init; } = "";
    /// <summary>Which calendar of that source the event is from ("Work", "Family"); null when the source has only one.</summary>
    public string? SourceName { get; init; }
    /// <summary>That calendar's colour as #rrggbb, for events that have no colour of their own.</summary>
    public string? SourceColor { get; init; }
    public bool IsAllDay { get; init; }
    public bool IsReadOnly { get; init; } = true;
    public bool Repeats { get; init; }
    /// <summary>Short words for the repetition ("every week"); the provider that knows the rule fills it in.</summary>
    public string? RepeatText { get; init; }
    public string? Description { get; init; }
    /// <summary>Google's colorId ("1".."11") or null for the default colour; see <see cref="EventColors"/>.</summary>
    public string? ColorId { get; init; }
    /// <summary>When to remind (minutes before the start, as in Google); the reminder service reads these from any provider.</summary>
    public IReadOnlyList<EventReminder> Reminders { get; init; } = Array.Empty<EventReminder>();

    public string TimeText
    {
        get
        {
            string t;
            if (IsAllDay)
            {
                var last = End.AddDays(-1).Date;   // the end of an all-day event is the day after its last day
                t = last > Start.Date ? $"{Loc.T("event.allday")} · {PersianDate.Numeric(Start)} – {PersianDate.Numeric(last)}" : Loc.T("event.allday");
            }
            else if (End.Date != Start.Date)
                t = PersianDate.Digits($"{Start:MM/dd HH:mm} – {End:MM/dd HH:mm}");
            else
                t = PersianDate.Digits($"{Start:HH:mm} – {End:HH:mm}");
            return Repeats ? $"{t} · {RepeatText ?? Loc.T("rep.repeats")}" : t;
        }
    }
}

// Extension point: implement this for Google Calendar / Outlook / ICS and assign to App.Events.
public interface ICalendarEventProvider
{
    Task<IReadOnlyList<CalendarEvent>> GetEventsAsync(DateTime from, DateTime to);
}

public sealed class NullEventProvider : ICalendarEventProvider
{
    public Task<IReadOnlyList<CalendarEvent>> GetEventsAsync(DateTime from, DateTime to) =>
        Task.FromResult<IReadOnlyList<CalendarEvent>>(Array.Empty<CalendarEvent>());
}
