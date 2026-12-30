using System.Net;
using System.Web;
using Rooznama.Services;
using Xunit;

namespace Rooznama.Tests;

public sealed class GoogleAuthTests : IDisposable
{
    static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    static readonly GoogleClientConfig Config = new("cid.apps.googleusercontent.com", "csecret");
    static readonly string[] Scopes = { GoogleScopes.CalendarListReadOnly, GoogleScopes.EventsReadOnly };

    const string TokenAnswer = """{ "access_token": "at-1", "expires_in": 3599, "refresh_token": "rt-1", "scope": "s1 s2", "token_type": "Bearer" }""";

    readonly string _dir = Path.Combine(Path.GetTempPath(), "rooznama-google-" + Guid.NewGuid().ToString("N"));
    readonly List<string> _log = new();

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    // not encryption, only "not the same bytes"; the real protector is tested on Windows below
    sealed class XorProtector : ITokenProtector
    {
        public byte[] Protect(byte[] data) => data.Select(b => (byte)(b ^ 0x5A)).ToArray();
        public byte[] Unprotect(byte[] data) => Protect(data);
    }

    string TokensPath => Path.Combine(_dir, "google-tokens.bin");
    GoogleTokenStore NewStore() => new(TokensPath, new XorProtector(), _log.Add);

    static GoogleTokens Tokens(DateTimeOffset expires, string access = "at", string refresh = "rt") =>
        new() { AccessToken = access, RefreshToken = refresh, ExpiresAt = expires, Scope = "s1 s2" };

    GoogleTokenProvider NewProvider(FakeHttp http, GoogleTokens? stored)
    {
        var store = NewStore();
        if (stored is not null) Assert.True(store.Save(stored));
        return new GoogleTokenProvider(Config, store, new HttpClient(http), () => Now);
    }

    // ---------- client file ----------

    [Fact]
    public void The_json_downloaded_from_the_console_is_read()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, GoogleClientConfig.FileName);
        File.WriteAllText(path, """{ "installed": { "client_id": "cid", "client_secret": "sec", "redirect_uris": [ "http://localhost" ] } }""");

        Assert.Equal(new GoogleClientConfig("cid", "sec"), GoogleClientConfig.Load(path));
    }

    [Fact]
    public void A_flat_json_is_read_too_and_a_missing_file_is_just_null()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, GoogleClientConfig.FileName);
        Assert.Null(GoogleClientConfig.Load(path));

        File.WriteAllText(path, """{ "client_id": "cid", "client_secret": "sec" }""");
        Assert.Equal(new GoogleClientConfig("cid", "sec"), GoogleClientConfig.Load(path));
    }

    [Theory]
    [InlineData("""{ "web": { "client_id": "cid", "client_secret": "sec" } }""")]   // not a Desktop client
    [InlineData("""{ "installed": { "client_id": "cid" } }""")]
    [InlineData("not json at all")]
    public void A_client_file_that_cannot_be_used_is_reported_not_ignored(string content)
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, GoogleClientConfig.FileName);
        File.WriteAllText(path, content);

        Assert.Throws<InvalidDataException>(() => GoogleClientConfig.Load(path));
    }

    // ---------- PKCE and the address ----------

    [Fact]
    public void The_pkce_challenge_matches_the_example_in_the_rfc()
    {
        Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", Pkce.ChallengeFor("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"));
    }

    [Fact]
    public void A_verifier_is_long_enough_url_safe_and_never_repeats()
    {
        var a = Pkce.NewVerifier();
        var b = Pkce.NewVerifier();

        Assert.NotEqual(a, b);
        Assert.InRange(a.Length, 43, 128);
        Assert.All(a, c => Assert.True(char.IsAsciiLetterOrDigit(c) || c is '-' or '_'));
    }

    [Fact]
    public void The_authorization_address_carries_everything_google_needs()
    {
        var uri = GoogleAuthFlow.BuildAuthorizationUri("cid", "http://127.0.0.1:5555/", Scopes, "st", "chal");

        Assert.Equal("accounts.google.com", uri.Host);
        var q = HttpUtility.ParseQueryString(uri.Query);
        Assert.Equal("cid", q["client_id"]);
        Assert.Equal("http://127.0.0.1:5555/", q["redirect_uri"]);
        Assert.Equal("code", q["response_type"]);
        Assert.Equal(GoogleScopes.CalendarListReadOnly + " " + GoogleScopes.EventsReadOnly, q["scope"]);
        Assert.Equal("chal", q["code_challenge"]);
        Assert.Equal("S256", q["code_challenge_method"]);
        Assert.Equal("st", q["state"]);
        Assert.Equal("offline", q["access_type"]);
        Assert.Equal("consent", q["prompt"]);
    }

    // ---------- the sign-in, with a real loopback listener and a browser played by HttpClient ----------

    [Fact]
    public async Task The_browser_answer_becomes_tokens_using_the_verifier_and_the_client_secret()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, TokenAnswer));
        var flow = new GoogleAuthFlow(Config, new HttpClient(http), () => Now);
        Uri? opened = null;
        Task<HttpResponseMessage>? browser = null;

        var tokens = await flow.AuthorizeAsync(Scopes, url =>
        {
            opened = url;
            var q = HttpUtility.ParseQueryString(url.Query);
            // the browser answers after AuthorizeAsync has started listening; it must not be awaited here
            browser = new HttpClient().GetAsync($"{q["redirect_uri"]}?code=the-code&state={Uri.EscapeDataString(q["state"]!)}");
            return Task.CompletedTask;
        });

        Assert.Equal("at-1", tokens.AccessToken);
        Assert.Equal("rt-1", tokens.RefreshToken);
        Assert.Equal(Now.AddSeconds(3599), tokens.ExpiresAt);
        Assert.Equal("s1 s2", tokens.Scope);
        Assert.Equal(HttpStatusCode.OK, (await browser!).StatusCode);

        var asked = HttpUtility.ParseQueryString(opened!.Query);
        var form = HttpUtility.ParseQueryString(Assert.Single(http.Calls).Body);
        Assert.Equal("authorization_code", form["grant_type"]);
        Assert.Equal("the-code", form["code"]);
        Assert.Equal("cid.apps.googleusercontent.com", form["client_id"]);
        Assert.Equal("csecret", form["client_secret"]);
        Assert.Equal(asked["redirect_uri"], form["redirect_uri"]);
        Assert.Equal(asked["code_challenge"], Pkce.ChallengeFor(form["code_verifier"]!));   // Google can check the verifier against the challenge
        Assert.StartsWith("http://127.0.0.1:", asked["redirect_uri"]);
    }

    [Fact]
    public async Task Requests_that_carry_no_answer_are_ignored_while_waiting()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, TokenAnswer));
        var flow = new GoogleAuthFlow(Config, new HttpClient(http), () => Now);
        Task<(HttpStatusCode, HttpStatusCode)>? browser = null;

        await flow.AuthorizeAsync(Scopes, url =>
        {
            var q = HttpUtility.ParseQueryString(url.Query);
            var redirect = q["redirect_uri"];
            browser = Task.Run(async () =>
            {
                using var client = new HttpClient();
                var stray = await client.GetAsync(redirect + "favicon.ico");
                var real = await client.GetAsync($"{redirect}?code=c&state={Uri.EscapeDataString(q["state"]!)}");
                return (stray.StatusCode, real.StatusCode);
            });
            return Task.CompletedTask;
        });

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.OK), await browser!);
    }

    [Fact]
    public async Task An_answer_with_the_wrong_state_is_refused_and_no_code_is_traded()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, TokenAnswer));
        var flow = new GoogleAuthFlow(Config, new HttpClient(http), () => Now);
        Task<HttpResponseMessage>? browser = null;

        var e = await Assert.ThrowsAsync<RemoteAuthException>(() => flow.AuthorizeAsync(Scopes, url =>
        {
            browser = new HttpClient().GetAsync($"{HttpUtility.ParseQueryString(url.Query)["redirect_uri"]}?code=the-code&state=somebody-else");
            return Task.CompletedTask;
        }));

        Assert.False(e.RequiresReconnect);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser!).StatusCode);
        Assert.Empty(http.Calls);
    }

    [Fact]
    public async Task Refusing_access_in_the_browser_is_reported()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, TokenAnswer));
        var flow = new GoogleAuthFlow(Config, new HttpClient(http), () => Now);

        var e = await Assert.ThrowsAsync<RemoteAuthException>(() => flow.AuthorizeAsync(Scopes, url =>
        {
            var q = HttpUtility.ParseQueryString(url.Query);
            _ = new HttpClient().GetAsync($"{q["redirect_uri"]}?error=access_denied&state={Uri.EscapeDataString(q["state"]!)}");
            return Task.CompletedTask;
        }));

        Assert.Contains("not granted", e.Message);
        Assert.Empty(http.Calls);
    }

    [Fact]
    public async Task A_code_that_google_rejects_asks_for_a_new_sign_in()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.BadRequest, """{ "error": "invalid_grant", "error_description": "Bad Request" }"""));
        var flow = new GoogleAuthFlow(Config, new HttpClient(http), () => Now);

        var e = await Assert.ThrowsAsync<RemoteAuthException>(() => flow.AuthorizeAsync(Scopes, url =>
        {
            var q = HttpUtility.ParseQueryString(url.Query);
            _ = new HttpClient().GetAsync($"{q["redirect_uri"]}?code=old&state={Uri.EscapeDataString(q["state"]!)}");
            return Task.CompletedTask;
        }));

        Assert.True(e.RequiresReconnect);
    }

    [Fact]
    public async Task No_refresh_token_in_the_answer_is_an_error_not_a_half_connection()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, """{ "access_token": "at", "expires_in": 3599 }"""));
        var flow = new GoogleAuthFlow(Config, new HttpClient(http), () => Now);

        await Assert.ThrowsAsync<RemoteAuthException>(() => flow.AuthorizeAsync(Scopes, url =>
        {
            var q = HttpUtility.ParseQueryString(url.Query);
            _ = new HttpClient().GetAsync($"{q["redirect_uri"]}?code=c&state={Uri.EscapeDataString(q["state"]!)}");
            return Task.CompletedTask;
        }));
    }

    [Fact]
    public async Task Waiting_too_long_times_out_and_cancelling_cancels()
    {
        var flow = new GoogleAuthFlow(Config, new HttpClient(new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, TokenAnswer))), () => Now);

        await Assert.ThrowsAsync<TimeoutException>(() => flow.AuthorizeAsync(Scopes, _ => Task.CompletedTask, timeout: TimeSpan.FromMilliseconds(200)));

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => flow.AuthorizeAsync(Scopes, _ => Task.CompletedTask, ct: cts.Token));
    }

    // ---------- token file ----------

    [Fact]
    public void Tokens_survive_a_restart_and_are_not_readable_in_the_file()
    {
        var saved = Tokens(Now.AddHours(1), "access-secret", "refresh-secret");
        Assert.True(NewStore().Save(saved));

        var raw = File.ReadAllBytes(TokensPath);
        Assert.DoesNotContain("refresh-secret", System.Text.Encoding.UTF8.GetString(raw));
        Assert.DoesNotContain("access-secret", System.Text.Encoding.UTF8.GetString(raw));

        var back = NewStore().Load()!;
        Assert.Equal("access-secret", back.AccessToken);
        Assert.Equal("refresh-secret", back.RefreshToken);
        Assert.Equal(saved.ExpiresAt, back.ExpiresAt);
        Assert.Equal("s1 s2", back.Scope);
        Assert.False(File.Exists(TokensPath + ".tmp"));
    }

    [Fact]
    public void A_file_that_cannot_be_read_gives_no_tokens_and_is_left_alone()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllBytes(TokensPath, new byte[] { 1, 2, 3, 4 });   // not valid once "decrypted"

        Assert.Null(NewStore().Load());

        Assert.Equal(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes(TokensPath));
        Assert.Contains(_log, l => l.Contains("could not be read"));
    }

    [Fact]
    public void Saving_again_replaces_the_tokens_and_deleting_removes_the_file()
    {
        var store = NewStore();
        store.Save(Tokens(Now, refresh: "rt-old"));
        store.Save(Tokens(Now, refresh: "rt-new"));
        Assert.Equal("rt-new", NewStore().Load()!.RefreshToken);

        store.Delete();

        Assert.False(File.Exists(TokensPath));
        Assert.Null(NewStore().Load());
        store.Delete();   // deleting what is not there is fine
    }

    [Fact]
    public void The_windows_protector_round_trips_and_changes_the_bytes()
    {
        if (!OperatingSystem.IsWindows()) return;   // DPAPI only exists there
        var protector = new DpapiTokenProtector();
        var data = System.Text.Encoding.UTF8.GetBytes("refresh-secret");

        var protectedBytes = protector.Protect(data);

        Assert.NotEqual(data, protectedBytes);
        Assert.Equal(data, protector.Unprotect(protectedBytes));
    }

    // ---------- access tokens ----------

    [Fact]
    public async Task A_token_that_is_still_good_is_used_without_asking_google()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, "{}"));
        var provider = NewProvider(http, Tokens(Now.AddHours(1)));

        Assert.Equal("at", await provider.GetAccessTokenAsync());
        Assert.True(provider.IsConnected);
        Assert.Empty(http.Calls);
    }

    [Theory]
    [InlineData(-60)]   // already expired
    [InlineData(30)]    // about to expire: inside the safety margin
    public async Task An_old_token_is_refreshed_and_the_refresh_token_is_kept(int expiresInSeconds)
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, """{ "access_token": "at-2", "expires_in": 3599, "token_type": "Bearer" }"""));
        var provider = NewProvider(http, Tokens(Now.AddSeconds(expiresInSeconds)));

        Assert.Equal("at-2", await provider.GetAccessTokenAsync());

        var form = HttpUtility.ParseQueryString(Assert.Single(http.Calls).Body);
        Assert.Equal("refresh_token", form["grant_type"]);
        Assert.Equal("rt", form["refresh_token"]);
        Assert.Equal("cid.apps.googleusercontent.com", form["client_id"]);
        Assert.Equal("csecret", form["client_secret"]);
        var stored = NewStore().Load()!;
        Assert.Equal("at-2", stored.AccessToken);
        Assert.Equal("rt", stored.RefreshToken);
        Assert.Equal(Now.AddSeconds(3599), stored.ExpiresAt);
        Assert.Equal("s1 s2", stored.Scope);
    }

    [Fact]
    public async Task A_forced_refresh_ignores_the_expiry_time()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, """{ "access_token": "at-2", "expires_in": 3599 }"""));
        var provider = NewProvider(http, Tokens(Now.AddHours(1)));

        Assert.Equal("at-2", await provider.GetAccessTokenAsync(forceRefresh: true));
        Assert.Single(http.Calls);
    }

    [Fact]
    public async Task Revoked_access_is_reported_and_the_stored_tokens_are_not_touched()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.BadRequest, """{ "error": "invalid_grant" }"""));
        var provider = NewProvider(http, Tokens(Now.AddSeconds(-1)));

        var e = await Assert.ThrowsAsync<RemoteAuthException>(() => provider.GetAccessTokenAsync());

        Assert.True(e.RequiresReconnect);
        Assert.Equal("rt", NewStore().Load()!.RefreshToken);
    }

    [Fact]
    public async Task Without_a_sign_in_there_is_no_token()
    {
        var provider = NewProvider(new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, "{}")), stored: null);

        Assert.False(provider.IsConnected);
        var e = await Assert.ThrowsAsync<RemoteAuthException>(() => provider.GetAccessTokenAsync());
        Assert.True(e.RequiresReconnect);
    }

    [Fact]
    public async Task Callers_at_the_same_time_share_one_refresh()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, """{ "access_token": "at-2", "expires_in": 3599 }""")) { Latency = TimeSpan.FromMilliseconds(80) };
        var provider = NewProvider(http, Tokens(Now.AddSeconds(-1)));

        var all = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => provider.GetAccessTokenAsync()));

        Assert.All(all, t => Assert.Equal("at-2", t));
        Assert.Single(http.Calls);
    }

    [Fact]
    public async Task A_finished_sign_in_is_adopted_and_used()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, "{}"));
        var provider = NewProvider(http, stored: null);

        Assert.True(provider.Adopt(Tokens(Now.AddHours(1), "at-new", "rt-new")));

        Assert.True(provider.IsConnected);
        Assert.Equal("at-new", await provider.GetAccessTokenAsync());
        Assert.Equal("rt-new", NewStore().Load()!.RefreshToken);
    }

    [Fact]
    public async Task Disconnecting_revokes_at_google_and_deletes_the_tokens()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, "{}"));
        var provider = NewProvider(http, Tokens(Now.AddHours(1)));

        await provider.DisconnectAsync();

        var call = Assert.Single(http.Calls);
        Assert.Equal("https://oauth2.googleapis.com/revoke", call.Uri.GetLeftPart(UriPartial.Path));
        Assert.Equal("rt", HttpUtility.ParseQueryString(call.Body)["token"]);
        Assert.False(File.Exists(TokensPath));
        Assert.False(provider.IsConnected);
    }

    [Fact]
    public async Task Disconnecting_while_offline_still_forgets_the_tokens()
    {
        var http = new FakeHttp(_ => throw new HttpRequestException("offline"));
        var provider = NewProvider(http, Tokens(Now.AddHours(1)));

        await provider.DisconnectAsync();

        Assert.False(File.Exists(TokensPath));
        Assert.False(provider.IsConnected);
    }
}
