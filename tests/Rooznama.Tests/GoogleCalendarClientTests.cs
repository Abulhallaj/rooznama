using System.Net;
using System.Net.Http.Headers;
using System.Web;
using Rooznama.Services;
using Xunit;

namespace Rooznama.Tests;

public sealed class GoogleCalendarClientTests
{
    static readonly string Smile = char.ConvertFromUtf32(0x1F600);

    const string CalendarList = """
        { "items": [
          { "id": "ali@example.com", "summary": "ali@example.com", "primary": true, "accessRole": "owner", "timeZone": "Asia/Tehran",
            "backgroundColor": "#9fe1e7", "foregroundColor": "#000000", "defaultReminders": [ { "method": "popup", "minutes": 10 } ] },
          { "id": "en.usa#holiday@group.v.calendar.google.com", "summary": "Holidays in United States", "summaryOverride": "US holidays", "accessRole": "reader" }
        ] }
        """;

    const string EventsPage1 = """
        { "timeZone": "Asia/Tehran", "defaultReminders": [ { "method": "popup", "minutes": 30 } ], "nextPageToken": "p2", "items": [
          { "id": "a1", "status": "confirmed", "etag": "\"111\"", "summary": "Standup \ud83d\ude00", "description": "notes", "colorId": "11",
            "start": { "dateTime": "2026-12-29T09:00:00+03:30", "timeZone": "Asia/Tehran" },
            "end": { "dateTime": "2026-12-29T09:30:00+03:30", "timeZone": "Asia/Tehran" },
            "recurringEventId": "master1", "originalStartTime": { "dateTime": "2026-12-29T09:00:00+03:30" },
            "reminders": { "useDefault": true },
            "extendedProperties": { "private": { "rooznamaId": "abc" } } }
        ] }
        """;

    const string EventsPage2 = """
        { "items": [
          { "id": "b2", "status": "confirmed", "summary": "Day off", "start": { "date": "2026-12-30" }, "end": { "date": "2026-12-31" },
            "reminders": { "useDefault": false, "overrides": [ { "method": "popup", "minutes": 420 } ] } },
          { "id": "c3", "status": "cancelled" }
        ] }
        """;

    static GoogleCalendarClient NewClient(FakeHttp http, List<TimeSpan>? delays = null, Func<bool, CancellationToken, Task<string>>? token = null, int attempts = 4)
    {
        delays ??= new List<TimeSpan>();
        return new GoogleCalendarClient(new HttpClient(http),
            token ?? ((force, ct) => Task.FromResult(force ? "fresh" : "tok")),
            (d, ct) => { delays.Add(d); return Task.CompletedTask; },
            attempts);
    }

    static HttpResponseMessage Error(HttpStatusCode status, string reason, int? retryAfterSeconds = null)
    {
        var r = FakeHttp.Json(status, "{ \"error\": { \"code\": " + (int)status + ", \"errors\": [ { \"reason\": \"" + reason + "\" } ] } }");
        if (retryAfterSeconds is { } s) r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(s));
        return r;
    }

    [Fact]
    public async Task Calendars_are_listed_with_their_colour_role_and_default_reminders()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, CalendarList));
        var calendars = await NewClient(http).ListCalendarsAsync();

        Assert.Equal(2, calendars.Count);
        var primary = calendars[0];
        Assert.True(primary.Primary);
        Assert.True(primary.CanWrite);
        Assert.Equal("#9fe1e7", primary.BackgroundColor);
        Assert.Equal("Asia/Tehran", primary.TimeZone);
        Assert.Equal(10, Assert.Single(primary.DefaultReminders!).Minutes);
        var holidays = calendars[1];
        Assert.False(holidays.CanWrite);
        Assert.Equal("US holidays", holidays.DisplayName);
        Assert.Equal("Bearer tok", Assert.Single(http.Calls).Authorization);
    }

    [Fact]
    public async Task The_calendar_list_follows_its_pages()
    {
        var http = new FakeHttp(call => call.Uri.Query.Contains("pageToken=next")
            ? FakeHttp.Json(HttpStatusCode.OK, """{ "items": [ { "id": "two" } ] }""")
            : FakeHttp.Json(HttpStatusCode.OK, """{ "items": [ { "id": "one" } ], "nextPageToken": "next" }"""));

        var calendars = await NewClient(http).ListCalendarsAsync();

        Assert.Equal(new[] { "one", "two" }, calendars.Select(c => c.Id).ToArray());
        Assert.Equal(2, http.Calls.Count);
    }

    [Fact]
    public async Task Events_are_asked_for_as_single_occurrences_in_the_requested_window()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, """{ "items": [] }"""));
        await NewClient(http).ListEventsAsync("primary", new RemoteEventQuery
        {
            TimeMin = new DateTimeOffset(2026, 12, 1, 3, 30, 0, TimeSpan.FromMinutes(210)),   // 00:00 UTC
            TimeMax = new DateTimeOffset(2028, 12, 1, 0, 0, 0, TimeSpan.Zero),
            UpdatedMin = new DateTimeOffset(2026, 12, 28, 15, 0, 0, TimeSpan.Zero),
            ShowDeleted = true,
        });

        var uri = Assert.Single(http.Calls).Uri;
        Assert.EndsWith("/calendars/primary/events", uri.AbsolutePath);
        var q = HttpUtility.ParseQueryString(uri.Query);
        Assert.Equal("true", q["singleEvents"]);
        Assert.Equal("250", q["maxResults"]);
        Assert.Equal("2026-12-01T00:00:00Z", q["timeMin"]);
        Assert.Equal("2028-12-01T00:00:00Z", q["timeMax"]);
        Assert.Equal("2026-12-28T15:00:00Z", q["updatedMin"]);
        Assert.Equal("true", q["showDeleted"]);
    }

    [Fact]
    public async Task A_query_without_limits_sends_none()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, """{ "items": [] }"""));
        await NewClient(http).ListEventsAsync("primary", new RemoteEventQuery());

        var q = HttpUtility.ParseQueryString(Assert.Single(http.Calls).Uri.Query);
        Assert.Null(q["timeMin"]);
        Assert.Null(q["timeMax"]);
        Assert.Null(q["updatedMin"]);
        Assert.Null(q["showDeleted"]);
    }

    [Fact]
    public async Task A_calendar_id_with_special_characters_is_escaped_in_the_path()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, """{ "items": [] }"""));
        await NewClient(http).ListEventsAsync("en.usa#holiday@group.v.calendar.google.com", new RemoteEventQuery());

        Assert.Contains("calendars/en.usa%23holiday%40group.v.calendar.google.com/events", Assert.Single(http.Calls).Uri.OriginalString);
    }

    [Fact]
    public async Task All_pages_are_fetched_and_the_first_page_gives_the_calendar_defaults()
    {
        var http = new FakeHttp(call => FakeHttp.Json(HttpStatusCode.OK, call.Uri.Query.Contains("pageToken=p2") ? EventsPage2 : EventsPage1));
        var list = await NewClient(http).ListEventsAsync("primary", new RemoteEventQuery());

        Assert.Equal(new[] { "a1", "b2", "c3" }, list.Items.Select(e => e.Id).ToArray());
        Assert.Equal("Asia/Tehran", list.TimeZone);
        Assert.Equal(30, Assert.Single(list.DefaultReminders).Minutes);
        Assert.Equal(2, http.Calls.Count);
        Assert.Contains("singleEvents=true", http.Calls[1].Uri.Query);   // the next page keeps every other parameter
    }

    [Fact]
    public async Task A_timed_occurrence_keeps_its_offset_zone_emoji_and_remote_links()
    {
        var http = new FakeHttp(call => FakeHttp.Json(HttpStatusCode.OK, EventsPage1.Replace("\"nextPageToken\": \"p2\",", "")));
        var e = Assert.Single((await NewClient(http).ListEventsAsync("primary", new RemoteEventQuery())).Items);

        Assert.Equal("Standup " + Smile, e.Summary);
        Assert.Equal("11", e.ColorId);
        Assert.Equal("\"111\"", e.ETag);
        Assert.False(e.Start!.IsAllDay);
        Assert.Equal(new DateTimeOffset(2026, 12, 29, 9, 0, 0, TimeSpan.FromMinutes(210)), e.Start.DateTimeValue);
        Assert.Equal(TimeSpan.FromMinutes(210), e.Start.DateTimeValue!.Value.Offset);
        Assert.Equal("Asia/Tehran", e.Start.TimeZone);
        Assert.Equal("master1", e.RecurringEventId);
        Assert.NotNull(e.OriginalStartTime!.DateTimeValue);
        Assert.True(e.Reminders!.UseDefault);
        Assert.Equal("abc", e.ExtendedProperties!.Private!["rooznamaId"]);
    }

    [Fact]
    public async Task An_all_day_event_keeps_its_dates_and_reminder_overrides_and_a_cancelled_one_is_marked()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, EventsPage2));
        var items = (await NewClient(http).ListEventsAsync("primary", new RemoteEventQuery())).Items;

        var day = items[0];
        Assert.True(day.Start!.IsAllDay);
        Assert.Equal(new DateOnly(2026, 12, 30), day.Start.Date);
        Assert.Equal(new DateOnly(2026, 12, 31), day.End!.Date);   // exclusive: a one-day event ends on the next date
        Assert.False(day.Reminders!.UseDefault);
        var reminder = Assert.Single(day.Reminders.Overrides!);
        Assert.Equal(("popup", 420), (reminder.Method, reminder.Minutes));
        Assert.False(day.IsCancelled);
        Assert.True(items[1].IsCancelled);
    }

    [Fact]
    public async Task A_401_is_answered_with_one_fresh_token_and_a_second_try()
    {
        var forced = new List<bool>();
        var http = new FakeHttp(FakeHttp.Sequence(
            () => FakeHttp.Json(HttpStatusCode.Unauthorized, "{}"),
            () => FakeHttp.Json(HttpStatusCode.OK, CalendarList)));
        var client = NewClient(http, token: (force, ct) => { forced.Add(force); return Task.FromResult(force ? "fresh" : "tok"); });

        Assert.Equal(2, (await client.ListCalendarsAsync()).Count);

        Assert.Equal(new[] { false, true }, forced.ToArray());
        Assert.Equal("Bearer tok", http.Calls[0].Authorization);
        Assert.Equal("Bearer fresh", http.Calls[1].Authorization);
    }

    [Fact]
    public async Task A_second_401_means_the_user_has_to_sign_in_again()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.Unauthorized, "{}"));

        var e = await Assert.ThrowsAsync<RemoteAuthException>(() => NewClient(http).ListCalendarsAsync());

        Assert.True(e.RequiresReconnect);
        Assert.Equal(2, http.Calls.Count);
    }

    [Fact]
    public async Task A_429_waits_as_long_as_the_server_asks_and_tries_again()
    {
        var delays = new List<TimeSpan>();
        var http = new FakeHttp(FakeHttp.Sequence(
            () => Error((HttpStatusCode)429, "rateLimitExceeded", retryAfterSeconds: 2),
            () => FakeHttp.Json(HttpStatusCode.OK, CalendarList)));

        Assert.Equal(2, (await NewClient(http, delays).ListCalendarsAsync()).Count);

        Assert.Equal(new[] { TimeSpan.FromSeconds(2) }, delays.ToArray());
    }

    [Fact]
    public async Task A_server_error_is_retried_with_growing_pauses_and_then_reported()
    {
        var delays = new List<TimeSpan>();
        var http = new FakeHttp(_ => Error(HttpStatusCode.InternalServerError, "backendError"));

        var e = await Assert.ThrowsAsync<RemoteApiException>(() => NewClient(http, delays, attempts: 3).ListCalendarsAsync());

        Assert.Equal(HttpStatusCode.InternalServerError, e.Status);
        Assert.Equal("backendError", e.Reason);
        Assert.Equal(3, http.Calls.Count);
        Assert.Equal(new[] { TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2) }, delays.ToArray());
    }

    [Fact]
    public async Task A_rate_limit_403_is_retried_but_a_permission_403_is_not()
    {
        var delays = new List<TimeSpan>();
        var limited = new FakeHttp(FakeHttp.Sequence(
            () => Error(HttpStatusCode.Forbidden, "userRateLimitExceeded"),
            () => FakeHttp.Json(HttpStatusCode.OK, CalendarList)));
        Assert.Equal(2, (await NewClient(limited, delays).ListCalendarsAsync()).Count);
        Assert.Single(delays);

        var denied = new FakeHttp(_ => Error(HttpStatusCode.Forbidden, "forbidden"));
        var e = await Assert.ThrowsAsync<RemoteApiException>(() => NewClient(denied, delays).ListCalendarsAsync());
        Assert.Equal("forbidden", e.Reason);
        Assert.Single(denied.Calls);
        Assert.Single(delays);   // no new pause
    }

    [Theory]
    [InlineData(HttpStatusCode.Gone)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task Other_errors_are_final_and_carry_their_status(HttpStatusCode status)
    {
        var http = new FakeHttp(_ => Error(status, "whatever"));

        var e = await Assert.ThrowsAsync<RemoteApiException>(() => NewClient(http).ListCalendarsAsync());

        Assert.Equal(status, e.Status);
        Assert.Single(http.Calls);
    }

    [Fact]
    public async Task An_answer_that_is_not_json_is_reported_not_swallowed()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, "<html>captive portal</html>"));

        var e = await Assert.ThrowsAsync<RemoteApiException>(() => NewClient(http).ListCalendarsAsync());

        Assert.Equal("badResponse", e.Reason);
    }

    [Fact]
    public async Task Cancelling_stops_the_call()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, CalendarList));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => NewClient(http).ListCalendarsAsync(cts.Token));
    }
}
