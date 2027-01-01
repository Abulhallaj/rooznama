using System.Globalization;
using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Rooznama.Services;

namespace Rooznama.Views;

public sealed partial class MainCalendarView : UserControl
{
    enum Mode { Days, Months, Years }

    const int MaxYear = 9377;
    static readonly string[] FaHeads = { "شنبه", "یکشنبه", "دوشنبه", "سه‌شنبه", "چهارشنبه", "پنجشنبه", "جمعه" };            // شنبه → جمعه
    static readonly string[] EnHeads = { "Saturday", "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday" };

    Mode _mode = Mode.Days;
    int _y, _m;
    DateTime _selected = DateTime.Today;
    DateTime _lastClickDay;   // a second click on the same day within the system double-click time opens "add event"
    long _lastClickTick;

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetDoubleClickTime();
    int _renderVer;   // lets a slow holiday lookup notice that the view has moved on
    readonly Dictionary<DateTime, StackPanel> _dots = new();   // the event dots of the cells on display
    DateTime _gridFrom, _gridTo;                               // the days the day grid covers [from, to)

    int CellH => MainCalendarMetrics.CellHeight;
    int HeadH => MainCalendarMetrics.HeaderHeight;

    public MainCalendarView()
    {
        InitializeComponent();
        ElementCompositionPreview.SetIsTranslationEnabled(ViewGrid, true);
        IsTabStop = true;                                   // the arrow keys move the selected day
        FocusVisualPrimaryThickness = new Thickness(0);
        FocusVisualSecondaryThickness = new Thickness(0);
        KeyDown += Panel_KeyDown;
        Loaded += (_, _) =>
        {
            App.PersonalEvents.Changed -= OnPersonalEventsChanged;   // never twice, however often the page is shown
            App.PersonalEvents.Changed += OnPersonalEventsChanged;
            App.GoogleEvents.Changed -= OnPersonalEventsChanged;
            App.GoogleEvents.Changed += OnPersonalEventsChanged;
            FocusSelected(false);
        };
        Unloaded += (_, _) =>
        {
            App.PersonalEvents.Changed -= OnPersonalEventsChanged;
            App.GoogleEvents.Changed -= OnPersonalEventsChanged;
        };
        ApplyMode();
        ShowToday();
    }

    void ApplyMode()
    {
        ViewGrid.Height = HeadH + 6 * CellH;
    }

    public void ShowToday(bool animate = false)
    {
        _selected = DateTime.Today;
        _y = PersianDate.Year(_selected);
        _m = PersianDate.Month(_selected);
        _mode = Mode.Days;
        Render(0, animate);
    }

    // ---------- rendering ----------
    /// <param name="dir">-1: new content enters from above · +1: from below · 0: fade only</param>
    void Render(int dir = 0, bool animate = false)
    {
        ViewGrid.Children.Clear();
        ViewGrid.RowDefinitions.Clear();
        ViewGrid.ColumnDefinitions.Clear();
        _dots.Clear();
        _renderVer++;

        switch (_mode)
        {
            case Mode.Days: RenderDays(); break;
            case Mode.Months: RenderMonths(); break;
            default: RenderYears(); break;
        }
        TitleBtn.IsEnabled = _mode != Mode.Years;

        if (animate) AnimateIn(dir);
        _ = LoadEventsAsync(_selected.Date);
    }

    void AnimateIn(int dir)
    {
        var v = ElementCompositionPreview.GetElementVisual(ViewGrid);
        var c = v.Compositor;
        var ease = c.CreateCubicBezierEasingFunction(new Vector2(0.1f, 0.9f), new Vector2(0.2f, 1f));
        var span = TimeSpan.FromMilliseconds(220);

        var slide = c.CreateVector3KeyFrameAnimation();
        slide.InsertKeyFrame(0f, new Vector3(0, 26 * dir, 0));
        slide.InsertKeyFrame(1f, Vector3.Zero, ease);
        slide.Duration = span;

        var fade = c.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0f, 0f);
        fade.InsertKeyFrame(1f, 1f, ease);
        fade.Duration = span;

        v.StartAnimation("Translation", slide);
        v.StartAnimation("Opacity", fade);
    }

    void RenderDays()
    {
        TitleText.Text = $"{PersianDate.MonthName(_m)} {PersianDate.Num(_y)}";

        // large calendar: a week-of-year column in front of the first (Saturday) column
        bool weeks = App.Settings.ShowWeekNumbers;
        int c0 = weeks ? 1 : 0;
        if (weeks) ViewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        for (int c = 0; c < 7; c++) ViewGrid.ColumnDefinitions.Add(new ColumnDefinition());
        ViewGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(HeadH) });
        for (int r = 0; r < 6; r++) ViewGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(CellH) });

        var heads = Loc.IsFa ? FaHeads : EnHeads;
        for (int c = 0; c < 7; c++)
        {
            var t = new TextBlock
            {
                Text = heads[c],
                FontSize = MainCalendarMetrics.HeaderFontSize,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.7
            };
            if (c == 6) t.Foreground = new SolidColorBrush(Colors.IndianRed);
            Grid.SetColumn(t, c + c0);
            ViewGrid.Children.Add(t);
        }
        if (weeks)
        {
            var wh = new TextBlock
            {
                Text = Loc.T("week"),
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.5
            };
            Grid.SetColumn(wh, 0);
            ViewGrid.Children.Add(wh);
        }

        // always 6 full weeks: the tail of the previous month and the head of the next are shown dimmed
        var first = PersianDate.ToGregorian(_y, _m, 1);
        int offset = ((int)first.DayOfWeek + 1) % 7;   // شنبه = 0
        var start = first.AddDays(-offset);
        var today = DateTime.Today;
        var cells = new List<(Button Cell, DateTime Date)>();

        for (int i = 0; i < 42; i++)
        {
            var date = start.AddDays(i);
            if (!PersianDate.InRange(date)) continue;

            bool inMonth = PersianDate.Month(date) == _m && PersianDate.Year(date) == _y;
            var b = NewDayCell(date);
            b.Tag = date;
            ToolTipService.SetToolTip(b, AppTip.Make(DayInfo.Text(date)));
            Mark(b, accent: date == today, selected: date == _selected.Date, red: i % 7 == 6, dim: !inMonth);
            if (MainCalendarMetrics.FridayBackground && i % 7 == 6 && date != today) b.Background = new SolidColorBrush(MainCalendarMetrics.HolidayBackground);
            Grid.SetRow(b, 1 + i / 7);
            Grid.SetColumn(b, i % 7 + c0);
            ViewGrid.Children.Add(b);
            cells.Add((b, date));
        }
        if (weeks)
            for (int r = 0; r < 6; r++)
            {
                var weekStart = start.AddDays(r * 7);   // every row starts on a Saturday
                if (!PersianDate.InRange(weekStart) || !PersianDate.InRange(weekStart.AddDays(6))) continue;
                int n = WeekNumbers.Of(weekStart);
                if (n <= 0) continue;
                var wt = new TextBlock
                {
                    Text = PersianDate.Num(n),
                    FontSize = 12,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Opacity = 0.5
                };
                Grid.SetRow(wt, 1 + r);
                Grid.SetColumn(wt, 0);
                ViewGrid.Children.Add(wt);
            }
        _gridFrom = start;
        _gridTo = start.AddDays(42);
        _ = DecorateDaysAsync(_renderVer, cells);
        _ = LoadDotsAsync(_renderVer);
    }

    // one dot per event (at most EventDotMax) in the colour of the event; also called after an edit
    async Task LoadDotsAsync(int ver)
    {
        if (_mode != Mode.Days) return;
        var from = _gridFrom;
        var list = await App.Events.GetEventsAsync(from, _gridTo);
        if (ver != _renderVer) return;

        var byDay = new Dictionary<DateTime, List<CalendarEvent>>();
        foreach (var e in list)
        {
            var last = (e.End > e.Start ? e.End.AddTicks(-1) : e.Start).Date;
            int guard = 0;
            for (var d = e.Start.Date; d <= last && guard++ < 62; d = d.AddDays(1))
            {
                if (!byDay.TryGetValue(d, out var l)) byDay[d] = l = new List<CalendarEvent>();
                l.Add(e);
            }
        }

        foreach (var (date, panel) in _dots)
        {
            panel.Children.Clear();
            if (!byDay.TryGetValue(date, out var events)) continue;
            foreach (var e in events.OrderBy(x => x.Start).Take(MainCalendarMetrics.EventDotMax))
                panel.Children.Add(new Ellipse { Width = MainCalendarMetrics.EventDotSize, Height = MainCalendarMetrics.EventDotSize, Fill = EventPalette.Brush(e.ColorId, e.SourceColor) });
        }
    }

    // holidays turn red (like Friday) and every occasion is added to the hover text; runs after the year files are loaded
    async Task DecorateDaysAsync(int ver, List<(Button Cell, DateTime Date)> cells)
    {
        var today = DateTime.Today;
        foreach (var year in cells.Select(c => PersianDate.Year(c.Date)).Distinct().ToList())
            await App.CalendarData.GetYearAsync(year);
        if (ver != _renderVer) return;

        foreach (var (cell, date) in cells)
        {
            var occ = await App.Occasions.GetForDateAsync(date);
            if (ver != _renderVer) return;
            if (occ.Count == 0) continue;
            if (date != today && occ.Any(o => o.IsHoliday))
            {
                cell.Foreground = new SolidColorBrush(Colors.IndianRed);
                cell.Background = new SolidColorBrush(MainCalendarMetrics.HolidayBackground);   // a light red tile, readable on both themes
            }
            ToolTipService.SetToolTip(cell, AppTip.Make(DayInfo.Text(date, occ)));
        }
    }

    void RenderMonths()
    {
        TitleText.Text = PersianDate.Num(_y);
        for (int c = 0; c < 4; c++) ViewGrid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int r = 0; r < 3; r++) ViewGrid.RowDefinitions.Add(new RowDefinition());

        var today = DateTime.Today;
        for (int m = 1; m <= 12; m++)
        {
            var b = NewCell(PersianDate.MonthName(m), circle: false);
            b.Tag = m;
            Mark(b, accent: _y == PersianDate.Year(today) && m == PersianDate.Month(today));
            Grid.SetRow(b, (m - 1) / 4);
            Grid.SetColumn(b, (m - 1) % 4);
            ViewGrid.Children.Add(b);
        }
    }

    void RenderYears()
    {
        int start = (_y / 10) * 10 - 1;   // 12 tiles: previous year, the decade, next year
        TitleText.Text = $"{PersianDate.Num(start + 1)} – {PersianDate.Num(start + 10)}";
        for (int c = 0; c < 4; c++) ViewGrid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int r = 0; r < 3; r++) ViewGrid.RowDefinitions.Add(new RowDefinition());

        int thisYear = PersianDate.Year(DateTime.Today);
        for (int i = 0; i < 12; i++)
        {
            int y = start + i;
            var b = NewCell(PersianDate.Num(y), circle: false);
            b.Tag = y;
            b.IsEnabled = y >= 1 && y <= MaxYear;
            Mark(b, accent: y == thisYear, dim: y < start + 1 || y > start + 10);
            Grid.SetRow(b, i / 4);
            Grid.SetColumn(b, i % 4);
            ViewGrid.Children.Add(b);
        }
    }

    // rounded tile with the Shamsi, Gregorian and Hijri day; size and place of each come from MainCalendarMetrics
    Button NewDayCell(DateTime date)
    {
        int day = PersianDate.Day(date);
        var b = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Margin = new Thickness(2),
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(8)
        };
        b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        b.VerticalContentAlignment = VerticalAlignment.Stretch;
        var cell = new Grid();
        cell.Children.Add(Number(PersianDate.Num(day), MainCalendarMetrics.ShamsiSize, MainCalendarMetrics.ShamsiWeight, 1,
                                 MainCalendarMetrics.ShamsiSlot, MainCalendarMetrics.ShamsiLift));
        cell.Children.Add(Number(date.Day == 1 ? date.ToString("d MMM", CultureInfo.InvariantCulture) : date.Day.ToString(CultureInfo.InvariantCulture),
                                 MainCalendarMetrics.GregorianSize, FontWeights.Normal, MainCalendarMetrics.GregorianOpacity, MainCalendarMetrics.GregorianSlot));
        if (App.Settings.ShowHijriInCells && HijriService.Get(date) is { } h)
            cell.Children.Add(Number(h.Day == 1 ? HijriService.MonthName(h.Month) : HijriService.Num(h.Day),   // Arabic digits
                                     MainCalendarMetrics.HijriSize, FontWeights.Normal, MainCalendarMetrics.HijriOpacity, MainCalendarMetrics.HijriSlot));
        var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = MainCalendarMetrics.EventDotSpacing, IsHitTestVisible = false };
        MainCalendarMetrics.Place(dots, MainCalendarMetrics.EventDotSlot);
        cell.Children.Add(dots);
        _dots[date.Date] = dots;
        b.Content = cell;
        b.Click += Cell_Click;
        return b;
    }

    static TextBlock Number(string text, double size, Windows.UI.Text.FontWeight weight, double opacity, CellSlot slot, double lift = 0)
    {
        var t = new TextBlock { Text = text, FontSize = size, FontWeight = weight, Opacity = opacity };
        MainCalendarMetrics.Place(t, slot, lift);
        return t;
    }

    Button NewCell(string text, bool circle)
    {
        var b = new Button { Content = text, Padding = new Thickness(0) };
        if (circle)
        {
            b.Width = b.Height = 38;
            b.HorizontalAlignment = HorizontalAlignment.Center;
            b.VerticalAlignment = VerticalAlignment.Center;
            b.CornerRadius = new CornerRadius(19);
        }
        else
        {
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.VerticalAlignment = VerticalAlignment.Stretch;
            b.Margin = new Thickness(4);
            b.CornerRadius = new CornerRadius(8);
            b.FontSize = 16;
        }
        b.Click += Cell_Click;
        return b;
    }

    static void Mark(Button b, bool accent = false, bool selected = false, bool red = false, bool dim = false)
    {
        if (accent)
        {
            b.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        }
        else
        {
            b.Background = new SolidColorBrush(Colors.Transparent);
            b.BorderThickness = new Thickness(0);
            if (red) b.Foreground = new SolidColorBrush(Colors.IndianRed);
        }
        if (selected)
        {
            b.BorderBrush = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
            b.BorderThickness = new Thickness(2);
        }
        if (dim && !accent) b.Opacity = 0.45;
    }

    // ---------- interaction ----------
    void Cell_Click(object sender, RoutedEventArgs e)
    {
        var b = (Button)sender;
        switch (_mode)
        {
            case Mode.Days when b.Tag is DateTime d:
                int dir = 0;
                if (PersianDate.Month(d) != _m || PersianDate.Year(d) != _y)   // a dimmed day of a neighbouring month
                {
                    dir = d < PersianDate.ToGregorian(_y, _m, 1) ? -1 : 1;
                    _y = PersianDate.Year(d);
                    _m = PersianDate.Month(d);
                }
                bool doubleClick = d == _lastClickDay && Environment.TickCount64 - _lastClickTick <= GetDoubleClickTime();
                _lastClickDay = d;
                _lastClickTick = doubleClick ? 0 : Environment.TickCount64;
                _selected = d;
                Render(dir, dir != 0);
                if (doubleClick) _ = EditEventAsync(null);
                return;
            case Mode.Months when b.Tag is int m:
                _m = m;
                _mode = Mode.Days;
                break;
            case Mode.Years when b.Tag is int y:
                _y = y;
                _mode = Mode.Months;
                break;
            default:
                return;
        }
        Render(0, true);
    }

    void Title_Click(object sender, RoutedEventArgs e)
    {
        if (_mode == Mode.Days) _mode = Mode.Months;
        else if (_mode == Mode.Months) _mode = Mode.Years;
        else return;
        Render(0, true);
    }

    void Today_Click(object sender, RoutedEventArgs e) => ShowToday(true);
    void Up_Click(object sender, RoutedEventArgs e) => Step(-1);
    void Down_Click(object sender, RoutedEventArgs e) => Step(+1);

    // days: ±month · months: ±year · years: ±decade
    void Step(int dir)
    {
        switch (_mode)
        {
            case Mode.Days:
                _m += dir;
                if (_m > 12) { _m = 1; _y++; }
                if (_m < 1) { _m = 12; _y--; }
                break;
            case Mode.Months:
                _y += dir;
                break;
            default:
                _y += 10 * dir;
                break;
        }
        _y = Math.Clamp(_y, 1, MaxYear);
        Render(dir, true);
    }

    // ---------- keyboard ----------
    // ← → one day · ↑ ↓ one week · PageUp / PageDown one month. In Persian the calendar is right-to-left,
    // so the cell on the right is the previous day.
    void Panel_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (_mode != Mode.Days) return;
        int days = e.Key switch
        {
            Windows.System.VirtualKey.Right => Loc.IsFa ? -1 : 1,
            Windows.System.VirtualKey.Left => Loc.IsFa ? 1 : -1,
            Windows.System.VirtualKey.Up => -7,
            Windows.System.VirtualKey.Down => 7,
            _ => 0
        };
        if (days != 0) { MoveSelection(days); e.Handled = true; }
        else if (e.Key == Windows.System.VirtualKey.PageUp) { ShiftMonth(-1); e.Handled = true; }
        else if (e.Key == Windows.System.VirtualKey.PageDown) { ShiftMonth(+1); e.Handled = true; }
    }

    void MoveSelection(int days)
    {
        var d = _selected.Date.AddDays(days);
        if (!PersianDate.InRange(d) || PersianDate.Year(d) < 1 || PersianDate.Year(d) > MaxYear) return;

        int dir = 0;
        if (PersianDate.Month(d) != _m || PersianDate.Year(d) != _y)   // moved into a neighbouring month
        {
            dir = d < PersianDate.ToGregorian(_y, _m, 1) ? -1 : 1;
            _y = PersianDate.Year(d);
            _m = PersianDate.Month(d);
        }
        _selected = d;
        Render(dir, dir != 0);
        FocusSelected(true);
    }

    void ShiftMonth(int dir)
    {
        int y = _y, m = _m + dir;
        if (m > 12) { m = 1; y++; }
        if (m < 1) { m = 12; y--; }
        if (y < 1 || y > MaxYear) return;

        _y = y;
        _m = m;
        _selected = PersianDate.ToGregorian(y, m, Math.Min(PersianDate.Day(_selected), PersianDate.DaysInMonth(y, m)));
        Render(dir, true);
        FocusSelected(true);
    }

    // the day buttons are rebuilt on every render, so focus goes back to the selected one afterwards
    void FocusSelected(bool keyboard)
    {
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            foreach (var child in ViewGrid.Children)
                if (child is Button { Tag: DateTime d } b && d == _selected.Date)
                {
                    b.Focus(keyboard ? FocusState.Keyboard : FocusState.Programmatic);
                    return;
                }
            Focus(FocusState.Programmatic);
        });
    }

    // a Google sync (on a background thread) or an edit changed the events
    void OnPersonalEventsChanged() => DispatcherQueue.TryEnqueue(() =>
    {
        _ = LoadEventsAsync(_selected.Date);
        _ = LoadDotsAsync(_renderVer);
    });

    // ---------- personal events ----------
    async void AddEvent_Click(object sender, RoutedEventArgs e) => await EditEventAsync(null);

    async void Event_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is EventRow { Source: { IsReadOnly: false, Id: { } id } } && App.PersonalEvents.Get(id) is { } existing)
            await EditEventAsync(existing);
    }

    async Task EditEventAsync(PersonalEvent? existing)
    {
        if (XamlRoot is null) return;
        var outcome = await PersonalEventDialog.ShowAsync(XamlRoot, existing, _selected);
        if (outcome != PersonalEventDialog.Outcome.Cancelled) await LoadEventsAsync(_selected.Date);
    }

    async Task LoadEventsAsync(DateTime day)
    {
        var list = await App.Events.GetEventsAsync(day, day.AddDays(1));
        IReadOnlyList<CalendarItem> occ = PersianDate.InRange(day)
            ? await App.Occasions.GetForDateAsync(day)
            : Array.Empty<CalendarItem>();
        if (day != _selected.Date) return;   // selection changed while loading

        var (holidays, observances) = DayInfo.Split(occ);
        HolidaysList.ItemsSource = holidays;
        ObservancesList.ItemsSource = observances;
        EventsList.ItemsSource = list.Select(x => new EventRow(x)).ToList();
        NoEvents.Visibility = list.Count + holidays.Count + observances.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
