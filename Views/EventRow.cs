using Microsoft.UI.Xaml.Media;
using Rooznama.Services;

namespace Rooznama.Views;

/// <summary>One line of the day's event list: the event plus the brushes made from its colour.</summary>
public sealed class EventRow
{
    public EventRow(CalendarEvent source)
    {
        Source = source;
        Dot = EventPalette.Brush(source.ColorId, source.SourceColor);
        Tint = EventPalette.Brush(source.ColorId, source.SourceColor, 0x30);   // a faint background in the event's colour, readable on both themes
    }

    public CalendarEvent Source { get; }
    public string Title => Source.Title;
    public string TimeText => Source.SourceName is { Length: > 0 } calendar ? $"{Source.TimeText} · {calendar}" : Source.TimeText;
    public SolidColorBrush Dot { get; }
    public SolidColorBrush Tint { get; }
}
