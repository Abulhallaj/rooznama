namespace Rooznama.Services;

/// <summary>Feeds the events cached from Google to the calendar, the same door the personal events use. Nothing here touches the network.</summary>
public sealed class GoogleEventProvider : ICalendarEventProvider
{
    readonly GoogleEventCache _cache;

    public GoogleEventProvider(GoogleEventCache cache) => _cache = cache;

    public Task<IReadOnlyList<CalendarEvent>> GetEventsAsync(DateTime from, DateTime to)
    {
        if (!App.Settings.GoogleEnabled) return Task.FromResult<IReadOnlyList<CalendarEvent>>(Array.Empty<CalendarEvent>());   // switched off: the cache stays, nothing is shown
        var result = new List<CalendarEvent>();
        foreach (var calendar in _cache.Snapshot())
            foreach (var remote in calendar.Events)
            {
                if (GoogleEventMapper.Map(calendar, remote, from, to) is not { } m) continue;
                result.Add(new CalendarEvent(string.IsNullOrWhiteSpace(m.Title) ? "-" : m.Title, m.Start, m.End)
                {
                    Id = m.Id,
                    Source = "google",
                    SourceName = m.CalendarName,
                    SourceColor = m.CalendarColor,
                    IsAllDay = m.IsAllDay,
                    IsReadOnly = true,   // writing back to Google comes with the next phase
                    Repeats = m.Repeats,
                    Description = m.Description,
                    ColorId = m.ColorId,
                    Reminders = m.Reminders,
                });
            }
        result.Sort((a, b) => a.Start.CompareTo(b.Start));
        return Task.FromResult<IReadOnlyList<CalendarEvent>>(result);
    }
}

/// <summary>Reads several providers as one: the events of all of them, in order of start. A provider that fails is logged and left out; it never takes the others down.</summary>
public sealed class CompositeEventProvider : ICalendarEventProvider
{
    readonly ICalendarEventProvider[] _providers;

    public CompositeEventProvider(params ICalendarEventProvider[] providers) => _providers = providers;

    public async Task<IReadOnlyList<CalendarEvent>> GetEventsAsync(DateTime from, DateTime to)
    {
        var all = new List<CalendarEvent>();
        foreach (var provider in _providers)
        {
            try { all.AddRange(await provider.GetEventsAsync(from, to).ConfigureAwait(false)); }
            catch (Exception e) { Log.Write($"events: {provider.GetType().Name} failed: {e.Message}"); }
        }
        return all.OrderBy(e => e.Start).ToList();   // stable: at the same start the personal events (listed first) stay first
    }
}
