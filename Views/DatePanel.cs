using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Rooznama.Services;

namespace Rooznama.Views;

/// <summary>
/// The calendar a <see cref="DateBox"/> opens: days of a month, a list of the months (in the order of the year of that
/// calendar: Farvardin first, Muharram first, January first) and a list of years. Written by hand because the system's
/// CalendarView starts its list of months in the wrong month and its weekday letters cannot be set. Optionally it switches between
/// the Shamsi, Hijri (Umm al-Qura) and Gregorian calendars. It always works with Gregorian days; the calendars only name them.
/// </summary>
internal sealed class DatePanel : StackPanel
{
    // ---------- the three calendars ----------
    abstract class Cal
    {
        public abstract (int Y, int M, int D) Fields(DateTime d);
        public abstract DateTime ToDate(int y, int m, int d);
        public abstract int DaysInMonth(int y, int m);
        public abstract string MonthName(int m);
        public abstract string Num(int n);
        public abstract int MinYear { get; }
        public abstract int MaxYear { get; }
    }

    sealed class JalaliCal : Cal
    {
        static readonly PersianCalendar Pc = new();
        public override (int Y, int M, int D) Fields(DateTime d) => (Pc.GetYear(d), Pc.GetMonth(d), Pc.GetDayOfMonth(d));
        public override DateTime ToDate(int y, int m, int d) => Pc.ToDateTime(y, m, d, 0, 0, 0, 0);
        public override int DaysInMonth(int y, int m) => Pc.GetDaysInMonth(y, m);
        public override string MonthName(int m) => PersianDate.MonthName(m);
        public override string Num(int n) => PersianDate.Num(n);
        public override int MinYear => 1279;   // 1900
        public override int MaxYear => 1578;   // 2200
    }

    // the Hijri calendar of the app (the source chosen in the settings), so a picker and the rest of the app agree on today's date;
    // Umm al-Qura only counts the years and covers a day that source does not know
    sealed class HijriCal : Cal
    {
        static readonly UmAlQuraCalendar Uq = new();
        public override (int Y, int M, int D) Fields(DateTime d) =>
            HijriService.Get(d) is { } h ? (h.Year, h.Month, h.Day) : (Uq.GetYear(d), Uq.GetMonth(d), Uq.GetDayOfMonth(d));
        public override DateTime ToDate(int y, int m, int d) =>
            HijriLookup.FindGregorian(new HijriDate(y, m, d), HijriService.Provider) ?? Uq.ToDateTime(y, m, Math.Min(d, 29), 0, 0, 0, 0);
        public override int DaysInMonth(int y, int m) =>
            HijriLookup.FindGregorian(new HijriDate(y, m, 30), HijriService.Provider) is not null ? 30 : 29;
        public override string MonthName(int m) => HijriService.MonthName(m);
        public override string Num(int n) => HijriService.Num(n);   // Arabic digits
        public override int MinYear => Uq.GetYear(Uq.MinSupportedDateTime) + 1;
        public override int MaxYear => Uq.GetYear(Uq.MaxSupportedDateTime) - 1;
    }

    sealed class GregorianCal : Cal
    {
        static readonly string[] Fa = { "ژانویه", "فوریه", "مارس", "آوریل", "مه", "ژوئن", "ژوئیه", "اوت", "سپتامبر", "اکتبر", "نوامبر", "دسامبر" };
        public override (int Y, int M, int D) Fields(DateTime d) => (d.Year, d.Month, d.Day);
        public override DateTime ToDate(int y, int m, int d) => new(y, m, d);
        public override int DaysInMonth(int y, int m) => DateTime.DaysInMonth(y, m);
        public override string MonthName(int m) => Loc.IsFa ? Fa[m - 1] : CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(m);
        public override string Num(int n) => PersianDate.Num(n);
        public override int MinYear => 1900;
        public override int MaxYear => 2200;
    }

    static Cal CalOf(PickerKind k) => k switch { PickerKind.Jalali => new JalaliCal(), PickerKind.Hijri => new HijriCal(), _ => new GregorianCal() };

    enum Level { Days, Months, Years }

    // ---------- state ----------
    readonly DateTime _selected, _min, _max;
    readonly Action<DateTime> _pick;
    readonly StackPanel _content = new() { Spacing = 8 };
    Cal _cal;
    PickerKind _kind;
    Level _level = Level.Days;
    int _vy, _vm;   // the year and month on view, in the calendar in use

    public DatePanel(DateTime selected, PickerKind kind, bool allowSwitch, DateTime min, DateTime max, Action<DateTime> pick)
    {
        _selected = selected.Date;
        _min = min.Date;
        _max = max.Date;
        _pick = pick;
        _kind = kind;
        _cal = CalOf(kind);
        Spacing = 8;
        Padding = new Thickness(12);
        Width = 308;
        FlowDirection = Loc.Flow;
        GoToSelected();

        if (allowSwitch)
        {
            // like the tabs of a pivot: three words, the chosen one underlined
            var bar = new SelectorBar();
            foreach (var (k, key) in new[] { (PickerKind.Jalali, "cal.jalali"), (PickerKind.Hijri, "cal.hijri"), (PickerKind.Gregorian, "cal.gregorian") })
                bar.Items.Add(new SelectorBarItem { Text = Loc.T(key), Tag = k, IsSelected = k == kind });
            bar.SelectionChanged += (s, _) =>
            {
                if (s.SelectedItem?.Tag is not PickerKind k || k == _kind) return;
                _kind = k;
                _cal = CalOf(k);
                _level = Level.Days;
                GoToSelected();
                Rebuild();
            };
            Children.Add(bar);
        }
        Children.Add(_content);
        Rebuild();
    }

    void GoToSelected()
    {
        var f = Fields(_selected);
        _vy = f.Y;
        _vm = f.M;
    }

    // a day outside what a calendar can count is shown as its nearest valid one
    (int Y, int M, int D) Fields(DateTime d)
    {
        try { return _cal.Fields(d); }
        catch (ArgumentOutOfRangeException) { return (_cal.MinYear, 1, 1); }
    }

    // ---------- pieces ----------
    static Brush Themed(string key, Windows.UI.Color fallback) =>
        Application.Current.Resources.TryGetValue(key, out var v) && v is Brush b ? b : new SolidColorBrush(fallback);

    static Brush Accent => Themed("AccentFillColorDefaultBrush", Windows.UI.Color.FromArgb(255, 0, 103, 192));
    static Brush OnAccent => Themed("TextOnAccentFillColorPrimaryBrush", Microsoft.UI.Colors.White);
    static readonly Brush Clear = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

    static Button Cell(string text, bool selected, bool today, double width, double height)
    {
        var b = new Button
        {
            Content = text,
            Width = width,
            Height = height,
            Padding = new Thickness(0),
            Margin = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            CornerRadius = new CornerRadius(Math.Min(width, height) / 2),
            BorderThickness = new Thickness(today && !selected ? 1.5 : 0),
            BorderBrush = Accent,
            Background = selected ? Accent : Clear
        };
        if (selected) b.Foreground = OnAccent;
        return b;
    }

    static Button Arrow(string glyph, Action click)
    {
        var b = new Button
        {
            Content = new FontIcon { Glyph = glyph, FontSize = 9 },
            Width = 36,
            Height = 32,
            Padding = new Thickness(0),
            Background = Clear,
            BorderThickness = new Thickness(0)
        };
        b.Click += (_, _) => click();
        return b;
    }

    void Rebuild()
    {
        _content.Children.Clear();
        _content.Children.Add(Header());
        _content.Children.Add(_level switch { Level.Days => DaysView(), Level.Months => MonthsView(), _ => YearsView() });

        var today = new HyperlinkButton { Content = Loc.T("today"), HorizontalAlignment = HorizontalAlignment.Center, IsEnabled = DateTime.Today >= _min && DateTime.Today <= _max };
        today.Click += (_, _) => _pick(DateTime.Today);
        _content.Children.Add(today);
    }

    UIElement Header()
    {
        string title;
        Action prev, next;
        switch (_level)
        {
            case Level.Days:
                title = $"{_cal.MonthName(_vm)} {_cal.Num(_vy)}";
                prev = () => Step(-1);
                next = () => Step(1);
                break;
            case Level.Months:
                title = _cal.Num(_vy);
                prev = () => { _vy = Math.Max(_cal.MinYear, _vy - 1); Rebuild(); };
                next = () => { _vy = Math.Min(_cal.MaxYear, _vy + 1); Rebuild(); };
                break;
            default:
                var start = PageStart();
                title = $"{_cal.Num(start)} – {_cal.Num(Math.Min(start + 11, _cal.MaxYear))}";
                prev = () => { _vy = Math.Max(_cal.MinYear, start - 12); Rebuild(); };
                next = () => { _vy = Math.Min(_cal.MaxYear, start + 12); Rebuild(); };
                break;
        }

        // like the calendar of Windows 11: the title at the start, a small up and a small down triangle at the end
        // (up = earlier, down = later), the same in the month and the year lists
        var titleButton = new Button
        {
            Content = new TextBlock { Text = title, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,   // "left" is the start side: it turns with the direction
            Background = Clear,
            BorderThickness = new Thickness(0),
            IsEnabled = _level != Level.Years
        };
        titleButton.Click += (_, _) => { _level = _level == Level.Days ? Level.Months : Level.Years; Rebuild(); };

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var up = Arrow("\uEDDB", prev);
        var down = Arrow("\uEDDC", next);
        Grid.SetColumn(up, 1);
        Grid.SetColumn(down, 2);
        row.Children.Add(titleButton);
        row.Children.Add(up);
        row.Children.Add(down);
        return row;
    }

    void Step(int months)
    {
        int m = _vm + months, y = _vy;
        if (m < 1) { m = 12; y--; }
        if (m > 12) { m = 1; y++; }
        if (y < _cal.MinYear || y > _cal.MaxYear) return;
        _vy = y;
        _vm = m;
        Rebuild();
    }

    int PageStart() => _cal.MinYear + (_vy - _cal.MinYear) / 12 * 12;

    // ---------- the three levels ----------
    UIElement DaysView()
    {
        var first = PickerCalendars.FirstDay(_kind);
        var grid = new Grid();
        for (int c = 0; c < 7; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int r = 0; r < 7; r++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // the weekday letters are those of the language (the Persian ones in Persian), whatever the calendar
        for (int c = 0; c < 7; c++)
        {
            var dow = (DayOfWeek)(((int)first + c) % 7);
            var letter = new TextBlock
            {
                Text = Loc.IsFa ? FaLetters[(int)dow] : dow.ToString()[..1],
                Opacity = 0.6,
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 4)
            };
            Grid.SetColumn(letter, c);
            grid.Children.Add(letter);
        }

        int days = _cal.DaysInMonth(_vy, _vm);
        var firstDay = _cal.ToDate(_vy, _vm, 1);
        int offset = ((int)firstDay.DayOfWeek - (int)first + 7) % 7;
        for (int d = 1; d <= days; d++)
        {
            var date = firstDay.AddDays(d - 1);   // the days of a month follow each other
            int slot = offset + d - 1;
            var cell = Cell(_cal.Num(d), date == _selected, date == DateTime.Today, 36, 36);
            cell.IsEnabled = date >= _min && date <= _max;
            cell.Click += (_, _) => _pick(date);
            Grid.SetColumn(cell, slot % 7);
            Grid.SetRow(cell, 1 + slot / 7);
            grid.Children.Add(cell);
        }
        return grid;
    }

    static readonly string[] FaLetters = { "ی", "د", "س", "چ", "پ", "ج", "ش" };   // index = (int)DayOfWeek, Sunday first

    UIElement MonthsView()
    {
        var sel = Fields(_selected);
        var grid = new Grid { RowSpacing = 4, ColumnSpacing = 4 };
        for (int c = 0; c < 3; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int r = 0; r < 4; r++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        // month 1 at the start (the top right in Persian), month 12 at the end of the last row
        for (int m = 1; m <= 12; m++)
        {
            int month = m;
            var b = Cell(_cal.MonthName(m), sel.Y == _vy && sel.M == m, false, 88, 44);
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.Width = double.NaN;
            b.CornerRadius = new CornerRadius(6);
            b.Click += (_, _) => { _vm = month; _level = Level.Days; Rebuild(); };
            Grid.SetColumn(b, (m - 1) % 3);
            Grid.SetRow(b, (m - 1) / 3);
            grid.Children.Add(b);
        }
        return grid;
    }

    UIElement YearsView()
    {
        var sel = Fields(_selected);
        var start = PageStart();
        var grid = new Grid { RowSpacing = 4, ColumnSpacing = 4 };
        for (int c = 0; c < 3; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int r = 0; r < 4; r++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < 12; i++)
        {
            int year = start + i;
            if (year > _cal.MaxYear) break;
            var b = Cell(_cal.Num(year), sel.Y == year, false, 88, 44);
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.Width = double.NaN;
            b.CornerRadius = new CornerRadius(6);
            b.Click += (_, _) => { _vy = year; _level = Level.Months; Rebuild(); };
            Grid.SetColumn(b, i % 3);
            Grid.SetRow(b, i / 3);
            grid.Children.Add(b);
        }
        return grid;
    }
}
