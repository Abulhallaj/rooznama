using System.Text.Json.Serialization;

namespace Rooznama.Services;

/// <summary>How a reminder is delivered. Google has these two; this app shows only <see cref="Popup"/> (a tray notification).</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ReminderMethod { Popup, Email }

/// <summary>
/// One reminder of an event, shaped like an entry of Google's <c>reminders.overrides</c>: a method and the minutes before the
/// start. For an all-day event the start is 00:00 of its day, so "on the day at 09:00" is -540 and "the day before at 09:00" is 900.
/// </summary>
public sealed class EventReminder
{
    [JsonPropertyName("method")] public ReminderMethod Method { get; set; } = ReminderMethod.Popup;
    [JsonPropertyName("minutes")] public int Minutes { get; set; }

    public EventReminder Clone() => (EventReminder)MemberwiseClone();
}

/// <summary>An event (or one occurrence of a repeating event) as the reminder logic sees it; it does not care who made it.</summary>
public sealed record ReminderCandidate(string Key, string Title, DateTime Start, DateTime End, bool IsAllDay, IReadOnlyList<EventReminder> Reminders);

/// <summary>A reminder that has come due: when it was meant to fire and for which occurrence.</summary>
public sealed record DueReminder(ReminderCandidate Event, EventReminder Reminder, DateTime At);

public static class ReminderPlanner
{
    /// <summary>Google's limits: at most five reminders per event, at most four weeks ahead.</summary>
    public const int MaxCount = 5;
    public const int MaxMinutes = 40320;
    /// <summary>An all-day reminder may fire on the day itself (negative minutes) but never later than that day.</summary>
    public const int MinAllDayMinutes = -1439;

    /// <summary>Drops duplicates, keeps the minutes inside the limits and the list at most <see cref="MaxCount"/> long; sorted by minutes, largest first.</summary>
    public static List<EventReminder> Normalize(IEnumerable<EventReminder>? reminders, bool isAllDay)
    {
        var result = new List<EventReminder>();
        foreach (var r in (reminders ?? Enumerable.Empty<EventReminder>()).OrderByDescending(r => r.Minutes))
        {
            var c = r.Clone();
            c.Minutes = Math.Clamp(c.Minutes, isAllDay ? MinAllDayMinutes : 0, MaxMinutes);
            if (result.Any(x => x.Method == c.Method && x.Minutes == c.Minutes)) continue;
            if (result.Count >= MaxCount) break;
            result.Add(c);
        }
        return result;
    }

    /// <summary>
    /// The popup reminders that fell in (<paramref name="lastCheck"/>, <paramref name="now"/>]: each one fires once, because the next
    /// check starts where this one ended. An occurrence that is already over is skipped, which is what keeps a long sleep or a
    /// closed app from replaying old events; one that is still running (or an all-day event on its day) is still announced.
    /// </summary>
    public static List<DueReminder> Due(IEnumerable<ReminderCandidate> events, DateTime lastCheck, DateTime now)
    {
        var due = new List<DueReminder>();
        foreach (var e in events)
        {
            if (e.End > e.Start && e.End <= now) continue;
            foreach (var r in e.Reminders)
            {
                if (r.Method != ReminderMethod.Popup) continue;
                var at = e.Start.AddMinutes(-r.Minutes);
                if (at > lastCheck && at <= now) due.Add(new DueReminder(e, r, at));
            }
        }
        due.Sort((a, b) => a.At.CompareTo(b.At));
        return due;
    }
}
