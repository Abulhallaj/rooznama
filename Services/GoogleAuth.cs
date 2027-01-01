using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Web;

namespace Rooznama.Services;

// Google sign-in for a desktop app (RFC 8252): the user's own browser, PKCE and a loopback redirect on 127.0.0.1. The client
// secret Google issues for a "Desktop app" is not confidential (Google says so), but it is still kept out of the repository: it
// is read from google-client.json, the file downloaded from the Cloud console.

public static class GoogleScopes
{
    public const string CalendarListReadOnly = "https://www.googleapis.com/auth/calendar.calendarlist.readonly";
    public const string EventsReadOnly = "https://www.googleapis.com/auth/calendar.events.readonly";
    public const string Events = "https://www.googleapis.com/auth/calendar.events";
}

public sealed record GoogleClientConfig(string ClientId, string ClientSecret)
{
    public const string FileName = "google-client.json";

    /// <summary>Reads the JSON downloaded from the Cloud console ("installed" object) or a flat {client_id, client_secret}. Null when the file does not exist; InvalidDataException when it is not usable.</summary>
    public static GoogleClientConfig? Load(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { AllowTrailingCommas = true });
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("installed", out var installed)) root = installed;
            var id = Text(root, "client_id");
            var secret = Text(root, "client_secret");
            if (id is null || secret is null)
                throw new InvalidDataException($"{path} has no client_id / client_secret; download the JSON of an OAuth client of type \"Desktop app\"");
            return new GoogleClientConfig(id, secret);
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"{path} is not valid JSON: {e.Message}", e);
        }
    }

    static string? Text(JsonElement o, string name) =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())
            ? v.GetString() : null;
}

public sealed class GoogleTokens
{
    [JsonPropertyName("accessToken")] public string AccessToken { get; set; } = "";
    [JsonPropertyName("refreshToken")] public string RefreshToken { get; set; } = "";
    [JsonPropertyName("expiresAt")] public DateTimeOffset ExpiresAt { get; set; }
    /// <summary>The scopes the user agreed to, space separated.</summary>
    [JsonPropertyName("scope")] public string Scope { get; set; } = "";
}

/// <summary>PKCE (RFC 7636), method S256.</summary>
public static class Pkce
{
    /// <summary>43 URL-safe characters (the RFC allows 43 to 128).</summary>
    public static string NewVerifier() => Base64Url(RandomNumberGenerator.GetBytes(32));

    public static string ChallengeFor(string verifier) => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

internal sealed class GoogleTokenResponse
{
    [JsonPropertyName("access_token")] public string? AccessToken { get; set; }
    [JsonPropertyName("refresh_token")] public string? RefreshToken { get; set; }
    [JsonPropertyName("expires_in")] public int ExpiresIn { get; set; }
    [JsonPropertyName("scope")] public string? Scope { get; set; }
    [JsonPropertyName("error")] public string? Error { get; set; }
    [JsonPropertyName("error_description")] public string? ErrorDescription { get; set; }
}

internal static class GoogleOAuth
{
    public const string AuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
    public const string TokenEndpoint = "https://oauth2.googleapis.com/token";
    public const string RevokeEndpoint = "https://oauth2.googleapis.com/revoke";

    // invalid_grant (revoked, expired, already used) means only a new sign-in helps; other refusals (a wrong client secret, say) are
    // not the user's to fix by signing in again. Network failures pass through as HttpRequestException.
    public static async Task<GoogleTokenResponse> PostFormAsync(HttpClient http, string url, Dictionary<string, string> form, CancellationToken ct)
    {
        using var content = new FormUrlEncodedContent(form);
        using var response = await http.PostAsync(url, content, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        GoogleTokenResponse? answer = null;
        try { answer = JsonSerializer.Deserialize<GoogleTokenResponse>(body); }
        catch (JsonException) { }

        if (response.IsSuccessStatusCode && answer?.AccessToken is { Length: > 0 }) return answer!;
        if (answer?.Error == "invalid_grant")
            throw new RemoteAuthException("Google no longer accepts this sign-in (revoked, expired or already used)", requiresReconnect: true);
        if (!string.IsNullOrEmpty(answer?.Error))
            throw new RemoteAuthException($"Google refused the request: {answer!.Error}" + (string.IsNullOrEmpty(answer.ErrorDescription) ? "" : $" ({answer.ErrorDescription})"), requiresReconnect: false);
        throw new RemoteApiException(response.StatusCode, null, $"The Google token service answered {(int)response.StatusCode}");
    }
}

/// <summary>The sign-in itself: opens the browser, waits for Google to call back on a loopback port, trades the code for tokens.</summary>
public sealed class GoogleAuthFlow
{
    readonly GoogleClientConfig _config;
    readonly HttpClient _http;
    readonly Func<DateTimeOffset> _now;

    public GoogleAuthFlow(GoogleClientConfig config, HttpClient http, Func<DateTimeOffset>? now = null)
    {
        _config = config;
        _http = http;
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// prompt=consent makes Google return a refresh token every time (without it a second sign-in of the same user gets none).
    /// </summary>
    public static Uri BuildAuthorizationUri(string clientId, string redirectUri, IEnumerable<string> scopes, string state, string codeChallenge)
    {
        var query = new (string Name, string Value)[]
        {
            ("client_id", clientId),
            ("redirect_uri", redirectUri),
            ("response_type", "code"),
            ("scope", string.Join(' ', scopes)),
            ("code_challenge", codeChallenge),
            ("code_challenge_method", "S256"),
            ("state", state),
            ("access_type", "offline"),
            ("prompt", "consent"),
        };
        return new Uri(GoogleOAuth.AuthorizationEndpoint + "?" + string.Join("&", query.Select(p => p.Name + "=" + Uri.EscapeDataString(p.Value))));
    }

    /// <param name="openBrowser">Opens the address in the user's browser. It must return once the browser is started (not wait for the sign-in).</param>
    /// <param name="timeout">How long to wait for the user; five minutes when not given. Running out throws TimeoutException; cancelling <paramref name="ct"/> throws OperationCanceledException.</param>
    public async Task<GoogleTokens> AuthorizeAsync(IEnumerable<string> scopes, Func<Uri, Task> openBrowser, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var scopeList = scopes.ToList();
        string verifier = Pkce.NewVerifier();
        string state = Pkce.NewVerifier();
        string redirect = $"http://127.0.0.1:{FreePort()}/";

        var listener = new HttpListener();
        listener.Prefixes.Add(redirect);
        listener.Start();

        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(ct);
        waiting.CancelAfter(timeout ?? TimeSpan.FromMinutes(5));
        string code;
        try
        {
            await openBrowser(BuildAuthorizationUri(_config.ClientId, redirect, scopeList, state, Pkce.ChallengeFor(verifier))).ConfigureAwait(false);
            code = await WaitForCodeAsync(listener, state, waiting.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("The Google sign-in was not completed in time");
        }
        finally
        {
            listener.Close();
        }

        var r = await GoogleOAuth.PostFormAsync(_http, GoogleOAuth.TokenEndpoint, new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["code_verifier"] = verifier,
            ["redirect_uri"] = redirect,
            ["client_id"] = _config.ClientId,
            ["client_secret"] = _config.ClientSecret,
        }, ct).ConfigureAwait(false);
        if (string.IsNullOrEmpty(r.RefreshToken))
            throw new RemoteAuthException("Google did not return a refresh token; sign in again", requiresReconnect: true);
        return new GoogleTokens
        {
            AccessToken = r.AccessToken!,
            RefreshToken = r.RefreshToken,
            ExpiresAt = _now().AddSeconds(r.ExpiresIn > 0 ? r.ExpiresIn : 3600),
            Scope = r.Scope ?? string.Join(' ', scopeList),
        };
    }

    static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        try { return ((IPEndPoint)probe.LocalEndpoint).Port; }
        finally { probe.Stop(); }
    }

    // Waits for the request that carries the answer; anything else (a favicon, a probe) gets a 404 and is ignored. The state value
    // ties the answer to this sign-in: a different one means the request did not come from the flow that was started.
    static async Task<string> WaitForCodeAsync(HttpListener listener, string state, CancellationToken ct)
    {
        while (true)
        {
            var context = await GetContextAsync(listener, ct).ConfigureAwait(false);
            var query = HttpUtility.ParseQueryString(context.Request.Url?.Query ?? "");
            string? code = query["code"], error = query["error"];
            if (code is null && error is null)
            {
                Respond(context, 404, "<!doctype html><meta charset=\"utf-8\"><title>Rooznama</title>");
                continue;
            }
            if (query["state"] != state)
            {
                Respond(context, 400, Page(false));
                throw new RemoteAuthException("The sign-in answer did not belong to this request", requiresReconnect: false);
            }
            if (error is not null)
            {
                Respond(context, 400, Page(false));
                throw new RemoteAuthException(error == "access_denied" ? "Access to the calendar was not granted" : $"Google sign-in failed: {error}", requiresReconnect: false);
            }
            Respond(context, 200, Page(true));
            return code!;
        }
    }

    // HttpListener.GetContextAsync cannot be cancelled by itself; closing the listener makes it throw.
    static async Task<HttpListenerContext> GetContextAsync(HttpListener listener, CancellationToken ct)
    {
        using var registration = ct.Register(listener.Close);
        try { return await listener.GetContextAsync().ConfigureAwait(false); }
        catch (Exception) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
    }

    static string Page(bool ok) =>
        "<!doctype html><html><head><meta charset=\"utf-8\"><title>Rooznama</title></head>" +
        "<body style=\"font-family:sans-serif;text-align:center;margin-top:20vh\"><h2>Rooznama \u0631\u0648\u0632\u0646\u0645\u0627</h2>" +
        (ok ? "<p>\u0648\u0631\u0648\u062F \u0627\u0646\u062C\u0627\u0645 \u0634\u062F\u061B \u0645\u06CC\u200C\u062A\u0648\u0627\u0646\u06CC\u062F \u0627\u06CC\u0646 \u067E\u0646\u062C\u0631\u0647 \u0631\u0627 \u0628\u0628\u0646\u062F\u06CC\u062F.<br>Signed in. You can close this window.</p>"
            : "<p>\u0648\u0631\u0648\u062F \u0627\u0646\u062C\u0627\u0645 \u0646\u0634\u062F.<br>Sign-in did not complete.</p>") +
        "</body></html>";

    static void Respond(HttpListenerContext context, int status, string html)
    {
        try
        {
            var bytes = Encoding.UTF8.GetBytes(html);
            context.Response.StatusCode = status;
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.ContentLength64 = bytes.Length;
            context.Response.OutputStream.Write(bytes, 0, bytes.Length);
            context.Response.Close();
        }
        catch (HttpListenerException) { }   // the browser went away; nothing to tell it
    }
}

/// <summary>Hands out a valid access token, refreshing it when it is about to expire; one refresh at a time.</summary>
public sealed class GoogleTokenProvider
{
    static readonly TimeSpan Margin = TimeSpan.FromMinutes(1);

    readonly GoogleClientConfig _config;
    readonly GoogleTokenStore _store;
    readonly HttpClient _http;
    readonly Func<DateTimeOffset> _now;
    readonly SemaphoreSlim _gate = new(1, 1);   // held during a refresh, which is a network call
    readonly object _state = new();             // guards _current and _loaded; never held for long, so the UI thread can ask IsConnected at any time
    GoogleTokens? _current;
    bool _loaded;

    public GoogleTokenProvider(GoogleClientConfig config, GoogleTokenStore store, HttpClient http, Func<DateTimeOffset>? now = null)
    {
        _config = config;
        _store = store;
        _http = http;
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    public bool IsConnected => Current() is not null;

    /// <summary>Keeps the tokens of a finished sign-in. False when they could not be written to disk (they work until the app closes).</summary>
    public bool Adopt(GoogleTokens tokens)
    {
        lock (_state)
        {
            _current = tokens;
            _loaded = true;
        }
        return _store.Save(tokens);
    }

    /// <param name="forceRefresh">Ignore the expiry time and ask Google for a new token (after it answered 401).</param>
    /// <exception cref="RemoteAuthException">Not signed in, or Google no longer accepts the sign-in (RequiresReconnect).</exception>
    public async Task<string> GetAccessTokenAsync(bool forceRefresh = false, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var tokens = Current() ?? throw new RemoteAuthException("Not signed in to Google", requiresReconnect: true);
            if (!forceRefresh && tokens.ExpiresAt - _now() > Margin) return tokens.AccessToken;

            var r = await GoogleOAuth.PostFormAsync(_http, GoogleOAuth.TokenEndpoint, new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = tokens.RefreshToken,
                ["client_id"] = _config.ClientId,
                ["client_secret"] = _config.ClientSecret,
            }, ct).ConfigureAwait(false);

            var next = new GoogleTokens
            {
                AccessToken = r.AccessToken!,
                RefreshToken = string.IsNullOrEmpty(r.RefreshToken) ? tokens.RefreshToken : r.RefreshToken,   // Google normally keeps the old one
                ExpiresAt = _now().AddSeconds(r.ExpiresIn > 0 ? r.ExpiresIn : 3600),
                Scope = string.IsNullOrEmpty(r.Scope) ? tokens.Scope : r.Scope,
            };
            lock (_state) _current = next;
            _store.Save(next);   // a failed write only means another refresh after a restart
            return next.AccessToken;
        }
        finally { _gate.Release(); }
    }

    /// <summary>Tells Google to forget the sign-in (best effort, it may be offline) and deletes the stored tokens either way.</summary>
    public async Task DisconnectAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var tokens = Current();
            if (tokens is not null)
            {
                try
                {
                    using var content = new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = tokens.RefreshToken });
                    using var _ = await _http.PostAsync(GoogleOAuth.RevokeEndpoint, content, ct).ConfigureAwait(false);
                }
                catch (HttpRequestException) { }
            }
            _store.Delete();
            lock (_state)
            {
                _current = null;
                _loaded = true;
            }
        }
        finally { _gate.Release(); }
    }

    GoogleTokens? Current()
    {
        lock (_state)
        {
            if (!_loaded)
            {
                _current = _store.Load();
                _loaded = true;
            }
            return _current;
        }
    }
}
