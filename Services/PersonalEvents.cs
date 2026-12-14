using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rooznama.Services;

// Personal (user-made) events. The record is shaped like a Google Calendar / iCalendar event on purpose, so a Google
// provider later only has to connect and translate: ids, times and the all-day convention already match, deletions leave a
// tombstone until they are sent, and every change leaves a sync state. Nothing here depends on the UI.

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EventSyncState { LocalOnly, PendingUpload, Synced, PendingDelete }

public sealed class PersonalEvent
{
    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("N");

    // --- link to a remote calendar (empty until a Google provider exists) ---
    [JsonPropertyName("externalId")] public string? ExternalId { get; set; }
    [JsonPropertyName("calendarId")] public string? CalendarId { get; set; }
    [JsonPropertyName("etag")] public string? ETag { get; set; }
    [JsonPropertyName("syncState")] public EventSyncState SyncState { get; set; } = EventSyncState.LocalOnly;

    // --- content ---
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("location")] public string? Location { get; set; }

    /// <summary>An all-day event starts at 00:00 of its day and ends at 00:00 of the NEXT day (exclusive end, as Google does).</summary>
    [JsonPropertyName("isAllDay")] public bool IsAllDay { get; set; } = true;
    /// <summary>Gregorian local wall-clock time; the calendar a person sees it in (Jalali, Hijri) is only a display choice.</summary>
    [JsonPropertyName("start")] public DateTime Start { get => _start; set => _start = Wall(value); }
    [JsonPropertyName("end")] public DateTime End { get => _end; set => _end = Wall(value); }
    /// <summary>Windows time zone id; mapped to an IANA id when syncing.</summary>
    [JsonPropertyName("timeZone")] public string TimeZone { get; set; } = TimeZones.LocalId;

    /// <summary>Google's <c>colorId</c> ("1".."11", see <see cref="EventColors"/>); null = the calendar's own colour. An emoji is simply part of the title, as it is in Google.</summary>
    [JsonPropertyName("colorId")] public string? ColorId { get; set; }

    // --- repetition ---
    /// <summary>Null (or a rule whose frequency is None) means the event does not repeat. The anchor is always <see cref="Start"/>.</summary>
    [JsonPropertyName("recurrenceRule")] public RecurrenceRule? RecurrenceRule { get; set; }

    [JsonIgnore] public bool Repeats => RecurrenceRule is { IsRepeating: true };

    /// <summary>The iCalendar rule for what Google understands (any Gregorian rule); null for everything else.</summary>
    [JsonIgnore] public string? Rrule => RecurrenceRule?.ToRrule(Start, IsAllDay, Zone());

    // --- reminders (Google's reminders.overrides) ---
    [JsonPropertyName("reminders")] public List<EventReminder> Reminders { get; set; } = new();

    /// <summary>The RDATE line for a Shamsi / Hijri rule (null for every other event); see <see cref="RecurrenceRule.NeedsRdate"/>.</summary>
    public string? Rdate(Func<DateTime, HijriDate?> hijri, DateTime horizonEnd) =>
        RecurrenceRule is { NeedsRdate: true } r ? r.ToRdate(Start, IsAllDay, CalendarFieldsFor.Of(r.Calendar, hijri), horizonEnd, Zone()) : null;

    /// <summary>The value for Google's extendedProperties.private[<see cref="RecurrenceRule.PropertyKey"/>]: the rule that Google cannot hold.</summary>
    [JsonIgnore] public string? RuleProperty => RecurrenceRule is { NeedsRdate: true } r ? r.ToProperty() : null;

    TimeZoneInfo? Zone() => TimeZones.Find(TimeZone);

    // --- bookkeeping ---
    [JsonPropertyName("createdUtc")] public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    [JsonPropertyName("updatedUtc")] public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    /// <summary>A tombstone: removed locally but not yet removed from the remote calendar.</summary>
    [JsonPropertyName("isDeleted")] public bool IsDeleted { get; set; }

    DateTime _start = Wall(DateTime.Today);
    DateTime _end = Wall(DateTime.Today.AddDays(1));

    // wall-clock time without a UTC offset, so a file moved to another time zone still shows the same times
    static DateTime Wall(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Unspecified);

    public PersonalEvent Clone()
    {
        var c = (PersonalEvent)MemberwiseClone();
        c.RecurrenceRule = RecurrenceRule?.Clone();
        c.Reminders = Reminders.Select(r => r.Clone()).ToList();
        return c;
    }
}

public sealed class PersonalEventFile
{
    [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = PersonalEventStore.SupportedSchemaVersion;
    [JsonPropertyName("events")] public List<PersonalEvent> Events { get; set; } = new();
}

/// <summary>One occurrence of an event (a repeating event has one per repetition).</summary>
public sealed record PersonalEventInstance(PersonalEvent Source, DateTime Start, DateTime End);

/// <summary>The personal events in one JSON file. Writes are atomic; a file written by a newer version is never overwritten.</summary>
public sealed class PersonalEventStore
{
    public const int SupportedSchemaVersion = 1;

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }   // the weekdays of a rule are written as names too
    };

    readonly string _path;
    readonly Action<string>? _log;
    readonly object _gate = new();
    List<PersonalEvent> _items = new();
    bool _readOnly;

    /// <summary>Raised (on the calling thread) after a successful save or delete.</summary>
    public event Action? Changed;

    public PersonalEventStore(string path, Action<string>? log = null)
    {
        _path = path;
        _log = log;
        Load();
    }

    void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;
            var file = JsonSerializer.Deserialize<PersonalEventFile>(File.ReadAllText(_path), JsonOptions);
            if (file is null) return;
            if (file.SchemaVersion > SupportedSchemaVersion)
            {
                _readOnly = true;   // written by a newer Rooznama: read nothing, change nothing
                _log?.Invoke($"personal events: {_path} has a newer schemaVersion {file.SchemaVersion}; left untouched");
                return;
            }
            _items = file.Events ?? new List<PersonalEvent>();
            foreach (var e in _items) e.Reminders ??= new List<EventReminder>();
        }
        catch (JsonException ex)
        {
            _log?.Invoke($"personal events: {_path} is damaged ({ex.Message}); kept as .bad and started fresh");
            try { File.Move(_path, _path + ".bad", overwrite: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _readOnly = true; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _readOnly = true;
            _log?.Invoke($"personal events: cannot read {_path}: {ex.Message}");
        }
    }

    public bool CanWrite => !_readOnly;

    /// <summary>Every event that has not been deleted. The objects are read-only snapshots: change a copy from <see cref="Get"/> and Save it.</summary>
    public IReadOnlyList<PersonalEvent> All()
    {
        lock (_gate) return _items.Where(e => !e.IsDeleted).ToList();
    }

    /// <summary>A copy of one event, safe to edit.</summary>
    public PersonalEvent? Get(string id)
    {
        lock (_gate) return _items.FirstOrDefault(e => e.Id == id && !e.IsDeleted)?.Clone();
    }

    /// <summary>Adds the event or replaces the one with the same id. False when the file cannot be written.</summary>
    public bool Save(PersonalEvent ev)
    {
        lock (_gate)
        {
            if (_readOnly) return false;
            var now = DateTime.UtcNow;
            if (ev.RecurrenceRule is { IsRepeating: true } rule) rule.Normalize(ev.Start);
            else ev.RecurrenceRule = null;
            ev.Reminders = ReminderPlanner.Normalize(ev.Reminders, ev.IsAllDay);
            int i = _items.FindIndex(x => x.Id == ev.Id);
            if (i >= 0)
            {
                var old = _items[i];
                ev.CreatedUtc = old.CreatedUtc;
                ev.ExternalId ??= old.ExternalId;
                ev.CalendarId ??= old.CalendarId;
                ev.ETag ??= old.ETag;
                ev.IsDeleted = false;
                _items[i] = ev;
            }
            else
            {
                ev.CreatedUtc = now;
                _items.Add(ev);
            }
            ev.UpdatedUtc = now;
            ev.SyncState = ev.ExternalId is null ? EventSyncState.LocalOnly : EventSyncState.PendingUpload;
            if (!Write()) return false;
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>Removes an event. One that already exists remotely stays as a tombstone until the deletion has been sent.</summary>
    public bool Delete(string id)
    {
        lock (_gate)
        {
            if (_readOnly) return false;
            int i = _items.FindIndex(x => x.Id == id);
            if (i < 0) return false;
            if (_items[i].ExternalId is null)
            {
                _items.RemoveAt(i);
            }
            else
            {
                var tomb = _items[i].Clone();
                tomb.IsDeleted = true;
                tomb.SyncState = EventSyncState.PendingDelete;
                tomb.UpdatedUtc = DateTime.UtcNow;
                _items[i] = tomb;
            }
            if (!Write()) return false;
        }
        Changed?.Invoke();
        return true;
    }

    bool Write()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(new PersonalEventFile { Events = _items }, JsonOptions));
            File.Move(tmp, _path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log?.Invoke($"personal events: cannot write {_path}: {ex.Message}");
            return false;
        }
    }

    /// <summary>The occurrences that overlap [windowFrom, windowTo) (a window on the clock of this computer; the occurrences are on the clock of their own event's zone). <paramref name="hijri"/> is only used by Hijri rules.</summary>
    public IReadOnlyList<PersonalEventInstance> GetInstances(DateTime windowFrom, DateTime windowTo, Func<DateTime, HijriDate?> hijri)
    {
        List<PersonalEvent> snapshot;
        lock (_gate) snapshot = _items.Where(e => !e.IsDeleted).ToList();

        var result = new List<PersonalEventInstance>();
        foreach (var e in snapshot)
        {
            // the event's times are on the clock of its own zone, so the window is turned into that clock (an all-day event has no zone)
            var from = e.IsAllDay ? windowFrom : TimeZones.FromLocal(windowFrom, e.TimeZone);
            var to = e.IsAllDay ? windowTo : TimeZones.FromLocal(windowTo, e.TimeZone);

            if (e.RecurrenceRule is not { IsRepeating: true } rule)
            {
                if (e.Start < to && (e.End > from || e.Start >= from)) result.Add(new PersonalEventInstance(e, e.Start, e.End));
                continue;
            }

            var duration = e.End - e.Start;
            var fields = CalendarFieldsFor.Of(rule.Calendar, hijri);
            // an occurrence that began before `from` can still be running (a long event), so look back by its length
            foreach (var day in rule.Days(e.Start, from - duration, to, fields))
            {
                var start = day + e.Start.TimeOfDay;
                var end = start + duration;
                if (start < to && (end > from || start >= from)) result.Add(new PersonalEventInstance(e, start, end));
            }
        }
        result.Sort((a, b) => a.Start.CompareTo(b.Start));
        return result;
    }
}
