using System.Diagnostics;
using Microsoft.UI.Dispatching;

namespace Rooznama.Services;

public enum GoogleSyncState
{
    /// <summary>The experimental switch is off.</summary>
    Disabled,
    /// <summary>google-client.json is missing or unusable (see <see cref="GoogleSyncService.ClientProblem"/>).</summary>
    NoClientFile,
    NotConnected,
    Connecting,
    Idle,
    Syncing,
    /// <summary>Google no longer accepts the sign-in; polling stops until the user signs in again.</summary>
    AuthRequired,
    Offline,
    Error,
}

/// <summary>
/// Runs the Google sync for the app: signs in and out, remembers the chosen calendars, and syncs on start, then every five minutes
/// (longer after failures, see <see cref="SyncBackoff"/>) and when asked. A computer that slept through the wait syncs as soon as it
/// wakes, because the timer is overdue then. The pieces it uses (client, sign-in, cache, sync) are tested on their own; this class only
/// joins them to the settings and the UI thread.
/// </summary>
public static class GoogleSyncService
{
    // read only for now; writing back to Google will ask for a wider scope
    static readonly string[] Scopes = { GoogleScopes.CalendarListReadOnly, GoogleScopes.EventsReadOnly };
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
    static readonly SyncBackoff Backoff = new();

    static DispatcherQueue? _ui;
    static DispatcherQueueTimer? _timer;
    static GoogleClientConfig? _config;
    static GoogleTokenStore? _store;
    static GoogleTokenProvider? _tokens;
    static GoogleCalendarClient? _client;
    static GoogleCalendarSync? _sync;
    static CancellationTokenSource? _syncCts;
    static CancellationTokenSource? _connectCts;
    static bool _running;
    static bool _again;          // the calendars to sync changed while a sync was running: run once more
    static bool _authRequired;

    const string TokensFile = "google-tokens.bin";

    /// <summary>Raised on the UI thread whenever the state, the error or the list of calendars changed.</summary>
    public static event Action? StatusChanged;

    public static GoogleSyncState State { get; private set; } = GoogleSyncState.Disabled;
    public static string? LastError { get; private set; }
    /// <summary>What is wrong with google-client.json, when it exists but cannot be used.</summary>
    public static string? ClientProblem { get; private set; }
    /// <summary>The calendars of the account as of the last time they were asked for.</summary>
    public static IReadOnlyList<RemoteCalendarInfo> Calendars { get; private set; } = Array.Empty<RemoteCalendarInfo>();
    /// <summary>The folder where google-client.json is expected (the app also looks next to the exe).</summary>
    public static string ClientFolder => AppPaths.DataDir;
    public static DateTime? LastSuccessLocal => App.Settings.GoogleLastSyncUtc == default ? null : App.Settings.GoogleLastSyncUtc.ToLocalTime();

    /// <summary>Called once at start (not in safe mode).</summary>
    public static void Start()
    {
        _ui = DispatcherQueue.GetForCurrentThread();
        var timer = _timer = _ui.CreateTimer();
        timer.IsRepeating = false;
        timer.Tick += (_, _) => _ = RunAsync(false);
        SetState(Base());
        if (State == GoogleSyncState.Idle) Schedule(TimeSpan.FromSeconds(20));   // not at once: the start has enough to do
    }

    /// <summary>The experimental switch (or another setting) changed.</summary>
    public static void SettingsChanged()
    {
        if (!App.Settings.GoogleEnabled)
        {
            _syncCts?.Cancel();
            Schedule(null);
        }
        var state = Base();
        SetState(state);
        if (state == GoogleSyncState.Idle)
        {
            Backoff.Reset();
            Schedule(TimeSpan.FromSeconds(1));
        }
    }

    public static void SyncNow()
    {
        Backoff.Reset();
        _ = RunAsync(false);
    }

    /// <summary>Saves the calendars to show and syncs them (a newly chosen calendar is downloaded in full, an unchosen one leaves the cache).</summary>
    public static void SetSelected(IEnumerable<string> calendarIds)
    {
        App.Settings.GoogleCalendarIds = calendarIds.Distinct().ToList();
        App.Settings.Save();
        Backoff.Reset();
        if (_running) _again = true;
        else _ = RunAsync(false);
    }

    /// <summary>Asks Google for the calendar list when there is none yet (Settings opened right after a restart, before the first sync finished).</summary>
    public static async Task EnsureCalendarsAsync()
    {
        if (_client is null || _running || Base() != GoogleSyncState.Idle || Calendars.Count > 0) return;
        try
        {
            Calendars = await _client.ListCalendarsAsync().ConfigureAwait(false);
            RaiseChanged();
        }
        catch (Exception e) when (e is RemoteException or HttpRequestException or OperationCanceledException)
        {
            Log.Write("google: calendar list not refreshed: " + e.Message);
        }
    }

    public static async Task ConnectAsync()
    {
        if (State is GoogleSyncState.Connecting or GoogleSyncState.Syncing) return;
        if (!App.Settings.GoogleEnabled || !EnsureReady()) { SetState(Base()); return; }

        var cts = _connectCts = new CancellationTokenSource();
        SetState(GoogleSyncState.Connecting);
        try
        {
            var tokens = await new GoogleAuthFlow(_config!, Http).AuthorizeAsync(Scopes, OpenBrowser, ct: cts.Token);
            if (!_tokens!.Adopt(tokens)) Log.Write("google: the tokens could not be stored; the sign-in lasts until the app closes");
            _authRequired = false;
            Backoff.Reset();

            var calendars = await _client!.ListCalendarsAsync(cts.Token);
            Calendars = calendars;
            var primary = calendars.FirstOrDefault(c => c.Primary) ?? calendars.FirstOrDefault();
            App.Settings.GoogleAccount = primary?.Id ?? "";
            if (App.Settings.GoogleCalendarIds.Count == 0 && primary is not null) App.Settings.GoogleCalendarIds = new List<string> { primary.Id };
            App.Settings.Save();

            SetState(Base());
            _ = RunAsync(true);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            SetState(Base());   // the user cancelled
        }
        catch (TimeoutException)
        {
            SetState(Base(), Loc.T("g.err.timeout"));
        }
        catch (Exception e) when (e is RemoteException or HttpRequestException or OperationCanceledException)
        {
            Log.Write("google: sign-in failed: " + e.Message);
            SetState(Base(), e is HttpRequestException or OperationCanceledException ? Loc.T("g.st.offline") : e.Message);
        }
        finally
        {
            _connectCts = null;
            cts.Dispose();
        }
    }

    public static void CancelConnect() => _connectCts?.Cancel();

    /// <summary>Signs out at Google, forgets the tokens and the cached events. Personal events are never touched.</summary>
    public static async Task DisconnectAsync()
    {
        Schedule(null);
        _syncCts?.Cancel();
        for (int i = 0; i < 30 && _running; i++) await Task.Delay(100);   // let a cancelled sync finish, so it cannot write into the cache we are about to clear
        try
        {
            if (EnsureReady()) await _tokens!.DisconnectAsync();
            else new GoogleTokenStore(Path.Combine(AppPaths.DataDir, TokensFile), new DpapiTokenProtector()).Delete();   // no client file, but a token file may still be there
        }
        catch (Exception e) when (e is RemoteException or HttpRequestException or OperationCanceledException)
        {
            Log.Write("google: sign-out: " + e.Message);
        }
        App.GoogleEvents.Clear();
        App.Settings.GoogleAccount = "";
        App.Settings.GoogleCalendarIds = new List<string>();
        App.Settings.GoogleLastSyncUtc = default;
        App.Settings.Save();
        Calendars = Array.Empty<RemoteCalendarInfo>();
        _authRequired = false;
        Backoff.Reset();
        SetState(Base());
    }

    // ---------- the sync run ----------

    static async Task RunAsync(bool force)
    {
        if (_running || Base() != GoogleSyncState.Idle) return;
        _running = true;
        var cts = _syncCts = new CancellationTokenSource();
        SetState(GoogleSyncState.Syncing);
        TimeSpan? next = null;
        try
        {
            do
            {
                _again = false;
                var calendars = await _client!.ListCalendarsAsync(cts.Token).ConfigureAwait(false);
                Calendars = calendars;
                var chosen = App.Settings.GoogleCalendarIds.ToHashSet();
                var selected = calendars.Where(c => chosen.Contains(c.Id)).Select(GoogleCalendarSelection.From).ToList();

                var report = await _sync!.SyncAsync(selected, force, cts.Token).ConfigureAwait(false);
                force = false;
                if (report.Calendars.FirstOrDefault(c => !c.Ok) is { } failed)
                {
                    bool offline = failed.Error == GoogleCalendarSync.NoConnectionError;
                    SetState(offline ? GoogleSyncState.Offline : GoogleSyncState.Error, failed.Error);
                    next = Backoff.OnFailure();
                    break;
                }
                App.Settings.GoogleLastSyncUtc = DateTime.UtcNow;
                App.Settings.Save();
                SetState(GoogleSyncState.Idle);
                next = Backoff.OnSuccess();
            } while (_again);
        }
        catch (RemoteAuthException e) when (e.RequiresReconnect)
        {
            _authRequired = true;   // no next run: waiting does not help, only signing in again does
            Log.Write("google: sign-in no longer valid: " + e.Message);
            SetState(GoogleSyncState.AuthRequired, e.Message);
        }
        catch (RemoteAuthException e)
        {
            Log.Write("google: refused: " + e.Message);
            SetState(GoogleSyncState.Error, e.Message);
            next = Backoff.OnFailure();
        }
        catch (RemoteApiException e)
        {
            Log.Write("google: " + e.Message);
            SetState(GoogleSyncState.Error, e.Message);
            next = Backoff.OnFailure(e.RetryAfter);
        }
        catch (Exception e) when (e is HttpRequestException || (e is OperationCanceledException && !cts.IsCancellationRequested))
        {
            Log.Write("google: no connection: " + e.Message);   // includes the HttpClient timeout
            SetState(GoogleSyncState.Offline, GoogleCalendarSync.NoConnectionError);
            next = Backoff.OnFailure();
        }
        catch (OperationCanceledException)
        {
            // cancelled by us (switched off or disconnected): whoever cancelled has set the state
        }
        catch (Exception e)
        {
            Log.Write("google: sync failed: " + e);   // whatever else happens must not take the app down
            SetState(GoogleSyncState.Error, e.Message);
            next = Backoff.OnFailure();
        }
        finally
        {
            _running = false;
            _syncCts = null;
            cts.Dispose();
            if (next is { } wait && App.Settings.GoogleEnabled) Schedule(wait);
        }
    }

    // ---------- pieces ----------

    // what the state would be with nothing going on right now
    static GoogleSyncState Base() =>
        !App.Settings.GoogleEnabled ? GoogleSyncState.Disabled
        : !EnsureReady() ? GoogleSyncState.NoClientFile
        : !_tokens!.IsConnected ? GoogleSyncState.NotConnected
        : _authRequired ? GoogleSyncState.AuthRequired
        : GoogleSyncState.Idle;

    // builds the Google objects once google-client.json has been found and read
    static bool EnsureReady()
    {
        if (_sync is not null) return true;
        var path = new[] { Path.Combine(AppPaths.DataDir, GoogleClientConfig.FileName), Path.Combine(AppContext.BaseDirectory, GoogleClientConfig.FileName) }
            .FirstOrDefault(File.Exists);
        if (path is null) { ClientProblem = null; return false; }
        try
        {
            _config = GoogleClientConfig.Load(path);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            ClientProblem = e.Message;
            return false;
        }
        if (_config is null) return false;
        ClientProblem = null;

        _store = new GoogleTokenStore(Path.Combine(AppPaths.DataDir, TokensFile), new DpapiTokenProtector(), Log.Write);
        _tokens = new GoogleTokenProvider(_config, _store, Http);
        _client = new GoogleCalendarClient(Http, _tokens.GetAccessTokenAsync, log: Log.Write);
        _sync = new GoogleCalendarSync(_client, App.GoogleEvents, log: Log.Write);
        return true;
    }

    static Task OpenBrowser(Uri url)
    {
        Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
        return Task.CompletedTask;
    }

    static void SetState(GoogleSyncState state, string? error = null)
    {
        State = state;
        LastError = error;
        RaiseChanged();
    }

    static void RaiseChanged() => _ui?.TryEnqueue(() => StatusChanged?.Invoke());

    // null stops the timer; the timer is only touched on the UI thread
    static void Schedule(TimeSpan? delay) => _ui?.TryEnqueue(() =>
    {
        if (_timer is null) return;
        _timer.Stop();
        if (delay is not { } wait) return;
        _timer.Interval = wait > TimeSpan.Zero ? wait : TimeSpan.FromMilliseconds(1);
        _timer.Start();
    });
}
