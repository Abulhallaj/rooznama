using Rooznama.Services;
using Xunit;

namespace Rooznama.Tests;

public sealed class ReminderTests
{
    static ReminderCandidate Timed(DateTime start, params int[] minutes) =>
        new("k", "جلسه", start, start.AddHours(1), false, minutes.Select(m => new EventReminder { Minutes = m }).ToList());

    static ReminderCandidate AllDay(DateTime day, params int[] minutes) =>
        new("k", "تولد", day.Date, day.Date.AddDays(1), true, minutes.Select(m => new EventReminder { Minutes = m }).ToList());

    [Fact]
    public void A_reminder_fires_once_in_the_window_it_falls_in()
    {
        var e = Timed(new DateTime(2026, 12, 7, 10, 0, 0), 10);   // due 09:50
        Assert.Empty(ReminderPlanner.Due(new[] { e }, new DateTime(2026, 12, 7, 9, 0, 0), new DateTime(2026, 12, 7, 9, 49, 59)));

        var due = Assert.Single(ReminderPlanner.Due(new[] { e }, new DateTime(2026, 12, 7, 9, 49, 30), new DateTime(2026, 12, 7, 9, 50, 0)));
        Assert.Equal(new DateTime(2026, 12, 7, 9, 50, 0), due.At);

        // the next window starts where this one ended: no second notification
        Assert.Empty(ReminderPlanner.Due(new[] { e }, new DateTime(2026, 12, 7, 9, 50, 0), new DateTime(2026, 12, 7, 9, 50, 30)));
    }

    [Fact]
    public void Several_reminders_of_one_event_fire_in_time_order()
    {
        var e = Timed(new DateTime(2026, 12, 7, 10, 0, 0), 10, 60, 0);
        var due = ReminderPlanner.Due(new[] { e }, new DateTime(2026, 12, 7, 8, 0, 0), new DateTime(2026, 12, 7, 10, 0, 0));
        Assert.Equal(new[] { 60, 10, 0 }, due.Select(d => d.Reminder.Minutes));
    }

    [Fact]
    public void An_occurrence_that_is_over_is_not_announced_after_a_long_sleep()
    {
        var e = Timed(new DateTime(2026, 12, 7, 10, 0, 0), 10);
        Assert.Empty(ReminderPlanner.Due(new[] { e }, new DateTime(2026, 12, 7, 9, 0, 0), new DateTime(2026, 12, 7, 11, 30, 0)));
        // still running: it is
        Assert.Single(ReminderPlanner.Due(new[] { e }, new DateTime(2026, 12, 7, 9, 0, 0), new DateTime(2026, 12, 7, 10, 30, 0)));
    }

    [Fact]
    public void An_all_day_reminder_can_fire_on_the_day_itself_or_before_it()
    {
        var day = new DateTime(2026, 12, 7);
        var onTheDay = AllDay(day, -540);   // 09:00 on the day
        var dayBefore = AllDay(day, 900);   // 09:00 the day before

        Assert.Single(ReminderPlanner.Due(new[] { onTheDay }, new DateTime(2026, 12, 7, 8, 59, 0), new DateTime(2026, 12, 7, 9, 0, 0)));
        Assert.Single(ReminderPlanner.Due(new[] { dayBefore }, new DateTime(2026, 12, 6, 8, 59, 0), new DateTime(2026, 12, 6, 9, 0, 0)));
        // a computer that was off until noon still shows the day's reminder, because the day is not over
        Assert.Single(ReminderPlanner.Due(new[] { onTheDay }, new DateTime(2026, 12, 6, 22, 0, 0), new DateTime(2026, 12, 7, 12, 0, 0)));
    }

    [Fact]
    public void Email_reminders_are_not_shown_here()
    {
        var e = new ReminderCandidate("k", "x", new DateTime(2026, 12, 7, 10, 0, 0), new DateTime(2026, 12, 7, 11, 0, 0), false,
            new[] { new EventReminder { Method = ReminderMethod.Email, Minutes = 10 } });
        Assert.Empty(ReminderPlanner.Due(new[] { e }, new DateTime(2026, 12, 7, 9, 0, 0), new DateTime(2026, 12, 7, 10, 0, 0)));
    }

    [Fact]
    public void Normalize_keeps_Googles_limits()
    {
        var many = Enumerable.Range(1, 8).Select(i => new EventReminder { Minutes = i * 10 }).ToList();
        Assert.Equal(ReminderPlanner.MaxCount, ReminderPlanner.Normalize(many, false).Count);

        var odd = new[] { new EventReminder { Minutes = -30 }, new EventReminder { Minutes = 50000 } };
        Assert.Equal(new[] { ReminderPlanner.MaxMinutes, 0 }, ReminderPlanner.Normalize(odd, false).Select(r => r.Minutes));
        Assert.Equal(new[] { ReminderPlanner.MaxMinutes, -30 }, ReminderPlanner.Normalize(odd, true).Select(r => r.Minutes));
    }
}
