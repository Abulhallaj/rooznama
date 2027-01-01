using System.Globalization;
using Rooznama.Services;
using Xunit;

namespace Rooznama.Tests;

public sealed class GoogleCalendarSyncTests : IDisposable
{
    static readonly DateTimeOffset Start = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    readonly string _dir = Path.Combine(Path.GetTempPath(), "rooznama-gsync-" + Guid.NewGuid().ToString("N"));
    readonly List<string> _log = new();
    readonly FakeRemote _remote = new();
    DateTimeOffset _now = Start;

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    string CachePath => Path.Combine(_dir, "google-events-cache.json");
    GoogleEventCache NewCache() => new(CachePath, _log.Add);
    GoogleCalendarSync NewSync(GoogleEventCache cache) => new(_remote, cache, () => _now, log: _log.Add);

    static GoogleCalendarSelection Sel(string id, string name = "Work", string color = "#9fe1e7") => new(id, name, color, "Asia/Tehran");

    sealed class FakeRemote : IRemoteCalendar
    {
        public List<(string CalendarId, RemoteEventQuery Query)> Calls { get; } = new();
        public Func<string, RemoteEventQuery, RemoteEventList> OnList { get; set; } = (_, _) => new RemoteEventList();

        public Task<IReadOnlyList<RemoteCalendarInfo>> ListCalendarsAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<RemoteCalendarInfo>>(new List<RemoteCalendarInfo>());

        public Task<RemoteEventList> ListEventsAsync(string calendarId, RemoteEventQuery query, CancellationToken ct = default)
        {
            Calls.Add((calendarId, query));
            return Task.FromResult(OnList(calendarId, query));   // a throw here is seen by the caller's await just like a failed task
        }
    }

    static RemoteEvent Timed(string id, string title = "T", string etag = "e1") => new()
    {
        Id = id, Status = "confirmed", ETag = etag, Summary = title,
        Start = new RemoteEventTime { DateTimeValue = DateTimeOffset.Parse("2026-12-30T09:00:00+03:30", CultureInfo.InvariantCulture) },
        End = new RemoteEventTime { DateTimeValue = DateTimeOffset.Parse("2026-12-30T10:00:00+03:30", CultureInfo.InvariantCulture) },
    };

    static RemoteEvent AllDay(string id, string etag = "e1") => new()
    {
        Id = id, Status = "confirmed", ETag = etag, Summary = "Day",
        Start = new RemoteEventTime { Date = new DateOnly(2026, 12, 31) },
        End = new RemoteEventTime { Date = new DateOnly(2027, 1, 1) },
    };

    static RemoteEvent Cancelled(string id) => new() { Id = id, Status = "cancelled" };

    static RemoteEventList ListOf(params RemoteEvent[] items)
    {
        var list = new RemoteEventList { TimeZone = "Asia/Tehran", DefaultReminders = new List<RemoteReminder> { new() { Method = "popup", Minutes = 10 } } };
        list.Items.AddRange(items);
        return list;
    }

    static string[] Ids(GoogleEventCache cache, string calendarId) => cache.Get(calendarId)!.Events.Select(e => e.Id).OrderBy(i => i).ToArray();

    // ---------- full and incremental ----------

    [Fact]
    public async Task The_first_sync_downloads_the_window_and_caches_it_with_the_calendars_details()
    {
        _remote.OnList = (_, _) => ListOf(Timed("a"), AllDay("b"));
        var cache = NewCache();

        var report = await NewSync(cache).SyncAsync(new[] { Sel("primary") });

        var outcome = Assert.Single(report.Calendars);
        Assert.True(report.Ok);
        Assert.True(outcome.Full);
        Assert.Equal((2, 0, 0), (outcome.Added, outcome.Updated, outcome.Removed));

        var (calendarId, query) = Assert.Single(_remote.Calls);
        Assert.Equal("primary", calendarId);
        Assert.Equal(new DateTimeOffset(2025, 12, 1, 0, 0, 0, TimeSpan.Zero), query.TimeMin);   // the month a year ago ...
        Assert.Equal(new DateTimeOffset(2029, 1, 1, 0, 0, 0, TimeSpan.Zero), query.TimeMax);    // ... to 25 months ahead
        Assert.Null(query.UpdatedMin);
        Assert.False(query.ShowDeleted);

        var cached = NewCache().Get("primary")!;   // and it is on disk
        Assert.Equal(new[] { "a", "b" }, Ids(cache, "primary"));
        Assert.Equal(("Work", "#9fe1e7", "Asia/Tehran"), (cached.Name, cached.BackgroundColor, cached.TimeZone));
        Assert.Equal(10, Assert.Single(cached.DefaultReminders).Minutes);
        Assert.Equal(query.TimeMin, cached.WindowFrom);
        Assert.Equal(query.TimeMax, cached.WindowTo);
        Assert.Equal(Start, cached.LastFullUtc);
        Assert.Equal(Start, cached.LastSyncStartUtc);
    }

    [Fact]
    public async Task The_next_sync_asks_only_for_changes_since_the_last_start_and_merges_them()
    {
        var cache = NewCache();
        _remote.OnList = (_, _) => ListOf(Timed("a"), AllDay("b"));
        await NewSync(cache).SyncAsync(new[] { Sel("primary") });
        _remote.Calls.Clear();
        _now = Start.AddMinutes(5);
        _remote.OnList = (_, _) => ListOf(Timed("a", "T renamed", etag: "e2"), Timed("c"), Cancelled("b"));

        var report = await NewSync(cache).SyncAsync(new[] { Sel("primary") });

        var outcome = Assert.Single(report.Calendars);
        Assert.False(outcome.Full);
        Assert.Equal((1, 1, 1), (outcome.Added, outcome.Updated, outcome.Removed));
        var query = Assert.Single(_remote.Calls).Query;
        Assert.Equal(Start.AddMinutes(-2), query.UpdatedMin);   // a little before the last start
        Assert.True(query.ShowDeleted);
        Assert.Equal(new DateTimeOffset(2025, 12, 1, 0, 0, 0, TimeSpan.Zero), query.TimeMin);   // the cached window, not a new one
        Assert.Equal(new DateTimeOffset(2029, 1, 1, 0, 0, 0, TimeSpan.Zero), query.TimeMax);

        Assert.Equal(new[] { "a", "c" }, Ids(cache, "primary"));
        Assert.Equal("T renamed", cache.Get("primary")!.Events.Single(e => e.Id == "a").Summary);
        Assert.Equal(Start, cache.Get("primary")!.LastFullUtc);                  // unchanged
        Assert.Equal(Start.AddMinutes(5), cache.Get("primary")!.LastSyncStartUtc);
    }

    [Fact]
    public async Task After_six_hours_the_events_are_downloaded_again_and_what_Google_no_longer_has_disappears()
    {
        var cache = NewCache();
        _remote.OnList = (_, _) => ListOf(Timed("a"), Timed("b"), Timed("c"));
        await NewSync(cache).SyncAsync(new[] { Sel("primary") });
        _remote.Calls.Clear();
        _now = Start.AddHours(6).AddMinutes(1);
        _remote.OnList = (_, _) => ListOf(Timed("a"));

        var outcome = Assert.Single((await NewSync(cache).SyncAsync(new[] { Sel("primary") })).Calendars);

        Assert.True(outcome.Full);
        Assert.Equal((0, 0, 2), (outcome.Added, outcome.Updated, outcome.Removed));
        Assert.Null(Assert.Single(_remote.Calls).Query.UpdatedMin);
        Assert.Equal(new[] { "a" }, Ids(cache, "primary"));
        Assert.Equal(_now, cache.Get("primary")!.LastFullUtc);
    }

    [Fact]
    public async Task Five_hours_later_it_is_still_an_incremental_sync()
    {
        var cache = NewCache();
        await NewSync(cache).SyncAsync(new[] { Sel("primary") });
        _remote.Calls.Clear();
        _now = Start.AddHours(5);

        Assert.False(Assert.Single((await NewSync(cache).SyncAsync(new[] { Sel("primary") })).Calendars).Full);
    }

    [Fact]
    public async Task A_window_that_no_longer_reaches_far_enough_ahead_forces_a_new_download()
    {
        var cache = NewCache();
        cache.Update(new GoogleCachedCalendar
        {
            Id = "primary", Name = "Work",
            WindowFrom = _now.AddMonths(-10), WindowTo = _now.AddMonths(10),   // less than 18 months ahead
            LastFullUtc = _now.AddHours(-1), LastSyncStartUtc = _now.AddHours(-1),
        });

        Assert.True(Assert.Single((await NewSync(cache).SyncAsync(new[] { Sel("primary") })).Calendars).Full);
    }

    [Fact]
    public async Task A_clock_that_went_back_and_a_forced_sync_both_download_everything()
    {
        var cache = NewCache();
        await NewSync(cache).SyncAsync(new[] { Sel("primary") });

        _now = Start.AddHours(-1);                      // the last sync "began in the future"
        Assert.True(Assert.Single((await NewSync(cache).SyncAsync(new[] { Sel("primary") })).Calendars).Full);

        _now = _now.AddMinutes(1);
        Assert.False(Assert.Single((await NewSync(cache).SyncAsync(new[] { Sel("primary") })).Calendars).Full);
        Assert.True(Assert.Single((await NewSync(cache).SyncAsync(new[] { Sel("primary") }, forceFull: true)).Calendars).Full);
    }

    // ---------- what is kept ----------

    [Fact]
    public async Task Events_that_are_not_shown_are_not_cached()
    {
        RemoteEvent With(string id, Action<RemoteEvent> change) { var e = Timed(id); change(e); return e; }
        _remote.OnList = (_, _) => ListOf(
            Timed("shown"),
            With("own", e => e.ExtendedProperties = new RemoteExtendedProperties { Private = new Dictionary<string, string> { [GoogleCalendarSync.OwnedKey] = "x" } }),
            With("own-series", e => e.ExtendedProperties = new RemoteExtendedProperties { Private = new Dictionary<string, string> { [RecurrenceRule.PropertyKey] = "{}" } }),
            With("where", e => e.EventType = "workingLocation"),
            With("declined", e => e.Attendees = new List<RemoteAttendee> { new() { Self = false, ResponseStatus = "accepted" }, new() { Self = true, ResponseStatus = "declined" } }),
            With("accepted", e => e.Attendees = new List<RemoteAttendee> { new() { Self = true, ResponseStatus = "accepted" } }),
            Cancelled("gone"),
            new RemoteEvent { Id = "no-time", Status = "confirmed" });
        var cache = NewCache();

        await NewSync(cache).SyncAsync(new[] { Sel("primary") });

        Assert.Equal(new[] { "accepted", "shown" }, Ids(cache, "primary"));
    }

    [Fact]
    public async Task An_event_that_stops_being_shown_leaves_the_cache_and_a_new_own_event_does_not_enter_it()
    {
        var cache = NewCache();
        _remote.OnList = (_, _) => ListOf(Timed("a"), Timed("b"));
        await NewSync(cache).SyncAsync(new[] { Sel("primary") });
        _now = Start.AddMinutes(5);
        var declined = Timed("a", etag: "e2");
        declined.Attendees = new List<RemoteAttendee> { new() { Self = true, ResponseStatus = "declined" } };
        var own = Timed("z");
        own.ExtendedProperties = new RemoteExtendedProperties { Private = new Dictionary<string, string> { [GoogleCalendarSync.OwnedKey] = "x" } };
        _remote.OnList = (_, _) => ListOf(declined, own);

        var outcome = Assert.Single((await NewSync(cache).SyncAsync(new[] { Sel("primary") })).Calendars);

        Assert.Equal((0, 0, 1), (outcome.Added, outcome.Updated, outcome.Removed));
        Assert.Equal(new[] { "b" }, Ids(cache, "primary"));
    }

    [Fact]
    public async Task What_the_caller_calls_its_own_is_not_imported()
    {
        _remote.OnList = (_, _) => ListOf(Timed("mine"), Timed("theirs"));
        var cache = NewCache();
        var sync = new GoogleCalendarSync(_remote, cache, () => _now, isOwn: e => e.Id == "mine");

        await sync.SyncAsync(new[] { Sel("primary") });

        Assert.Equal(new[] { "theirs" }, Ids(cache, "primary"));
    }

    // ---------- calendars ----------

    [Fact]
    public async Task A_calendar_that_is_no_longer_selected_leaves_the_cache_and_renames_and_recolours_follow_the_selection()
    {
        var cache = NewCache();
        _remote.OnList = (_, _) => ListOf(Timed("a"));
        await NewSync(cache).SyncAsync(new[] { Sel("primary"), Sel("family", "Family", "#ff0000") });
        Assert.Equal(new[] { "primary", "family" }, cache.Snapshot().Select(c => c.Id).ToArray());

        _now = Start.AddMinutes(5);
        await NewSync(cache).SyncAsync(new[] { Sel("primary", "Work renamed", "#00ff00") });

        var only = Assert.Single(cache.Snapshot());
        Assert.Equal(("primary", "Work renamed", "#00ff00"), (only.Id, only.Name, only.BackgroundColor));
    }

    [Fact]
    public async Task Each_calendar_is_asked_for_by_its_own_id()
    {
        _remote.OnList = (id, _) => ListOf(Timed(id + "-event"));
        var cache = NewCache();

        await NewSync(cache).SyncAsync(new[] { Sel("primary"), Sel("family") });

        Assert.Equal(new[] { "primary", "family" }, _remote.Calls.Select(c => c.CalendarId).ToArray());
        Assert.Equal(new[] { "family-event" }, Ids(cache, "family"));
    }

    // ---------- failures ----------

    [Fact]
    public async Task A_failing_calendar_keeps_its_events_and_the_others_still_sync()
    {
        var cache = NewCache();
        _remote.OnList = (_, _) => ListOf(Timed("old"));
        await NewSync(cache).SyncAsync(new[] { Sel("primary"), Sel("family") });
        _now = Start.AddMinutes(5);
        _remote.OnList = (id, _) => id == "primary"
            ? throw new RemoteApiException(System.Net.HttpStatusCode.InternalServerError, "backendError", "Google Calendar answered 500")
            : ListOf(Timed("new"));

        var report = await NewSync(cache).SyncAsync(new[] { Sel("primary"), Sel("family") });

        Assert.False(report.Ok);
        Assert.Contains("500", report.Calendars[0].Error);
        Assert.True(report.Calendars[1].Ok);
        Assert.Equal(new[] { "old" }, Ids(cache, "primary"));
        Assert.Equal(Start, cache.Get("primary")!.LastSyncStartUtc);   // not advanced: the next sync asks again from the same point
        Assert.Equal(new[] { "new", "old" }, Ids(cache, "family"));
    }

    [Fact]
    public async Task Without_a_connection_the_remaining_calendars_are_not_tried()
    {
        var cache = NewCache();
        _remote.OnList = (_, _) => throw new HttpRequestException("offline");

        var report = await NewSync(cache).SyncAsync(new[] { Sel("primary"), Sel("family") });

        Assert.Equal(2, report.Calendars.Count);
        Assert.All(report.Calendars, c => Assert.Equal(GoogleCalendarSync.NoConnectionError, c.Error));
        Assert.Single(_remote.Calls);
        Assert.Empty(cache.Snapshot());
    }

    [Fact]
    public async Task A_sign_in_that_no_longer_works_stops_the_sync_but_keeps_what_was_finished()
    {
        var cache = NewCache();
        _remote.OnList = (id, _) => id == "family" ? throw new RemoteAuthException("revoked", requiresReconnect: true) : ListOf(Timed("a"));

        var e = await Assert.ThrowsAsync<RemoteAuthException>(() => NewSync(cache).SyncAsync(new[] { Sel("primary"), Sel("family") }));

        Assert.True(e.RequiresReconnect);
        Assert.Equal(new[] { "a" }, Ids(NewCache(), "primary"));
    }

    [Fact]
    public async Task Cancelling_stops_the_sync()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => NewSync(NewCache()).SyncAsync(new[] { Sel("primary") }, ct: cts.Token));

        Assert.Empty(_remote.Calls);
    }

    [Fact]
    public async Task A_cache_that_cannot_be_written_is_reported_not_ignored()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(CachePath, """{ "schemaVersion": 2, "calendars": [] }""");   // from a newer version
        _remote.OnList = (_, _) => ListOf(Timed("a"));

        var report = await NewSync(NewCache()).SyncAsync(new[] { Sel("primary") });

        Assert.False(report.Ok);
        Assert.Contains("saved", Assert.Single(report.Calendars).Error);
    }
}
