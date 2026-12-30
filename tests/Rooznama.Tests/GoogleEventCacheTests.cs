using Rooznama.Services;
using Xunit;

namespace Rooznama.Tests;

public sealed class GoogleEventCacheTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "rooznama-gcache-" + Guid.NewGuid().ToString("N"));
    readonly List<string> _log = new();

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    string FilePath => Path.Combine(_dir, "google-events-cache.json");
    GoogleEventCache NewCache() => new(FilePath, _log.Add);

    static GoogleCachedCalendar Calendar(string id, string name = "Work", params RemoteEvent[] events)
    {
        var c = new GoogleCachedCalendar { Id = id, Name = name, BackgroundColor = "#9fe1e7", TimeZone = "Asia/Tehran" };
        c.Events.AddRange(events);
        return c;
    }

    static RemoteEvent Timed(string id) => new()
    {
        Id = id, Status = "confirmed", ETag = "\"1\"", Summary = "Standup " + char.ConvertFromUtf32(0x1F600), ColorId = "11",
        Start = new RemoteEventTime { DateTimeValue = new DateTimeOffset(2026, 12, 29, 9, 0, 0, TimeSpan.FromMinutes(210)), TimeZone = "Asia/Tehran" },
        End = new RemoteEventTime { DateTimeValue = new DateTimeOffset(2026, 12, 29, 9, 30, 0, TimeSpan.FromMinutes(210)), TimeZone = "Asia/Tehran" },
        Reminders = new RemoteReminders { UseDefault = false, Overrides = new List<RemoteReminder> { new() { Method = "popup", Minutes = 10 } } },
        ExtendedProperties = new RemoteExtendedProperties { Private = new Dictionary<string, string> { ["k"] = "v" } },
    };

    static RemoteEvent AllDay(string id) => new()
    {
        Id = id, Status = "confirmed", Summary = "Day off",
        Start = new RemoteEventTime { Date = new DateOnly(2026, 12, 30) },
        End = new RemoteEventTime { Date = new DateOnly(2026, 12, 31) },
    };

    [Fact]
    public void Nothing_is_read_or_created_until_it_is_needed()
    {
        var cache = NewCache();

        Assert.False(File.Exists(FilePath));
        Assert.Empty(cache.Snapshot());
        Assert.True(cache.CanWrite);
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void Calendars_and_their_events_survive_a_restart_exactly()
    {
        var calendar = Calendar("primary", "Work", Timed("a"), AllDay("b"));
        calendar.DefaultReminders.Add(new RemoteReminder { Method = "popup", Minutes = 30 });
        calendar.WindowFrom = new DateTimeOffset(2025, 12, 1, 0, 0, 0, TimeSpan.Zero);
        calendar.WindowTo = new DateTimeOffset(2029, 1, 1, 0, 0, 0, TimeSpan.Zero);
        calendar.LastFullUtc = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        calendar.LastSyncStartUtc = calendar.LastFullUtc;
        Assert.True(NewCache().Update(calendar));

        var back = Assert.Single(NewCache().Snapshot());

        Assert.Equal(("primary", "Work", "#9fe1e7", "Asia/Tehran"), (back.Id, back.Name, back.BackgroundColor, back.TimeZone));
        Assert.Equal(calendar.WindowFrom, back.WindowFrom);
        Assert.Equal(calendar.WindowTo, back.WindowTo);
        Assert.Equal(calendar.LastFullUtc, back.LastFullUtc);
        Assert.Equal(calendar.LastSyncStartUtc, back.LastSyncStartUtc);
        Assert.Equal(30, Assert.Single(back.DefaultReminders).Minutes);
        var timed = back.Events[0];
        Assert.Equal("Standup " + char.ConvertFromUtf32(0x1F600), timed.Summary);
        Assert.Equal("\"1\"", timed.ETag);
        Assert.Equal(new DateTimeOffset(2026, 12, 29, 9, 0, 0, TimeSpan.FromMinutes(210)), timed.Start!.DateTimeValue);
        Assert.Equal(TimeSpan.FromMinutes(210), timed.Start.DateTimeValue!.Value.Offset);
        Assert.Equal("Asia/Tehran", timed.Start.TimeZone);
        Assert.Equal(10, Assert.Single(timed.Reminders!.Overrides!).Minutes);
        Assert.Equal("v", timed.ExtendedProperties!.Private!["k"]);
        var allDay = back.Events[1];
        Assert.Equal(new DateOnly(2026, 12, 30), allDay.Start!.Date);
        Assert.Equal(new DateOnly(2026, 12, 31), allDay.End!.Date);
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Fact]
    public void Updating_replaces_the_calendar_in_place_and_removing_keeps_only_the_listed()
    {
        var cache = NewCache();
        cache.Update(Calendar("a", "First"));
        cache.Update(Calendar("b", "Second"));
        cache.Update(Calendar("a", "First renamed", Timed("x")));

        Assert.Equal(new[] { "a", "b" }, cache.Snapshot().Select(c => c.Id).ToArray());
        Assert.Equal("First renamed", cache.Get("a")!.Name);
        Assert.Single(cache.Get("a")!.Events);

        Assert.True(cache.RemoveExcept(new[] { "b" }));
        Assert.Equal(new[] { "b" }, NewCache().Snapshot().Select(c => c.Id).ToArray());
        Assert.Null(NewCache().Get("a"));
    }

    [Fact]
    public void Clearing_deletes_the_file()
    {
        var cache = NewCache();
        cache.Update(Calendar("a", "First", Timed("x")));
        Assert.True(File.Exists(FilePath));

        Assert.True(cache.Clear());

        Assert.False(File.Exists(FilePath));
        Assert.Empty(cache.Snapshot());
        Assert.Empty(NewCache().Snapshot());
    }

    [Fact]
    public void Changed_is_raised_by_real_changes_only()
    {
        var cache = NewCache();
        int changes = 0;
        cache.Changed += () => changes++;

        cache.Update(Calendar("a"));
        Assert.Equal(1, changes);
        cache.RemoveExcept(new[] { "a" });      // nothing to remove
        Assert.Equal(1, changes);
        cache.RemoveExcept(new[] { "zzz" });
        Assert.Equal(2, changes);
        cache.Clear();
        Assert.Equal(3, changes);
    }

    [Fact]
    public void A_damaged_file_is_kept_as_bad_and_the_cache_starts_empty_and_can_be_written()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ this is not json");

        var cache = NewCache();

        Assert.Empty(cache.Snapshot());
        Assert.True(File.Exists(FilePath + ".bad"));
        Assert.False(File.Exists(FilePath));
        Assert.True(cache.CanWrite);
        Assert.True(cache.Update(Calendar("a")));
        Assert.Contains(_log, l => l.Contains("damaged"));
    }

    [Fact]
    public void A_file_from_a_newer_version_is_recognised_before_it_is_parsed_and_never_touched()
    {
        Directory.CreateDirectory(_dir);
        const string newer = """{ "schemaVersion": 2, "calendars": [ { "id": "x", "events": "not a list any more" } ] }""";
        File.WriteAllText(FilePath, newer);

        var cache = NewCache();

        Assert.False(cache.CanWrite);
        Assert.Empty(cache.Snapshot());
        Assert.False(cache.Update(Calendar("a")));
        Assert.False(cache.RemoveExcept(Array.Empty<string>()));
        Assert.False(cache.Clear());
        Assert.False(File.Exists(FilePath + ".bad"));
        Assert.Equal(newer, File.ReadAllText(FilePath));
    }
}
