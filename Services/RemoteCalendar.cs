using System.Net;
using System.Text.Json.Serialization;

namespace Rooznama.Services;

// What Rooznama needs from an online calendar. The shapes follow the Google Calendar API v3 (field names included) because
// Google is the first provider; a second provider would translate into the same shapes. Nothing here depends on the UI, on how
// the user signed in, or on how the answers travel.

public interface IRemoteCalendar
{
    /// <summary>The calendars of the account (the ones the user has not hidden).</summary>
    Task<IReadOnlyList<RemoteCalendarInfo>> ListCalendarsAsync(CancellationToken ct = default);

    /// <summary>
    /// The events of one calendar, with every occurrence of a repeating event as its own item (exceptions and cancellations already
    /// applied by the server). All pages are fetched; the call returns only when it has everything or throws.
    /// </summary>
    Task<RemoteEventList> ListEventsAsync(string calendarId, RemoteEventQuery query, CancellationToken ct = default);
}

public sealed class RemoteReminder
{
    [JsonPropertyName("method")] public string Method { get; set; } = "popup";
    /// <summary>Minutes before the start; for an all-day event, before 00:00 of its first day. The server accepts 0..40320 only.</summary>
    [JsonPropertyName("minutes")] public int Minutes { get; set; }
}

public sealed class RemoteReminders
{
    /// <summary>True: the calendar's default reminders apply and <see cref="Overrides"/> is empty.</summary>
    [JsonPropertyName("useDefault")] public bool UseDefault { get; set; }
    [JsonPropertyName("overrides")] public List<RemoteReminder>? Overrides { get; set; }
}

public sealed class RemoteEventTime
{
    /// <summary>Set for an all-day event. As an end it is exclusive: a one-day event ends on the next date.</summary>
    [JsonPropertyName("date")] public DateOnly? Date { get; set; }
    /// <summary>Set for a timed event, with the offset it was written in.</summary>
    [JsonPropertyName("dateTime")] public DateTimeOffset? DateTimeValue { get; set; }
    /// <summary>IANA name of the zone the event lives in (the offset alone does not say it).</summary>
    [JsonPropertyName("timeZone")] public string? TimeZone { get; set; }

    [JsonIgnore] public bool IsAllDay => Date is not null;
}

public sealed class RemoteExtendedProperties
{
    [JsonPropertyName("private")] public Dictionary<string, string>? Private { get; set; }
    [JsonPropertyName("shared")] public Dictionary<string, string>? Shared { get; set; }
}

public sealed class RemoteEvent
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    /// <summary>confirmed, tentative or cancelled (a deleted event, only sent when asked for).</summary>
    [JsonPropertyName("status")] public string? Status { get; set; }
    [JsonPropertyName("etag")] public string? ETag { get; set; }
    [JsonPropertyName("htmlLink")] public string? HtmlLink { get; set; }
    [JsonPropertyName("iCalUID")] public string? ICalUid { get; set; }
    [JsonPropertyName("summary")] public string? Summary { get; set; }
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("location")] public string? Location { get; set; }
    [JsonPropertyName("colorId")] public string? ColorId { get; set; }
    [JsonPropertyName("start")] public RemoteEventTime? Start { get; set; }
    [JsonPropertyName("end")] public RemoteEventTime? End { get; set; }
    /// <summary>RRULE / RDATE / EXDATE lines of a repeating event's master. Not sent for the single occurrences listed here.</summary>
    [JsonPropertyName("recurrence")] public List<string>? Recurrence { get; set; }
    /// <summary>For one occurrence of a repeating event: the id of the master.</summary>
    [JsonPropertyName("recurringEventId")] public string? RecurringEventId { get; set; }
    /// <summary>For one occurrence: the start it had in the series before any change.</summary>
    [JsonPropertyName("originalStartTime")] public RemoteEventTime? OriginalStartTime { get; set; }
    [JsonPropertyName("updated")] public DateTimeOffset? Updated { get; set; }
    [JsonPropertyName("reminders")] public RemoteReminders? Reminders { get; set; }
    [JsonPropertyName("extendedProperties")] public RemoteExtendedProperties? ExtendedProperties { get; set; }
    /// <summary>default, birthday, focusTime, outOfOffice, workingLocation or fromGmail.</summary>
    [JsonPropertyName("eventType")] public string? EventType { get; set; }
    /// <summary>Only what Rooznama needs of the guest list: whether the user declined.</summary>
    [JsonPropertyName("attendees")] public List<RemoteAttendee>? Attendees { get; set; }

    [JsonIgnore] public bool IsCancelled => Status == "cancelled";
    [JsonIgnore] public bool IsDeclinedByMe => Attendees?.Any(a => a.Self && a.ResponseStatus == "declined") == true;
}

public sealed class RemoteAttendee
{
    /// <summary>True for the entry that is the signed-in user.</summary>
    [JsonPropertyName("self")] public bool Self { get; set; }
    /// <summary>needsAction, declined, tentative or accepted.</summary>
    [JsonPropertyName("responseStatus")] public string? ResponseStatus { get; set; }
}

public sealed class RemoteCalendarInfo
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("summary")] public string? Summary { get; set; }
    /// <summary>The user's own name for the calendar, when they renamed it.</summary>
    [JsonPropertyName("summaryOverride")] public string? SummaryOverride { get; set; }
    [JsonPropertyName("backgroundColor")] public string? BackgroundColor { get; set; }
    [JsonPropertyName("foregroundColor")] public string? ForegroundColor { get; set; }
    /// <summary>freeBusyReader, reader, writer or owner.</summary>
    [JsonPropertyName("accessRole")] public string? AccessRole { get; set; }
    [JsonPropertyName("primary")] public bool Primary { get; set; }
    [JsonPropertyName("timeZone")] public string? TimeZone { get; set; }
    /// <summary>What an event with useDefault reminders gets in this calendar.</summary>
    [JsonPropertyName("defaultReminders")] public List<RemoteReminder>? DefaultReminders { get; set; }

    [JsonIgnore] public string DisplayName => !string.IsNullOrWhiteSpace(SummaryOverride) ? SummaryOverride! : !string.IsNullOrWhiteSpace(Summary) ? Summary! : Id;
    [JsonIgnore] public bool CanWrite => AccessRole is "owner" or "writer";
}

public sealed class RemoteEventList
{
    public List<RemoteEvent> Items { get; } = new();
    /// <summary>The calendar's default reminders, for events that say useDefault.</summary>
    public List<RemoteReminder> DefaultReminders { get; set; } = new();
    /// <summary>The calendar's own time zone.</summary>
    public string? TimeZone { get; set; }
}

public sealed class RemoteEventQuery
{
    public DateTimeOffset? TimeMin { get; set; }
    public DateTimeOffset? TimeMax { get; set; }
    /// <summary>Only events changed since then. Together with <see cref="ShowDeleted"/> this is how deletions are found.</summary>
    public DateTimeOffset? UpdatedMin { get; set; }
    public bool ShowDeleted { get; set; }
}

public class RemoteException : Exception
{
    public RemoteException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>The account cannot be used right now. <see cref="RequiresReconnect"/>: only signing in again helps (revoked, expired, never signed in).</summary>
public sealed class RemoteAuthException : RemoteException
{
    public bool RequiresReconnect { get; }
    public RemoteAuthException(string message, bool requiresReconnect) : base(message) => RequiresReconnect = requiresReconnect;
}

/// <summary>The service answered with an error that retrying did not fix (or that is not worth retrying).</summary>
public sealed class RemoteApiException : RemoteException
{
    public HttpStatusCode Status { get; }
    /// <summary>The service's own short reason (forbidden, notFound, ...), when it gave one.</summary>
    public string? Reason { get; }
    public TimeSpan? RetryAfter { get; }

    public RemoteApiException(HttpStatusCode status, string? reason, string message, TimeSpan? retryAfter = null) : base(message)
    {
        Status = status;
        Reason = reason;
        RetryAfter = retryAfter;
    }
}
