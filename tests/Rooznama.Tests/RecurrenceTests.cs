using Rooznama.Services;
using Xunit;

namespace Rooznama.Tests;

public sealed class RecurrenceTests
{
    static readonly CalendarFields Greg = CalendarFieldsFor.Of(RecurrenceCalendar.Gregorian, _ => null);

    static List<DateTime> Days(RecurrenceRule rule, DateTime start, DateTime from, DateTime to, CalendarFields? f = null)
    {
        rule.Normalize(start);
        return rule.Days(start, from, to, f ?? Greg).ToList();
    }

    static RecurrenceRule Rule(RecurrenceFrequency f, int interval = 1) => new() { Frequency = f, Interval = interval };

    [Fact]
    public void Daily_every_three_days()
    {
        var days = Days(Rule(RecurrenceFrequency.Daily, 3), new DateTime(2026, 11, 1), new DateTime(2026, 11, 1), new DateTime(2026, 11, 12));
        Assert.Equal(new[] { 1, 4, 7, 10 }, days.Select(d => d.Day));
    }

    [Fact]
    public void Nothing_comes_before_the_start()
    {
        Assert.Empty(Days(Rule(RecurrenceFrequency.Daily), new DateTime(2026, 11, 10), new DateTime(2026, 11, 1), new DateTime(2026, 11, 10)));
    }

    [Fact]
    public void A_count_counts_from_the_start_even_when_the_window_is_later()
    {
        var rule = Rule(RecurrenceFrequency.Daily);
        rule.Count = 3;
        var start = new DateTime(2026, 11, 1);
        Assert.Equal(3, Days(rule, start, new DateTime(2026, 11, 1), new DateTime(2026, 12, 1)).Count);
        Assert.Equal(new[] { 3 }, Days(rule, start, new DateTime(2026, 11, 3), new DateTime(2026, 12, 1)).Select(d => d.Day));
        Assert.Empty(Days(rule, start, new DateTime(2026, 11, 4), new DateTime(2026, 12, 1)));
    }

    [Fact]
    public void An_until_date_is_the_last_possible_day()
    {
        var rule = Rule(RecurrenceFrequency.Daily);
        rule.Until = new DateTime(2026, 11, 3, 15, 0, 0);
        var days = Days(rule, new DateTime(2026, 11, 1), new DateTime(2026, 11, 1), new DateTime(2026, 11, 30));
        Assert.Equal(new[] { 1, 2, 3 }, days.Select(d => d.Day));
    }

    [Fact]
    public void Monthly_on_the_31st_skips_the_short_months()
    {
        var days = Days(Rule(RecurrenceFrequency.Monthly), new DateTime(2026, 1, 31), new DateTime(2026, 1, 1), new DateTime(2026, 7, 1));
        Assert.Equal(new[] { new DateTime(2026, 1, 31), new DateTime(2026, 3, 31), new DateTime(2026, 5, 31) }, days);
    }

    [Fact]
    public void Monthly_on_the_last_day()
    {
        var rule = Rule(RecurrenceFrequency.Monthly);
        rule.MonthlyPattern = MonthlyPattern.LastDayOfMonth;
        var days = Days(rule, new DateTime(2026, 1, 31), new DateTime(2026, 1, 1), new DateTime(2026, 4, 1));
        Assert.Equal(new[] { new DateTime(2026, 1, 31), new DateTime(2026, 2, 28), new DateTime(2026, 3, 31) }, days);
    }

    [Fact]
    public void Monthly_on_the_first_and_on_the_last_weekday()
    {
        var first = Rule(RecurrenceFrequency.Monthly);
        first.MonthlyPattern = MonthlyPattern.NthWeekday;
        // Thursday 5 Nov 2026 is the first Thursday
        Assert.Equal(new[] { new DateTime(2026, 11, 5), new DateTime(2026, 12, 3) },
            Days(first, new DateTime(2026, 11, 5), new DateTime(2026, 11, 1), new DateTime(2027, 1, 1)));

        var last = Rule(RecurrenceFrequency.Monthly);
        last.MonthlyPattern = MonthlyPattern.LastWeekday;
        Assert.Equal(new[] { new DateTime(2026, 11, 26), new DateTime(2026, 12, 31) },
            Days(last, new DateTime(2026, 11, 26), new DateTime(2026, 11, 1), new DateTime(2027, 1, 1)));
    }

    [Fact]
    public void A_Jalali_monthly_rule_follows_the_Shamsi_day()
    {
        var rule = Rule(RecurrenceFrequency.Monthly);
        rule.Calendar = RecurrenceCalendar.Jalali;
        var f = CalendarFieldsFor.Of(RecurrenceCalendar.Jalali, _ => null);
        // 1 Farvardin 1405 = 21 Mar 2026; Farvardin has 31 days
        var days = Days(rule, new DateTime(2026, 3, 21), new DateTime(2026, 3, 1), new DateTime(2026, 6, 1), f);
        Assert.Equal(new[] { new DateTime(2026, 3, 21), new DateTime(2026, 4, 21), new DateTime(2026, 5, 22) }, days);
    }

    [Fact]
    public void A_Hijri_yearly_rule_uses_the_Hijri_function_it_is_given()
    {
        static HijriDate? Fake(DateTime d) => d.Date == new DateTime(2026, 6, 25) || d.Date == new DateTime(2027, 6, 14) ? new HijriDate(1448, 1, 10) : new HijriDate(1448, 5, 5);
        var rule = Rule(RecurrenceFrequency.Yearly);
        rule.Calendar = RecurrenceCalendar.Hijri;
        var days = Days(rule, new DateTime(2026, 6, 25), new DateTime(2026, 1, 1), new DateTime(2028, 1, 1), CalendarFieldsFor.Of(RecurrenceCalendar.Hijri, Fake));
        Assert.Equal(new[] { new DateTime(2026, 6, 25), new DateTime(2027, 6, 14) }, days);
    }

    [Fact]
    public void Normalize_makes_a_weekly_rule_default_to_the_weekday_of_the_start_and_clears_what_does_not_apply()
    {
        var rule = Rule(RecurrenceFrequency.Weekly, 0);
        rule.MonthlyPattern = MonthlyPattern.LastWeekday;
        rule.Calendar = RecurrenceCalendar.Hijri;
        rule.Count = 4;
        rule.Until = new DateTime(2027, 1, 1);
        rule.Normalize(new DateTime(2026, 11, 7));   // a Saturday

        Assert.Equal(1, rule.Interval);
        Assert.Equal(new[] { DayOfWeek.Saturday }, rule.WeekDays);
        Assert.Equal(MonthlyPattern.DayOfMonth, rule.MonthlyPattern);
        Assert.Equal(RecurrenceCalendar.Gregorian, rule.Calendar);
        Assert.Null(rule.Until);   // a count and an end date never go together
    }

    // ---------- iCalendar RRULE ----------
    [Fact]
    public void Gregorian_rules_become_the_RRULE_Google_stores()
    {
        var thu = new DateTime(2026, 11, 5);   // Thursday, the first of its month

        var weekly = new RecurrenceRule { Frequency = RecurrenceFrequency.Weekly, Interval = 2, WeekDays = new() { DayOfWeek.Wednesday, DayOfWeek.Monday }, Count = 5 };
        weekly.Normalize(thu);
        Assert.Equal("RRULE:FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE;COUNT=5", weekly.ToRrule(thu, true));

        var day = Rule(RecurrenceFrequency.Monthly);
        Assert.Equal("RRULE:FREQ=MONTHLY;BYMONTHDAY=5", day.ToRrule(thu, true));
        day.MonthlyPattern = MonthlyPattern.NthWeekday;
        Assert.Equal("RRULE:FREQ=MONTHLY;BYDAY=1TH", day.ToRrule(thu, true));
        day.MonthlyPattern = MonthlyPattern.LastWeekday;
        Assert.Equal("RRULE:FREQ=MONTHLY;BYDAY=-1TH", day.ToRrule(thu, true));
        day.MonthlyPattern = MonthlyPattern.LastDayOfMonth;
        Assert.Equal("RRULE:FREQ=MONTHLY;BYMONTHDAY=-1", day.ToRrule(thu, true));

        Assert.Equal("RRULE:FREQ=DAILY", Rule(RecurrenceFrequency.Daily).ToRrule(thu, true));
        Assert.Equal("RRULE:FREQ=YEARLY", Rule(RecurrenceFrequency.Yearly).ToRrule(thu, true));
    }

    [Fact]
    public void An_end_date_is_a_date_for_all_day_events_and_the_end_of_that_day_in_UTC_for_timed_ones()
    {
        var rule = Rule(RecurrenceFrequency.Daily);
        rule.Until = new DateTime(2027, 12, 31);
        Assert.Equal("RRULE:FREQ=DAILY;UNTIL=20271231", rule.ToRrule(new DateTime(2026, 11, 5), true));
        Assert.Equal("RRULE:FREQ=DAILY;UNTIL=20271231T235959Z", rule.ToRrule(new DateTime(2026, 11, 5, 9, 0, 0), false, TimeZoneInfo.Utc));
    }

    [Fact]
    public void Shamsi_and_Hijri_monthly_and_yearly_rules_have_no_RRULE()
    {
        var start = new DateTime(2026, 11, 5);
        Assert.Null(new RecurrenceRule { Frequency = RecurrenceFrequency.Monthly, Calendar = RecurrenceCalendar.Jalali }.ToRrule(start, true));
        Assert.Null(new RecurrenceRule { Frequency = RecurrenceFrequency.Yearly, Calendar = RecurrenceCalendar.Hijri }.ToRrule(start, true));
        Assert.Null(new RecurrenceRule { Frequency = RecurrenceFrequency.None }.ToRrule(start, true));
        // daily and weekly count days, which are the same in every calendar
        Assert.NotNull(new RecurrenceRule { Frequency = RecurrenceFrequency.Daily, Calendar = RecurrenceCalendar.Jalali }.ToRrule(start, true));
    }

    [Theory]
    [InlineData("RRULE:FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE;COUNT=5")]
    [InlineData("RRULE:FREQ=MONTHLY;BYDAY=1TH")]
    [InlineData("RRULE:FREQ=MONTHLY;BYDAY=-1TH")]
    [InlineData("RRULE:FREQ=MONTHLY;BYMONTHDAY=-1;UNTIL=20271231")]
    [InlineData("RRULE:FREQ=DAILY;INTERVAL=3")]
    [InlineData("RRULE:FREQ=YEARLY")]
    public void An_RRULE_survives_reading_and_writing(string text)
    {
        var start = new DateTime(2026, 11, 5);   // Thursday
        var rule = RecurrenceRule.FromRrule(text, start, isAllDay: true);
        Assert.NotNull(rule);
        Assert.Equal(text, rule!.ToRrule(start, true));
    }

    [Fact]
    public void An_RRULE_without_the_prefix_and_a_UTC_end_time_are_understood()
    {
        var rule = RecurrenceRule.FromRrule("FREQ=DAILY;UNTIL=20271231T235959Z", new DateTime(2026, 11, 5, 9, 0, 0), false, TimeZoneInfo.Utc);
        Assert.Equal(new DateTime(2027, 12, 31), rule!.Until);
    }

    [Theory]
    [InlineData("RRULE:FREQ=HOURLY")]
    [InlineData("RRULE:FREQ=MONTHLY;BYMONTHDAY=1,15")]
    [InlineData("RRULE:FREQ=MONTHLY;BYDAY=2TH")]          // the start is the first Thursday, not the second
    [InlineData("RRULE:FREQ=MONTHLY;BYSETPOS=1;BYDAY=TH")]
    [InlineData("RRULE:FREQ=DAILY;COUNT=3;UNTIL=20271231")]
    [InlineData("RRULE:FREQ=YEARLY;BYMONTH=3")]
    [InlineData("not a rule")]
    [InlineData("")]
    public void What_cannot_be_expressed_is_refused_so_the_event_can_stay_as_it_is(string text)
    {
        Assert.Null(RecurrenceRule.FromRrule(text, new DateTime(2026, 11, 5), true));
    }

    // ---------- what Google cannot hold ----------
    [Fact]
    public void A_Jalali_yearly_rule_becomes_an_RDATE_of_Gregorian_days_that_are_all_1_Farvardin()
    {
        var rule = Rule(RecurrenceFrequency.Yearly);
        rule.Calendar = RecurrenceCalendar.Jalali;
        rule.Normalize(new DateTime(2026, 3, 21));
        var f = CalendarFieldsFor.Of(RecurrenceCalendar.Jalali, _ => null);

        var line = rule.ToRdate(new DateTime(2026, 3, 21), true, f, new DateTime(2029, 12, 31));
        Assert.StartsWith("RDATE;VALUE=DATE:", line);
        var days = line![17..].Split(',').Select(t => DateTime.ParseExact(t, "yyyyMMdd", null)).ToList();

        Assert.Equal(3, days.Count);                              // 1406, 1407, 1408 (the start itself is DTSTART)
        Assert.Equal(new DateTime(2027, 3, 21), days[0]);
        var pc = new System.Globalization.PersianCalendar();
        Assert.All(days, d => Assert.Equal((1, 1), (pc.GetMonth(d), pc.GetDayOfMonth(d))));
        Assert.Null(rule.ToRrule(new DateTime(2026, 3, 21), true));
    }

    [Fact]
    public void A_timed_RDATE_is_a_list_of_UTC_moments_and_a_Gregorian_rule_has_none()
    {
        var rule = Rule(RecurrenceFrequency.Monthly);
        rule.Calendar = RecurrenceCalendar.Jalali;
        var f = CalendarFieldsFor.Of(RecurrenceCalendar.Jalali, _ => null);
        var line = rule.ToRdate(new DateTime(2026, 3, 21, 9, 30, 0), false, f, new DateTime(2026, 6, 1), TimeZoneInfo.Utc);
        Assert.Equal("RDATE:20260421T093000Z,20260522T093000Z", line);   // 1 Ordibehesht and 1 Khordad 1405

        Assert.Null(Rule(RecurrenceFrequency.Monthly).ToRdate(new DateTime(2026, 3, 21), true, Greg, new DateTime(2027, 1, 1)));
    }

    [Fact]
    public void The_rule_survives_as_an_extended_property()
    {
        var rule = Rule(RecurrenceFrequency.Monthly, 2);
        rule.Calendar = RecurrenceCalendar.Hijri;
        rule.MonthlyPattern = MonthlyPattern.LastDayOfMonth;
        rule.Count = 6;

        var back = RecurrenceRule.FromProperty(rule.ToProperty())!;
        Assert.Equal((RecurrenceFrequency.Monthly, 2, RecurrenceCalendar.Hijri, MonthlyPattern.LastDayOfMonth, 6),
                     (back.Frequency, back.Interval, back.Calendar, back.MonthlyPattern, back.Count));
        Assert.Null(RecurrenceRule.FromProperty("{ not json"));
        Assert.Null(RecurrenceRule.FromProperty(null));
    }
}
