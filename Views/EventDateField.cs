using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Rooznama.Views;

/// <summary>
/// A labelled date box for the event dialog: the date in the calendar of the interface (Shamsi in Persian) with the same day,
/// fainter, in the other one; the picker can be switched between Shamsi, Hijri and Gregorian. The day it holds is always the
/// Gregorian day that is stored.
/// </summary>
public sealed class EventDateField
{
    readonly DateBox _box;

    public EventDateField(string header, DateTime date, bool stacked = false)
    {
        _box = new DateBox(PickerCalendars.Default, allowSwitch: true, showOther: true, stacked: stacked) { Date = new DateTimeOffset(date.Date) };
        _box.DateChanged += (_, _) => Changed?.Invoke();
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(new TextBlock { Text = header });
        stack.Children.Add(_box);
        Root = stack;
    }

    public UIElement Root { get; }

    /// <summary>The chosen day (Gregorian, time 00:00).</summary>
    public DateTime Date => (_box.Date ?? new DateTimeOffset(DateTime.Today)).Date;

    /// <summary>Changes the day from code; <see cref="Changed"/> is not raised.</summary>
    public void Set(DateTime day) => _box.Date = new DateTimeOffset(day.Date);

    /// <summary>Raised when the person picks a day.</summary>
    public event Action? Changed;
}
