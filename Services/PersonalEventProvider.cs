namespace Rooznama.Services;

/// <summary>Feeds the personal events (a local JSON file) to the calendar through ICalendarEventProvider, the same door a Google provider will use.</summary>
public sealed class PersonalEventProvider : ICalendarEventProvider
{
    public PersonalEventStore Store { get; }

    public PersonalEventProvider(PersonalEventStore store) => Store = store;

    public Task<IReadOnlyList<CalendarEvent>> GetEventsAsync(DateTime from, DateTime to)
    {
        IReadOnlyList<CalendarEvent> list = Store.GetInstances(from, to, d => HijriService.Get(d))
            // the store keeps the times on the clock of the event's own zone; the calendar shows the clock of this computer
            .Select(i => new CalendarEvent(i.Source.Title,
                                           i.Source.IsAllDay ? i.Start : TimeZones.ToLocal(i.Start, i.Source.TimeZone),
                                           i.Source.IsAllDay ? i.End : TimeZones.ToLocal(i.End, i.Source.TimeZone))
            {
                Id = i.Source.Id,
                Source = "personal",
                IsAllDay = i.Source.IsAllDay,
                IsReadOnly = false,
                Repeats = i.Source.Repeats,
                RepeatText = i.Source.RecurrenceRule is { IsRepeating: true } rule ? RecurrenceText.Short(rule) : null,
                Description = i.Source.Description,
                ColorId = i.Source.ColorId,
                Reminders = i.Source.Reminders
            })
            .ToList();
        return Task.FromResult(list);
    }
}
