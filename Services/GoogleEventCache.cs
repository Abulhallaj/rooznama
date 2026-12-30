using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rooznama.Services;

// What the last sync brought from Google, kept in google-events-cache.json so the calendar shows it offline. It is only a copy:
// deleting the file costs one full download, never an event. The file follows the same rules as personal-events.json (atomic write,
// a damaged file is kept as .bad, a file from a newer version is left untouched), but it is a separate file because it can be thrown
// away and rebuilt, while the personal events cannot.

/// <summary>One synced calendar: what to show about it, how far the last sync got, and its events as Google sent them.</summary>
public sealed class GoogleCachedCalendar
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    /// <summary>The calendar's colour as #rrggbb; events without a colour of their own use it.</summary>
    [JsonPropertyName("color")] public string? BackgroundColor { get; set; }
    [JsonPropertyName("timeZone")] public string? TimeZone { get; set; }
    /// <summary>What an event with useDefault reminders gets in this calendar.</summary>
    [JsonPropertyName("defaultReminders")] public List<RemoteReminder> DefaultReminders { get; set; } = new();
    /// <summary>The span of time the events cover.</summary>
    [JsonPropertyName("windowFrom")] public DateTimeOffset? WindowFrom { get; set; }
    [JsonPropertyName("windowTo")] public DateTimeOffset? WindowTo { get; set; }
    /// <summary>When the events were last downloaded in full.</summary>
    [JsonPropertyName("lastFullUtc")] public DateTimeOffset? LastFullUtc { get; set; }
    /// <summary>When the last successful sync began; the next one asks for what changed since then.</summary>
    [JsonPropertyName("lastSyncStartUtc")] public DateTimeOffset? LastSyncStartUtc { get; set; }
    [JsonPropertyName("events")] public List<RemoteEvent> Events { get; set; } = new();
}

sealed class GoogleCacheFile
{
    [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = GoogleEventCache.SupportedSchemaVersion;
    [JsonPropertyName("calendars")] public List<GoogleCachedCalendar> Calendars { get; set; } = new();
}

public sealed class GoogleEventCache
{
    public const int SupportedSchemaVersion = 1;

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,   // thousands of events: leave out what Google did not send
    };

    readonly object _gate = new();
    readonly string _path;
    readonly Action<string>? _log;
    List<GoogleCachedCalendar> _calendars = new();
    bool _loaded;
    bool _readOnly;

    /// <summary>Raised (on the calling thread, usually a background one) after the cache changed on disk.</summary>
    public event Action? Changed;

    /// <summary>The file is read on first use, not here, so a start without Google costs nothing.</summary>
    public GoogleEventCache(string path, Action<string>? log = null)
    {
        _path = path;
        _log = log;
    }

    /// <summary>False when the file came from a newer version or could not be read: nothing is shown from it and nothing is written.</summary>
    public bool CanWrite
    {
        get { lock (_gate) { EnsureLoaded(); return !_readOnly; } }
    }

    /// <summary>The cached calendars. Treat them as read-only: a change is made by handing a new object to <see cref="Update"/>.</summary>
    public IReadOnlyList<GoogleCachedCalendar> Snapshot()
    {
        lock (_gate) { EnsureLoaded(); return _calendars.ToList(); }
    }

    public GoogleCachedCalendar? Get(string calendarId)
    {
        lock (_gate) { EnsureLoaded(); return _calendars.FirstOrDefault(c => c.Id == calendarId); }
    }

    /// <summary>Adds the calendar or replaces the one with the same id, and writes the file. False when that is not possible (the cache is unchanged).</summary>
    public bool Update(GoogleCachedCalendar calendar)
    {
        lock (_gate)
        {
            EnsureLoaded();
            if (_readOnly) return false;
            var next = _calendars.ToList();
            int i = next.FindIndex(c => c.Id == calendar.Id);
            if (i >= 0) next[i] = calendar; else next.Add(calendar);
            if (!Write(next)) return false;
            _calendars = next;
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>Drops every calendar whose id is not in the list (calendars the user stopped syncing).</summary>
    public bool RemoveExcept(IReadOnlyCollection<string> keepIds)
    {
        lock (_gate)
        {
            EnsureLoaded();
            if (_readOnly) return false;
            var next = _calendars.Where(c => keepIds.Contains(c.Id)).ToList();
            if (next.Count == _calendars.Count) return true;
            if (!Write(next)) return false;
            _calendars = next;
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>Forgets everything and deletes the file (disconnecting the account).</summary>
    public bool Clear()
    {
        lock (_gate)
        {
            EnsureLoaded();
            if (_readOnly) return false;
            try
            {
                if (File.Exists(_path)) File.Delete(_path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log?.Invoke($"google cache: cannot delete {_path}: {ex.Message}");
                return false;
            }
            _calendars = new List<GoogleCachedCalendar>();
        }
        Changed?.Invoke();
        return true;
    }

    void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        try
        {
            if (!File.Exists(_path)) return;
            var text = File.ReadAllText(_path);
            int version = ReadSchemaVersion(text);   // before anything else is parsed, as personal-events.json does
            if (version > SupportedSchemaVersion)
            {
                _readOnly = true;
                _log?.Invoke($"google cache: {_path} has a newer schemaVersion {version}; left untouched");
                return;
            }
            _calendars = JsonSerializer.Deserialize<GoogleCacheFile>(text, JsonOptions)?.Calendars ?? new List<GoogleCachedCalendar>();
            foreach (var c in _calendars)
            {
                c.Events ??= new List<RemoteEvent>();
                c.DefaultReminders ??= new List<RemoteReminder>();
            }
        }
        catch (JsonException ex)
        {
            _log?.Invoke($"google cache: {_path} is damaged ({ex.Message}); kept as .bad, the next sync downloads everything again");
            try { File.Move(_path, _path + ".bad", overwrite: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _readOnly = true; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _readOnly = true;
            _log?.Invoke($"google cache: cannot read {_path}: {ex.Message}");
        }
    }

    static int ReadSchemaVersion(string text)
    {
        using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        return doc.RootElement is { ValueKind: JsonValueKind.Object } root
               && root.TryGetProperty("schemaVersion", out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : 0;
    }

    bool Write(List<GoogleCachedCalendar> calendars)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(new GoogleCacheFile { Calendars = calendars }, JsonOptions));
            File.Move(tmp, _path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log?.Invoke($"google cache: cannot write {_path}: {ex.Message}");
            return false;
        }
    }
}
