using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rooznama.Services;

/// <summary>
/// Notices an app that keeps failing during its first seconds. Each start writes "not finished"; the state turns to "stable" after
/// the app has run for a while and to "clean exit" when it is closed normally. A start that finds the last one neither stable nor
/// closed cleanly counts a failure; after <see cref="MaxFailures"/> within <see cref="Window"/> the app starts in safe mode
/// (<see cref="SafeMode"/>: nothing optional runs) instead of crashing again, so the person gets a window and a message.
/// </summary>
public sealed class StartupGuard
{
    public const int MaxFailures = 3;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    sealed class State
    {
        [JsonPropertyName("startedUtc")] public DateTime StartedUtc { get; set; }
        [JsonPropertyName("failures")] public int Failures { get; set; }
        [JsonPropertyName("lastFailureUtc")] public DateTime? LastFailureUtc { get; set; }
        [JsonPropertyName("stable")] public bool Stable { get; set; }
        [JsonPropertyName("cleanExit")] public bool CleanExit { get; set; }
    }

    readonly string _path;
    readonly State _state;

    public StartupGuard(string path, Func<DateTime>? utcNow = null)
    {
        _path = path;
        var now = (utcNow ?? (() => DateTime.UtcNow))();
        var prev = Read();

        _state = new State { StartedUtc = now };
        if (prev is { Stable: false, CleanExit: false })   // the last start never got going and was not closed on purpose
        {
            _state.Failures = prev.Failures + 1;
            _state.LastFailureUtc = prev.StartedUtc;
        }
        SafeMode = _state.Failures >= MaxFailures && now - (_state.LastFailureUtc ?? now) <= Window;
        Write();
    }

    /// <summary>true when the last starts failed again and again: run without the optional parts and say so.</summary>
    public bool SafeMode { get; }

    public int Failures => _state.Failures;
    public bool IsStable => _state.Stable;

    /// <summary>The app has been up long enough: earlier failures no longer count.</summary>
    public void MarkStable()
    {
        _state.Stable = true;
        _state.Failures = 0;
        _state.LastFailureUtc = null;
        Write();
    }

    public void MarkCleanExit()
    {
        _state.CleanExit = true;
        Write();
    }

    State? Read()
    {
        try { return File.Exists(_path) ? JsonSerializer.Deserialize<State>(File.ReadAllText(_path)) : null; }
        catch { return null; }   // a damaged file is as good as none
    }

    void Write()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_state));
        }
        catch { }
    }
}
