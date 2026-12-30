using Rooznama.Services;
using Xunit;

namespace Rooznama.Tests;

public sealed class GoogleEventMapperTests
{
    static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;
    static readonly TimeZoneInfo Plus330 = TimeZoneInfo.CreateCustomTimeZone("test+3:30", TimeSpan.FromMinutes(210), "test", "test");

    static GoogleCachedCalendar Calendar() => new()
    {
        Id = "cal", Name = "Work", BackgroundColor = "#9fe1e7",
        DefaultReminders = new List<RemoteReminder> { new() { Method = "popup", Minutes = 30 }, new() { Method = "email", Minutes = 60 } },
    };

    static RemoteEvent Timed(string start = "2026-12-29T09:00:00+03:30", string end = "2026-12-29T10:00:00+03:30") => new()
    {
        Id = "e1", Status = "confirmed", Summary = "Standup",
        Start = new RemoteEventTime { DateTimeValue = DateTimeOffset.Parse(start, System.Globalization.CultureInfo.InvariantCulture) },
        End = new RemoteEventTime { DateTimeValue = DateTimeOffset.Parse(end, System.Globalization.CultureInfo.InvariantCulture) },
    };

    static RemoteEvent AllDay(string start = "2026-12-30", string? end = "2026-12-31") => new()
    {
        Id = "e2", Status = "confirmed", Summary = "Day off",
        Start = new RemoteEventTime { Date = DateOnly.Parse(start) },
        End = end is null ? null : new RemoteEventTime { Date = DateOnly.Parse(end) },
    };

    static MappedGoogleEvent Map(RemoteEvent e, TimeZoneInfo? clock = null) => GoogleEventMapper.Map(Calendar(), e, clock: clock ?? Utc)!;

    [Fact]
    public void A_timed_event_moves_to_the_clock_of_the_computer_and_carries_its_calendar()
    {
        var m = Map(Timed(), Utc);

        Assert.Equal(new DateTime(2026, 12, 29, 5, 30, 0), m.Start);   // 09:00 at +03:30
        Assert.Equal(new DateTime(2026, 12, 29, 6, 30, 0), m.End);
        Assert.Equal(DateTimeKind.Unspecified, m.Start.Kind);
        Assert.False(m.IsAllDay);
        Assert.Equal("cal|e1", m.Id);
        Assert.Equal("Standup", m.Title);
        Assert.Equal(("Work", "#9fe1e7"), (m.CalendarName, m.CalendarColor));

        Assert.Equal(new DateTime(2026, 12, 29, 9, 0, 0), Map(Timed(), Plus330).Start);
    }

    [Fact]
    public void An_all_day_event_keeps_its_dates_and_the_exclusive_end()
    {
        var m = Map(AllDay());

        Assert.True(m.IsAllDay);
        Assert.Equal(new DateTime(2026, 12, 30), m.Start);
        Assert.Equal(new DateTime(2026, 12, 31), m.End);
    }

    [Fact]
    public void An_all_day_event_without_a_usable_end_lasts_one_day()
    {
        Assert.Equal(new DateTime(2026, 12, 31), Map(AllDay(end: null)).End);
        Assert.Equal(new DateTime(2026, 12, 31), Map(AllDay(end: "2026-12-30")).End);   // an end that is not after the start
    }

    [Fact]
    public void An_event_without_a_usable_start_is_left_out()
    {
        var calendar = Calendar();
        Assert.Null(GoogleEventMapper.Map(calendar, new RemoteEvent { Id = "x" }));
        Assert.Null(GoogleEventMapper.Map(calendar, new RemoteEvent { Id = "x", Start = new RemoteEventTime { TimeZone = "Asia/Tehran" } }));
    }

    [Fact]
    public void One_occurrence_of_a_series_is_marked_as_repeating()
    {
        var e = Timed();
        Assert.False(Map(e).Repeats);
        e.RecurringEventId = "master";
        Assert.True(Map(e).Repeats);
    }

    [Theory]
    [InlineData("1", "1")]
    [InlineData("11", "11")]
    [InlineData("12", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Only_the_eleven_event_colours_are_passed_on(string? colorId, string? expected)
    {
        var e = Timed();
        e.ColorId = colorId;
        Assert.Equal(expected, Map(e).ColorId);
    }

    [Fact]
    public void The_place_comes_first_and_html_in_the_description_becomes_plain_text()
    {
        var e = Timed();
        e.Location = "Room 4";
        e.Description = "Agenda:<br>1. Budget<br/>2. <a href=\"https://x.test\">Plan</a> &amp; risks<p>Bring &lt;notes&gt;</p>";

        Assert.Equal("Room 4\nAgenda:\n1. Budget\n2. Plan & risks\nBring <notes>", Map(e).Description);
    }

    [Fact]
    public void Without_a_place_or_description_there_is_none()
    {
        var e = Timed();
        e.Description = "   ";
        Assert.Null(Map(e).Description);
        e.Location = "Hall";
        Assert.Equal("Hall", Map(e).Description);
    }

    [Fact]
    public void An_event_with_its_own_reminders_gets_them_and_only_notifications()
    {
        var e = Timed();
        e.Reminders = new RemoteReminders
        {
            UseDefault = false,
            Overrides = new List<RemoteReminder> { new() { Method = "popup", Minutes = 10 }, new() { Method = "email", Minutes = 1440 }, new() { Method = "popup", Minutes = 120 } },
        };

        var reminders = Map(e).Reminders;

        Assert.Equal(new[] { 120, 10 }, reminders.Select(r => r.Minutes).ToArray());   // largest first, the email is Google's to send
        Assert.All(reminders, r => Assert.Equal(ReminderMethod.Popup, r.Method));
    }

    [Fact]
    public void Using_the_defaults_or_saying_nothing_gives_the_calendars_default_reminders()
    {
        var e = Timed();
        e.Reminders = new RemoteReminders { UseDefault = true };
        Assert.Equal(30, Assert.Single(Map(e).Reminders).Minutes);

        e.Reminders = null;
        Assert.Equal(30, Assert.Single(Map(e).Reminders).Minutes);
    }

    [Fact]
    public void An_event_that_switched_reminders_off_has_none()
    {
        var e = Timed();
        e.Reminders = new RemoteReminders { UseDefault = false, Overrides = null };
        Assert.Empty(Map(e).Reminders);
    }

    [Fact]
    public void Reminders_are_kept_within_the_limits_without_duplicates()
    {
        var e = Timed();
        e.Reminders = new RemoteReminders
        {
            UseDefault = false,
            Overrides = new[] { 0, 5, 10, 15, 30, 60, 60 }.Select(m => new RemoteReminder { Method = "popup", Minutes = m }).ToList(),
        };

        var minutes = Map(e).Reminders.Select(r => r.Minutes).ToArray();

        Assert.Equal(new[] { 60, 30, 15, 10, 5 }, minutes);   // five at most, the 60 only once
    }

    [Fact]
    public void An_all_day_reminder_means_minutes_before_midnight_of_the_first_day()
    {
        var e = AllDay();
        e.Reminders = new RemoteReminders { UseDefault = false, Overrides = new List<RemoteReminder> { new() { Method = "popup", Minutes = 420 } } };

        Assert.Equal(420, Assert.Single(Map(e).Reminders).Minutes);   // "the day before at 17:00"
    }

    [Fact]
    public void A_window_keeps_what_overlaps_it_and_drops_the_rest()
    {
        var from = new DateTime(2026, 12, 29, 0, 0, 0);
        var to = new DateTime(2026, 12, 30, 0, 0, 0);
        bool Shown(RemoteEvent e) => GoogleEventMapper.Map(Calendar(), e, from, to, Utc) is not null;

        Assert.True(Shown(Timed("2026-12-29T09:00:00Z", "2026-12-29T10:00:00Z")));
        Assert.True(Shown(Timed("2026-12-28T23:00:00Z", "2026-12-29T01:00:00Z")));   // began before the window, still running
        Assert.False(Shown(Timed("2026-12-28T22:00:00Z", "2026-12-29T00:00:00Z")));  // ended exactly when the window starts
        Assert.False(Shown(Timed("2026-12-30T00:00:00Z", "2026-12-30T01:00:00Z")));  // starts exactly when it ends
        Assert.True(Shown(Timed("2026-12-29T12:00:00Z", "2026-12-29T12:00:00Z")));   // no length, inside
        Assert.True(Shown(AllDay("2026-12-29", "2026-12-30")));
        Assert.False(Shown(AllDay("2026-12-28", "2026-12-29")));                     // the day before: its end is exclusive
    }
}
