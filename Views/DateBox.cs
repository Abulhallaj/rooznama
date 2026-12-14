using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Rooznama.Services;

namespace Rooznama.Views;

/// <summary>
/// A button that shows a date and opens a <see cref="DatePanel"/> when it is pressed. It replaces the system's
/// CalendarDatePicker, whose calendar cannot be shaped (the order of its months, the letters of its weekdays, its frame).
/// The date is a Gregorian day; the calendar only decides how it is written and drawn.
/// </summary>
public sealed class DateBox : Button
{
    readonly PickerKind _kind;
    readonly bool _allowSwitch;
    readonly Microsoft.UI.Xaml.Controls.Flyout _flyout = new();
    readonly TextBlock _main = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap };
    readonly TextBlock _other = new() { Opacity = 0.55, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap };
    DateTimeOffset? _date;

    /// <param name="kind">the calendar the date is written in and the picker opens in</param>
    /// <param name="allowSwitch">whether the picker offers the other calendars too</param>
    /// <param name="showOther">whether the same day is also written, fainter, in the other calendar of the interface (the event dialog)</param>
    /// <param name="stacked">the second writing under the first instead of beside it (a narrow box)</param>
    public DateBox(PickerKind kind, bool allowSwitch, bool showOther = false, bool stacked = false)
    {
        _kind = kind;
        _allowSwitch = allowSwitch;
        ShowOther = showOther;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;

        // the frame of the flyout is the only frame: the panel inside has none and brings its own padding
        var style = new Style(typeof(FlyoutPresenter));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        style.Setters.Add(new Setter(FrameworkElement.FlowDirectionProperty, Loc.Flow));
        _flyout.FlyoutPresenterStyle = style;
        _flyout.Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.Bottom;
        _flyout.Opening += (_, _) => _flyout.Content = NewPanel();   // a new panel each time: it starts on the chosen day
        Flyout = _flyout;

        var row = new Grid { ColumnSpacing = 10 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(new FontIcon { Glyph = "\uE787", FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
        if (stacked)
        {
            var two = new StackPanel { Spacing = 0 };
            two.Children.Add(_main);
            two.Children.Add(_other);
            Grid.SetColumn(two, 1);
            row.Children.Add(two);
        }
        else
        {
            var one = new Grid { ColumnSpacing = 10 };
            one.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            one.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(_other, 1);
            one.Children.Add(_main);
            one.Children.Add(_other);
            Grid.SetColumn(one, 1);
            row.Children.Add(one);
        }
        Content = row;
        UpdateTexts();
    }

    public bool ShowOther { get; }
    public DateTimeOffset MinDate { get; set; } = new(new DateTime(1900, 1, 1));
    public DateTimeOffset MaxDate { get; set; } = new(new DateTime(2200, 12, 31));

    /// <summary>The chosen day. Setting it from code does not raise <see cref="DateChanged"/>.</summary>
    public DateTimeOffset? Date
    {
        get => _date;
        set { _date = value; UpdateTexts(); }
    }

    /// <summary>Raised when the person picks a day.</summary>
    public event Action<DateBox, DateTimeOffset?>? DateChanged;

    DatePanel NewPanel() => new(
        (_date ?? new DateTimeOffset(DateTime.Today)).Date, _kind, _allowSwitch, MinDate.Date, MaxDate.Date,
        day =>
        {
            _date = new DateTimeOffset(day);
            UpdateTexts();
            _flyout.Hide();
            DateChanged?.Invoke(this, _date);
        });

    void UpdateTexts()
    {
        if (_date is not { } d)
        {
            _main.Text = "";
            _other.Text = "";
            return;
        }
        var day = d.Date;
        _main.Text = Write(_kind, day);
        _other.Text = ShowOther ? Write(_kind == PickerKind.Jalali ? PickerKind.Gregorian : PickerKind.Jalali, day) : "";
        _other.Visibility = ShowOther ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>A day written out in a calendar: "پنجشنبه ۱۹ آذر ۱۴۰۵", "Thu 10 Dec 2026", the Hijri one with Arabic digits.</summary>
    static string Write(PickerKind kind, DateTime day)
    {
        try
        {
            switch (kind)
            {
                case PickerKind.Jalali when PersianDate.InRange(day):
                    return PersianDate.Full(day);
                case PickerKind.Hijri when HijriService.Get(day) is { } h:
                    return $"{PersianDate.WeekdayName(day.DayOfWeek)} {HijriService.Full(h)}";   // as the rest of the app counts it
            }
        }
        catch (ArgumentOutOfRangeException) { }
        return day.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture);
    }
}
