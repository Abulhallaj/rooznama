using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rooznama.Services;

// Google Calendar API v3 over plain HTTP: the few calls Rooznama needs, with paging, token refresh on 401 and retry of the
// answers that mean "try again later". Writing (insert / patch / delete) comes with the sync engine, not here.

internal sealed class GoogleCalendarListPage
{
    [JsonPropertyName("items")] public List<RemoteCalendarInfo>? Items { get; set; }
    [JsonPropertyName("nextPageToken")] public string? NextPageToken { get; set; }
}

internal sealed class GoogleEventsPage
{
    [JsonPropertyName("items")] public List<RemoteEvent>? Items { get; set; }
    [JsonPropertyName("nextPageToken")] public string? NextPageToken { get; set; }
    [JsonPropertyName("defaultReminders")] public List<RemoteReminder>? DefaultReminders { get; set; }
    [JsonPropertyName("timeZone")] public string? TimeZone { get; set; }
}

public sealed class GoogleCalendarClient : IRemoteCalendar
{
    const string BaseUrl = "https://www.googleapis.com/calendar/v3/";
    const int PageSize = 250;
    const int MaxPages = 200;                                   // 50,000 events: a guard against a runaway loop, not a limit a calendar reaches
    static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(2); // however long the server asks to wait, one call never sleeps longer

    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    readonly HttpClient _http;
    readonly Func<bool, CancellationToken, Task<string>> _accessToken;
    readonly Func<TimeSpan, CancellationToken, Task> _delay;
    readonly int _maxAttempts;
    readonly Action<string>? _log;

    /// <param name="accessToken">Gives a valid access token; its flag asks for a freshly refreshed one (after a 401).</param>
    /// <param name="delay">How to wait between retries; replaced in tests.</param>
    /// <param name="maxAttempts">Tries per request for the answers worth retrying (429, 5xx, rate-limit 403).</param>
    public GoogleCalendarClient(HttpClient http, Func<bool, CancellationToken, Task<string>> accessToken,
                                Func<TimeSpan, CancellationToken, Task>? delay = null, int maxAttempts = 4, Action<string>? log = null)
    {
        _http = http;
        _accessToken = accessToken;
        _delay = delay ?? ((t, ct) => Task.Delay(t, ct));
        _maxAttempts = Math.Max(1, maxAttempts);
        _log = log;
    }

    public async Task<IReadOnlyList<RemoteCalendarInfo>> ListCalendarsAsync(CancellationToken ct = default)
    {
        var all = new List<RemoteCalendarInfo>();
        string url = BaseUrl + "users/me/calendarList?maxResults=" + PageSize;
        string? pageToken = null;
        for (int n = 0; n < MaxPages; n++)
        {
            var page = await GetAsync<GoogleCalendarListPage>(pageToken is null ? url : url + "&pageToken=" + Uri.EscapeDataString(pageToken), ct).ConfigureAwait(false);
            if (page.Items is not null) all.AddRange(page.Items);
            pageToken = page.NextPageToken;
            if (string.IsNullOrEmpty(pageToken)) return all;
        }
        throw TooManyPages();
    }

    public async Task<RemoteEventList> ListEventsAsync(string calendarId, RemoteEventQuery query, CancellationToken ct = default)
    {
        string url = $"{BaseUrl}calendars/{Uri.EscapeDataString(calendarId)}/events?singleEvents=true&maxResults={PageSize}";
        if (query.TimeMin is { } min) url += "&timeMin=" + Stamp(min);
        if (query.TimeMax is { } max) url += "&timeMax=" + Stamp(max);
        if (query.UpdatedMin is { } updated) url += "&updatedMin=" + Stamp(updated);
        if (query.ShowDeleted) url += "&showDeleted=true";

        var list = new RemoteEventList();
        string? pageToken = null;
        for (int n = 0; n < MaxPages; n++)
        {
            var page = await GetAsync<GoogleEventsPage>(pageToken is null ? url : url + "&pageToken=" + Uri.EscapeDataString(pageToken), ct).ConfigureAwait(false);
            if (n == 0)
            {
                list.TimeZone = page.TimeZone;
                list.DefaultReminders = page.DefaultReminders ?? new List<RemoteReminder>();
            }
            if (page.Items is not null) list.Items.AddRange(page.Items);
            pageToken = page.NextPageToken;
            if (string.IsNullOrEmpty(pageToken)) return list;
        }
        throw TooManyPages();
    }

    static string Stamp(DateTimeOffset t) =>
        Uri.EscapeDataString(t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));

    static RemoteApiException TooManyPages() =>
        new(HttpStatusCode.OK, "tooManyPages", "Google Calendar kept sending pages; stopped instead of storing a partial answer");

    async Task<T> GetAsync<T>(string url, CancellationToken ct) where T : class
    {
        var body = await SendAsync(url, ct).ConfigureAwait(false);
        try
        {
            return JsonSerializer.Deserialize<T>(body, Json)
                   ?? throw new RemoteApiException(HttpStatusCode.OK, "emptyResponse", "Google Calendar sent an empty answer");
        }
        catch (JsonException e)
        {
            throw new RemoteApiException(HttpStatusCode.OK, "badResponse", "Google Calendar sent an answer that could not be read: " + e.Message);
        }
    }

    // GET with the bearer token. 401: one fresh token, then give up. 429, 5xx and the rate-limit flavour of 403: wait (Retry-After,
    // else 1 s, 2 s, 4 s ...) and try again up to the attempt limit. Everything else is final. Network failures and cancellation
    // pass through unchanged for the caller (the sync engine) to deal with.
    async Task<string> SendAsync(string url, CancellationToken ct)
    {
        bool forceToken = false, retriedAfter401 = false;
        int attempt = 1;
        while (true)
        {
            var token = await _accessToken(forceToken, ct).ConfigureAwait(false);
            forceToken = false;

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (response.IsSuccessStatusCode) return body;

            var status = response.StatusCode;
            if (status == HttpStatusCode.Unauthorized)
            {
                if (retriedAfter401) throw new RemoteAuthException("Google rejected the access token again after refreshing it", requiresReconnect: true);
                retriedAfter401 = true;
                forceToken = true;
                continue;
            }

            var reason = ErrorReason(body);
            var asked = RetryAfter(response);
            bool worthRetrying = status == (HttpStatusCode)429
                                 || (int)status >= 500
                                 || (status == HttpStatusCode.Forbidden && (reason == "rateLimitExceeded" || reason == "userRateLimitExceeded"));
            if (worthRetrying && attempt < _maxAttempts)
            {
                var wait = asked ?? TimeSpan.FromSeconds(Math.Pow(2, attempt - 1));
                if (wait > MaxWait) wait = MaxWait;
                _log?.Invoke($"google: {(int)status} {reason}, attempt {attempt} of {_maxAttempts}, waiting {wait.TotalSeconds:0.#} s");
                await _delay(wait, ct).ConfigureAwait(false);
                attempt++;
                continue;
            }
            throw new RemoteApiException(status, reason, $"Google Calendar answered {(int)status}" + (reason is null ? "" : $" ({reason})"), asked);
        }
    }

    static TimeSpan? RetryAfter(HttpResponseMessage r)
    {
        var h = r.Headers.RetryAfter;
        if (h is null) return null;
        if (h.Delta is { } delta) return delta;
        if (h.Date is { } date)
        {
            var wait = date - DateTimeOffset.UtcNow;
            return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
        }
        return null;
    }

    // {"error":{"code":403,"errors":[{"reason":"rateLimitExceeded"}]}}  or an OAuth-style {"error":"invalid_grant"}
    static string? ErrorReason(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("error", out var error)) return null;
            if (error.ValueKind == JsonValueKind.String) return error.GetString();
            if (error.ValueKind == JsonValueKind.Object
                && error.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0
                && errors[0].ValueKind == JsonValueKind.Object && errors[0].TryGetProperty("reason", out var reason) && reason.ValueKind == JsonValueKind.String)
                return reason.GetString();
        }
        catch (JsonException) { }
        return null;
    }
}
