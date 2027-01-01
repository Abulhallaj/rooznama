namespace Rooznama.Services;

// Brings the events of the selected Google calendars into the local cache (read-only for now). A window of time around today is
// kept, not the whole history: Google expands repeating events itself (exceptions and cancellations included), so the window is
// also what keeps their number finite.
//
// A full download replaces a calendar's events; between full downloads only what changed since the last sync is asked for
// (updatedMin, with deleted events), because Google's incremental sync tokens cannot be combined with a time window. A change to a
// repeating event's master may not touch its occurrences' update time, so a full download is repeated every few hours.
// Nothing is written before every page of an answer has arrived, so a failed sync leaves the cache as it was.

/// <summary>A calendar the user chose to sync, as the calendar list described it.</summary>
public sealed record GoogleCalendarSelection(string Id, string Name, string? BackgroundColor, string? TimeZone)
{
    public static GoogleCalendarSelection From(RemoteCalendarInfo c) => new(c.Id, c.DisplayName, c.BackgroundColor, c.TimeZone);
}

/// <summary>What one calendar's sync did. <see cref="Error"/> is set when it did not work; the cache of that calendar is then unchanged.</summary>
public sealed record CalendarSyncOutcome(string CalendarId, bool Full, int Added, int Updated, int Removed, string? Error)
{
    public bool Ok => Error is null;
}

public sealed record GoogleSyncReport(IReadOnlyList<CalendarSyncOutcome> Calendars)
{
    public bool Ok => Calendars.All(c => c.Ok);
}

public sealed class GoogleCalendarSync
{
    /// <summary>A private extended property that Rooznama puts on every event it sends to Google. Such events are Rooznama's own and are not imported back.</summary>
    public const string OwnedKey = "rooznamaId";

    /// <summary>The error a calendar reports when Google could not be reached at all.</summary>
    public const string NoConnectionError = "No connection to Google Calendar";

    public const int MonthsBack = 12;
    public const int MonthsAhead = 25;
    /// <summary>When the cached window reaches less far than this into the future, the next sync downloads again with a fresh window.</summary>
    public const int MinMonthsAhead = 18;
    public static readonly TimeSpan FullRefreshEvery = TimeSpan.FromHours(6);

    // asking from a little before the last start: the clocks differ, and a change can land while a request is running
    static readonly TimeSpan Overlap = TimeSpan.FromMinutes(2);

    readonly IRemoteCalendar _remote;
    readonly GoogleEventCache _cache;
    readonly Func<DateTimeOffset> _now;
    readonly Func<RemoteEvent, bool> _isOwn;
    readonly Action<string>? _log;
    readonly SemaphoreSlim _gate = new(1, 1);

    /// <param name="isOwn">Tells the events Rooznama itself put on Google; the default looks for <see cref="OwnedKey"/> and the recurrence property.</param>
    public GoogleCalendarSync(IRemoteCalendar remote, GoogleEventCache cache, Func<DateTimeOffset>? now = null, Func<RemoteEvent, bool>? isOwn = null, Action<string>? log = null)
    {
        _remote = remote;
        _cache = cache;
        _now = now ?? (() => DateTimeOffset.UtcNow);
        _isOwn = isOwn ?? IsOwnByProperty;
        _log = log;
    }

    /// <summary>The span a download covers: from the start of the month a year ago to the start of the month 25 months ahead (UTC).</summary>
    public static (DateTimeOffset From, DateTimeOffset To) WindowFor(DateTimeOffset now)
    {
        var u = now.UtcDateTime;
        var first = new DateTimeOffset(u.Year, u.Month, 1, 0, 0, 0, TimeSpan.Zero);
        return (first.AddMonths(-MonthsBack), first.AddMonths(MonthsAhead));
    }

    static bool IsOwnByProperty(RemoteEvent e) =>
        e.ExtendedProperties?.Private is { } p && (p.ContainsKey(OwnedKey) || p.ContainsKey(RecurrenceRule.PropertyKey));

    /// <summary>
    /// Syncs the selected calendars one after the other; calendars that are no longer selected leave the cache. A calendar that fails
    /// is reported and keeps its old events; with no connection at all the rest are not tried.
    /// </summary>
    /// <exception cref="RemoteAuthException">Google no longer accepts the sign-in. Calendars finished before that are already saved.</exception>
    public async Task<GoogleSyncReport> SyncAsync(IReadOnlyList<GoogleCalendarSelection> selected, bool forceFull = false, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _cache.RemoveExcept(selected.Select(s => s.Id).ToHashSet());
            var outcomes = new List<CalendarSyncOutcome>();
            for (int i = 0; i < selected.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    outcomes.Add(await SyncOneAsync(selected[i], forceFull, ct).ConfigureAwait(false));
                }
                catch (RemoteApiException e)
                {
                    _log?.Invoke($"google sync: {selected[i].Id}: {e.Message}");
                    outcomes.Add(Failed(selected[i].Id, e.Message));
                }
                catch (Exception e) when (e is HttpRequestException || (e is OperationCanceledException && !ct.IsCancellationRequested))
                {
                    _log?.Invoke($"google sync: no connection ({e.Message})");
                    for (int j = i; j < selected.Count; j++) outcomes.Add(Failed(selected[j].Id, NoConnectionError));
                    break;
                }
            }
            return new GoogleSyncReport(outcomes);
        }
        finally { _gate.Release(); }
    }

    static CalendarSyncOutcome Failed(string id, string error) => new(id, false, 0, 0, 0, error);

    async Task<CalendarSyncOutcome> SyncOneAsync(GoogleCalendarSelection sel, bool forceFull, CancellationToken ct)
    {
        var now = _now();   // taken before asking, so a change made while the request runs is seen by the next sync
        var cached = _cache.Get(sel.Id);
        bool full = forceFull || NeedsFullDownload(cached, now);

        if (full)
        {
            var (from, to) = WindowFor(now);
            var list = await _remote.ListEventsAsync(sel.Id, new RemoteEventQuery { TimeMin = from, TimeMax = to }, ct).ConfigureAwait(false);
            var events = list.Items.Where(Keep).ToList();
            var (added, updated, removed) = Diff(cached?.Events, events);
            var next = Describe(sel, list);
            next.Events = events;
            next.WindowFrom = from;
            next.WindowTo = to;
            next.LastFullUtc = now;
            next.LastSyncStartUtc = now;
            return Save(next) ? new CalendarSyncOutcome(sel.Id, true, added, updated, removed, null) : Failed(sel.Id, "The calendar cache could not be saved");
        }

        {
            var list = await _remote.ListEventsAsync(sel.Id, new RemoteEventQuery
            {
                TimeMin = cached!.WindowFrom,
                TimeMax = cached.WindowTo,
                UpdatedMin = cached.LastSyncStartUtc!.Value - Overlap,
                ShowDeleted = true,
            }, ct).ConfigureAwait(false);

            var byId = new Dictionary<string, RemoteEvent>();
            foreach (var e in cached.Events) byId[e.Id] = e;
            int added = 0, updated = 0, removed = 0;
            foreach (var e in list.Items)
            {
                if (!Keep(e))
                {
                    if (byId.Remove(e.Id)) removed++;   // cancelled, declined or otherwise no longer shown
                    continue;
                }
                if (!byId.TryGetValue(e.Id, out var old)) added++;
                else if (old.ETag != e.ETag) updated++;
                byId[e.Id] = e;
            }
            var next = Describe(sel, list);
            next.Events = byId.Values.ToList();
            next.WindowFrom = cached.WindowFrom;
            next.WindowTo = cached.WindowTo;
            next.LastFullUtc = cached.LastFullUtc;
            next.LastSyncStartUtc = now;
            return Save(next) ? new CalendarSyncOutcome(sel.Id, false, added, updated, removed, null) : Failed(sel.Id, "The calendar cache could not be saved");
        }
    }

    bool Save(GoogleCachedCalendar calendar) => _cache.Update(calendar);

    // the calendar's own details come from the answer (they are the freshest), the name and colour from what the user selected
    static GoogleCachedCalendar Describe(GoogleCalendarSelection sel, RemoteEventList list) => new()
    {
        Id = sel.Id,
        Name = sel.Name,
        BackgroundColor = sel.BackgroundColor,
        TimeZone = list.TimeZone ?? sel.TimeZone,
        DefaultReminders = list.DefaultReminders,
    };

    static bool NeedsFullDownload(GoogleCachedCalendar? c, DateTimeOffset now) =>
        c is null
        || c.LastFullUtc is not { } lastFull || c.LastSyncStartUtc is not { } lastStart || c.WindowFrom is null || c.WindowTo is not { } windowTo
        || now - lastFull > FullRefreshEvery
        || now < lastStart                               // the clock went back: "changes since then" would mean nothing
        || windowTo < now.AddMonths(MinMonthsAhead);

    bool Keep(RemoteEvent e) =>
        !e.IsCancelled && !string.IsNullOrEmpty(e.Id)
        && HasTime(e.Start) && HasTime(e.End)
        && e.EventType != "workingLocation"              // one all-day row per day that says where the user works: noise in a calendar grid
        && !e.IsDeclinedByMe
        && !_isOwn(e);

    static bool HasTime(RemoteEventTime? t) => t is { Date: not null } or { DateTimeValue: not null };

    static (int Added, int Updated, int Removed) Diff(IReadOnlyList<RemoteEvent>? before, IReadOnlyList<RemoteEvent> after)
    {
        var old = new Dictionary<string, RemoteEvent>();
        if (before is not null) foreach (var e in before) old[e.Id] = e;
        int added = 0, updated = 0;
        foreach (var e in after)
        {
            if (!old.Remove(e.Id, out var was)) added++;
            else if (was.ETag != e.ETag) updated++;
        }
        return (added, updated, old.Count);
    }
}
