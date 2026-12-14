using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Rooznama.Services;

namespace Rooznama.Views;

/// <summary>Add / edit dialog for a personal event. Built in code (no XAML file to keep in sync) and shown on the main window only.</summary>
public static class PersonalEventDialog
{
    public enum Outcome { Cancelled, Saved, Deleted }

    // repeat presets (the order of the combo box)
    const int None = 0, Daily = 1, Weekly = 2, Monthly = 3, Yearly = 4, Custom = 5;

    public static async Task<Outcome> ShowAsync(XamlRoot root, PersonalEvent? existing, DateTime day)
    {
        bool isNew = existing is null;
        var ev = existing?.Clone() ?? new PersonalEvent { IsAllDay = true, Start = day.Date, End = day.Date.AddDays(1) };
        var rule = ev.RecurrenceRule is { IsRepeating: true } r0 ? r0 : null;
        string? colorId = ev.ColorId;

        // ---------- title · emoji · colour ----------
        var title = new TextBox { Text = ev.Title, MaxLength = 200 };
        AlignToLanguage(title);

        var emojiBtn = new Button { Content = new FontIcon { Glyph = "\uE76E", FontSize = 16 }, Width = 36, Height = 32, Padding = new Thickness(0) };
        AppTip.Set(emojiBtn, Loc.T("event.emoji"));
        emojiBtn.Click += (_, _) =>
        {
            title.Focus(FocusState.Programmatic);
            title.DispatcherQueue.TryEnqueue(EmojiPanel.Open);   // after the text box has the focus
        };

        var colorDot = new Ellipse { Width = 18, Height = 18 };
        var colorBtn = new Button { Content = colorDot, Width = 36, Height = 32, Padding = new Thickness(0) };
        AppTip.Set(colorBtn, Loc.T("event.color"));
        var colorFlyout = new Flyout();
        colorBtn.Flyout = colorFlyout;
        var swatches = new VariableSizedWrapGrid { Orientation = Orientation.Horizontal, MaximumRowsOrColumns = 6, ItemWidth = 38, ItemHeight = 38 };
        var checks = new Dictionary<string, FontIcon>();
        void AddSwatch(string? id, string name)
        {
            var check = new FontIcon { Glyph = "\uE73E", FontSize = 14, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White), Visibility = Visibility.Collapsed };
            checks[id ?? ""] = check;
            var b = new Button
            {
                Width = 32, Height = 32, Padding = new Thickness(0), CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(0),
                Background = EventPalette.Brush(id), Content = check
            };
            AppTip.Set(b, name);
            b.Click += (_, _) => { colorId = id; ShowColor(); colorFlyout.Hide(); };
            swatches.Children.Add(b);
        }
        AddSwatch(null, Loc.T("event.color.default"));
        foreach (var c in EventColors.All) AddSwatch(c.Id, Loc.IsFa ? c.Fa : c.En);
        colorFlyout.Content = swatches;
        void ShowColor()
        {
            colorDot.Fill = EventPalette.Brush(colorId);
            foreach (var (id, icon) in checks) icon.Visibility = id == (colorId ?? "") ? Visibility.Visible : Visibility.Collapsed;
        }
        ShowColor();

        // in a right-to-left dialog the last column is the left end: the text box, then the emoji, then the colour
        var titleRow = new Grid { ColumnSpacing = 6 };
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(emojiBtn, 1);
        Grid.SetColumn(colorBtn, 2);
        titleRow.Children.Add(title);
        titleRow.Children.Add(emojiBtn);
        titleRow.Children.Add(colorBtn);

        // ---------- when: a start and an end, each a date and a time (Google's start/end, iCalendar's DTSTART/DTEND) ----------
        var allDay = new CheckBox { Content = Loc.T("event.allday"), IsChecked = ev.IsAllDay };
        // the end of an all-day event is stored as the day after its last day; the box shows the last day itself, as Google does
        var lastDay = ev.IsAllDay ? ev.End.AddDays(-1).Date : ev.End.Date;
        var startDate = new EventDateField(Loc.T("event.start"), ev.Start.Date, stacked: true);
        var endDate = new EventDateField(Loc.T("event.end"), lastDay < ev.Start.Date ? ev.Start.Date : lastDay, stacked: true);

        TimePicker NewTime(TimeSpan t) => new()
        {
            ClockIdentifier = "24HourClock", MinuteIncrement = 5, Time = t, MinWidth = 100, HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var startTime = NewTime(ev.IsAllDay ? new TimeSpan(9, 0, 0) : ev.Start.TimeOfDay);
        var endTime = NewTime(ev.IsAllDay ? new TimeSpan(10, 0, 0) : ev.End.TimeOfDay);

        // two columns side by side, the start first (on the right in the right-to-left dialog)
        var startColumn = new StackPanel { Spacing = 6 };
        startColumn.Children.Add(startDate.Root);
        startColumn.Children.Add(startTime);
        var endColumn = new StackPanel { Spacing = 6 };
        endColumn.Children.Add(endDate.Root);
        endColumn.Children.Add(endTime);
        var times = new Grid { ColumnSpacing = 12 };
        times.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        times.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(endColumn, 1);
        times.Children.Add(startColumn);
        times.Children.Add(endColumn);

        // time zone: a faint line with the zone of the computer (or of the event) and a link that opens the list
        string zoneId = TimeZones.ToIana(string.IsNullOrWhiteSpace(ev.TimeZone) ? TimeZones.LocalId : ev.TimeZone);
        var zoneText = new TextBlock { Opacity = 0.6, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var zoneChange = new HyperlinkButton { Content = Loc.T("event.tz.change"), FontSize = 12, Padding = new Thickness(4, 0, 4, 0) };
        var zoneRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        zoneRow.Children.Add(zoneText);
        zoneRow.Children.Add(zoneChange);
        var zoneList = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, Visibility = Visibility.Collapsed };
        foreach (var z in TimeZoneInfo.GetSystemTimeZones())
            zoneList.Items.Add(new ComboBoxItem { Content = z.DisplayName, Tag = TimeZones.ToIana(z.Id) });
        string ZoneName(string id) => TimeZones.Find(id)?.DisplayName ?? id;
        void ShowZone() => zoneText.Text = $"{Loc.T("event.tz")}: {ZoneName(zoneId)}";
        ShowZone();
        zoneChange.Click += (_, _) =>
        {
            zoneList.SelectedItem = zoneList.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == zoneId);
            zoneList.Visibility = zoneList.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        };
        zoneList.SelectionChanged += (_, _) =>
        {
            if (zoneList.SelectedItem is not ComboBoxItem { Tag: string id }) return;
            zoneId = id;
            ShowZone();
            zoneList.Visibility = Visibility.Collapsed;
        };

        // what the dialog says when the event cannot be saved yet (the Save button stays off until it is put right)
        var warning = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Foreground = Themed("SystemFillColorCriticalBrush", 0xFF)
        };

        DateTime GetStart() => allDay.IsChecked == true ? startDate.Date : startDate.Date + startTime.Time;
        DateTime GetEnd() => allDay.IsChecked == true ? endDate.Date.AddDays(1) : endDate.Date + endTime.Time;
        TimeSpan duration = GetEnd() - GetStart();
        bool titleTouched = false;   // the "write a title" message waits until the person has typed something
        bool syncing = false;   // the end follows the start by code: that is not an edit of the end

        void SetEnd(DateTime e)
        {
            syncing = true;
            try
            {
                if (allDay.IsChecked == true) endDate.Set(e.AddDays(-1));
                else { endDate.Set(e); endTime.Time = e.TimeOfDay; }
            }
            finally { syncing = false; }
        }

        // ---------- repeat ----------
        var preset = new ComboBox { Header = Loc.T("event.repeat"), HorizontalAlignment = HorizontalAlignment.Stretch };
        for (int i = 0; i <= Custom; i++) preset.Items.Add(new ComboBoxItem());
        var basis = new ComboBox { Header = Loc.T("event.repeat.in"), HorizontalAlignment = HorizontalAlignment.Stretch };
        basis.Items.Add(new ComboBoxItem { Content = Loc.T("cal.jalali"), Tag = RecurrenceCalendar.Jalali });
        basis.Items.Add(new ComboBoxItem { Content = Loc.T("cal.hijri"), Tag = RecurrenceCalendar.Hijri });
        basis.Items.Add(new ComboBoxItem { Content = Loc.T("cal.gregorian"), Tag = RecurrenceCalendar.Gregorian });

        var every = new NumberBox { Minimum = 1, Maximum = 999, Value = 1, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, Width = 110 };
        var unit = new ComboBox { MinWidth = 110 };
        foreach (var k in new[] { "unit.day", "unit.week", "unit.month", "unit.year" }) unit.Items.Add(new ComboBoxItem { Tag = k });
        var everyRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        everyRow.Children.Add(new TextBlock { Text = Loc.T("rep.every"), VerticalAlignment = VerticalAlignment.Center });
        everyRow.Children.Add(every);
        everyRow.Children.Add(unit);

        var dayToggles = new List<(ToggleButton Button, DayOfWeek Day)>();
        var weekDays = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var order = Loc.IsFa
            ? new[] { DayOfWeek.Saturday, DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday }
            : new[] { DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday };
        string[] faShort = { "ی", "د", "س", "چ", "پ", "ج", "ش" };   // index = (int)DayOfWeek
        foreach (var d in order)
        {
            var t = new ToggleButton { Content = Loc.IsFa ? faShort[(int)d] : d.ToString()[..1], Width = 38, Height = 34, Padding = new Thickness(0) };
            AppTip.Set(t, PersianDate.WeekdayName(d));
            dayToggles.Add((t, d));
            weekDays.Children.Add(t);
        }
        var weekDaysBox = Labeled(Loc.T("rep.on"), weekDays);

        var pattern = new ComboBox { Header = Loc.T("rep.monthly.pattern"), HorizontalAlignment = HorizontalAlignment.Stretch };
        for (int i = 0; i < 4; i++) pattern.Items.Add(new ComboBoxItem());

        var ends = new ComboBox { Header = Loc.T("rep.ends"), HorizontalAlignment = HorizontalAlignment.Stretch };
        ends.Items.Add(new ComboBoxItem { Content = Loc.T("rep.ends.never") });
        ends.Items.Add(new ComboBoxItem { Content = Loc.T("rep.ends.on") });
        ends.Items.Add(new ComboBoxItem { Content = Loc.T("rep.ends.after") });
        var untilField = new EventDateField(Loc.T("rep.ends.on"), ev.Start.Date.AddMonths(1));
        var count = new NumberBox { Header = Loc.T("rep.times"), Minimum = 1, Maximum = 999, Value = 10, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };

        // ---------- reminders ----------
        var reminderRows = new List<ReminderRow>();
        var reminderPanel = new StackPanel { Spacing = 6 };
        var addReminder = new Button { Content = Loc.T("event.notify.add") };
        var reminderBox = new StackPanel { Spacing = 6 };
        reminderBox.Children.Add(reminderPanel);
        reminderBox.Children.Add(addReminder);

        var notes = new TextBox
        {
            Text = ev.Description ?? "",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 80
        };
        AlignToLanguage(notes);

        var repeatBox = new StackPanel { Spacing = 10 };
        foreach (UIElement c in new UIElement[] { preset, basis, everyRow, weekDaysBox, pattern, ends, untilField.Root, count })
            repeatBox.Children.Add(c);

        var whenBox = new StackPanel { Spacing = 10 };
        foreach (UIElement c in new UIElement[] { allDay, times, zoneRow, zoneList })
            whenBox.Children.Add(c);

        // each part of the event in a box of its own; repeat and notifications fold away when the event has none
        var panel = new StackPanel { Spacing = 10, MinWidth = 440, FlowDirection = Loc.Flow };
        panel.Margin = new Thickness(Loc.IsFa ? 14 : 0, 0, Loc.IsFa ? 0 : 14, 0);   // room for the scroll bar, which is on the left in RTL
        panel.Children.Add(Card("\uE70F", Loc.T("event.title"), titleRow));
        panel.Children.Add(Card("\uE121", Loc.T("event.when"), whenBox));
        panel.Children.Add(Section("\uE8EE", Loc.T("event.repeat"), repeatBox, expanded: rule is not null));
        panel.Children.Add(Section("\uE7ED", Loc.T("event.notify"), reminderBox, expanded: ev.Reminders.Any(x => x.Method == ReminderMethod.Popup)));
        panel.Children.Add(Card("\uE70B", Loc.T("event.notes"), notes));

        // the dialog is taller than a small window, so its content scrolls
        var scroll = new ScrollViewer
        {
            Content = panel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = Math.Max(320, root.Size.Height - 260),
            FlowDirection = Loc.Flow
        };
        // the message sits under the scrolling part so it is always in view
        var body = new StackPanel { Spacing = 8, FlowDirection = Loc.Flow };
        body.Children.Add(scroll);
        body.Children.Add(warning);

        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = Loc.T(isNew ? "event.add" : "event.edit"),
            Content = body,
            PrimaryButtonText = Loc.T("event.save"),
            SecondaryButtonText = isNew ? "" : Loc.T("event.delete"),
            CloseButtonText = Loc.T("event.cancel"),
            DefaultButton = ContentDialogButton.Primary,
            FlowDirection = Loc.Flow,
            FontFamily = (FontFamily)Application.Current.Resources["AppFontFamily"]
        };

        // ---------- helpers that read the controls ----------
        int Pick(ComboBox box) => Math.Max(0, box.SelectedIndex);
        int Int(NumberBox n, int fallback) => double.IsNaN(n.Value) ? fallback : (int)Math.Round(n.Value);
        RecurrenceCalendar Basis() => (basis.SelectedItem as ComboBoxItem)?.Tag is RecurrenceCalendar c ? c : RecurrenceCalendar.Gregorian;

        RecurrenceFrequency Frequency() => Pick(preset) switch
        {
            Daily => RecurrenceFrequency.Daily,
            Weekly => RecurrenceFrequency.Weekly,
            Monthly => RecurrenceFrequency.Monthly,
            Yearly => RecurrenceFrequency.Yearly,
            Custom => Pick(unit) switch
            {
                0 => RecurrenceFrequency.Daily,
                1 => RecurrenceFrequency.Weekly,
                2 => RecurrenceFrequency.Monthly,
                _ => RecurrenceFrequency.Yearly
            },
            _ => RecurrenceFrequency.None
        };

        CalendarFields Fields(RecurrenceCalendar c) => CalendarFieldsFor.Of(c, x => HijriService.Get(x));

        // the day number and the month name of a date in the calendar the rule counts in (Hijri keeps its Arabic digits)
        (string Day, string Month, int DayValue) Describe(DateTime d, RecurrenceCalendar c)
        {
            if (Fields(c)(d) is null) c = RecurrenceCalendar.Gregorian;
            switch (c)
            {
                case RecurrenceCalendar.Jalali:
                    return (PersianDate.Num(PersianDate.Day(d)), PersianDate.MonthName(PersianDate.Month(d)), PersianDate.Day(d));
                case RecurrenceCalendar.Hijri:
                    var h = HijriService.Get(d)!.Value;
                    return (HijriService.Num(h.Day), HijriService.MonthName(h.Month), h.Day);
                default:
                    return (PersianDate.Num(d.Day), CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(d.Month), d.Day);
            }
        }

        string Ordinal(int n) => Loc.T(n < 0 ? "ord.last" : $"ord.{Math.Min(n, 5)}");

        // the labels depend on the date and the calendar, so they are rewritten whenever either changes
        void Relabel()
        {
            var d = startDate.Date;
            var c = Basis();
            var (dayText, monthName, dayValue) = Describe(d, c);
            var wd = PersianDate.WeekdayName(d.DayOfWeek);

            void Set(ComboBox box, int i, string text) { if (box.Items[i] is ComboBoxItem it) it.Content = text; }
            Set(preset, None, Loc.T("rep.none"));
            Set(preset, Daily, Loc.T("rep.daily"));
            Set(preset, Weekly, string.Format(Loc.T("rep.weekly"), wd));
            Set(preset, Monthly, string.Format(Loc.T("rep.monthly"), dayText));
            Set(preset, Yearly, string.Format(Loc.T("rep.yearly"), $"{dayText} {monthName}"));
            Set(preset, Custom, Loc.T("rep.custom"));
            // a ComboBox shows its item's content only when the selection changes, so touch the selection to refresh the text
            int sel = preset.SelectedIndex;
            preset.SelectedIndex = -1;
            preset.SelectedIndex = sel;

            int nth = (dayValue - 1) / 7 + 1;
            int psel = pattern.SelectedIndex;
            Set(pattern, 0, string.Format(Loc.T("rep.m.day"), dayText));
            Set(pattern, 1, Loc.T("rep.m.last"));
            Set(pattern, 2, string.Format(Loc.T("rep.m.nth"), Ordinal(nth), wd));
            Set(pattern, 3, string.Format(Loc.T("rep.m.nth"), Ordinal(-1), wd));
            pattern.SelectedIndex = -1;
            pattern.SelectedIndex = psel < 0 ? 0 : psel;
        }

        void Refresh()
        {
            bool timed = allDay.IsChecked != true;
            startTime.Visibility = endTime.Visibility = zoneRow.Visibility = timed ? Visibility.Visible : Visibility.Collapsed;
            if (!timed) zoneList.Visibility = Visibility.Collapsed;

            int p = Pick(preset);
            bool custom = p == Custom;
            var f = Frequency();
            bool repeating = f != RecurrenceFrequency.None;
            bool calendarMatters = f is RecurrenceFrequency.Monthly or RecurrenceFrequency.Yearly;

            basis.Visibility = calendarMatters ? Visibility.Visible : Visibility.Collapsed;
            everyRow.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
            weekDaysBox.Visibility = custom && f == RecurrenceFrequency.Weekly ? Visibility.Visible : Visibility.Collapsed;
            pattern.Visibility = custom && f == RecurrenceFrequency.Monthly ? Visibility.Visible : Visibility.Collapsed;
            ends.Visibility = repeating ? Visibility.Visible : Visibility.Collapsed;
            untilField.Root.Visibility = repeating && Pick(ends) == 1 ? Visibility.Visible : Visibility.Collapsed;
            count.Visibility = repeating && Pick(ends) == 2 ? Visibility.Visible : Visibility.Collapsed;
            addReminder.Visibility = reminderRows.Count < ReminderPlanner.MaxCount ? Visibility.Visible : Visibility.Collapsed;

            // the first thing that is wrong, in words
            string? problem = null;
            if (string.IsNullOrWhiteSpace(title.Text)) problem = Loc.T("event.err.title");
            else if (GetEnd() <= GetStart()) problem = Loc.T("event.err.end");
            else if (repeating && custom && f == RecurrenceFrequency.Weekly && !dayToggles.Any(t => t.Button.IsChecked == true)) problem = Loc.T("event.err.weekday");
            else if (repeating && Pick(ends) == 1 && untilField.Date < startDate.Date) problem = Loc.T("event.err.until");
            else if (repeating && Pick(ends) == 2 && Int(count, 0) < 1) problem = Loc.T("event.err.count");
            warning.Text = problem ?? "";
            // an empty title is only a gentle hint before anything was typed: the person has not done anything wrong yet
            warning.Visibility = problem is null || (problem == Loc.T("event.err.title") && !titleTouched) ? Visibility.Collapsed : Visibility.Visible;
            bool valid = problem is null;
            dialog.IsPrimaryButtonEnabled = valid;
        }

        // ---------- reminder rows ----------
        void AddRow(int minutes)
        {
            var row = new ReminderRow(allDay.IsChecked == true, minutes);
            row.Changed += Refresh;
            row.Removed += () => { reminderRows.Remove(row); reminderPanel.Children.Remove(row.Root); Refresh(); };
            reminderRows.Add(row);
            reminderPanel.Children.Add(row.Root);
        }
        int DefaultMinutes() => allDay.IsChecked == true ? -540 : 10;   // on the day at 09:00 · 10 minutes before
        addReminder.Click += (_, _) => { AddRow(DefaultMinutes()); Refresh(); };

        bool rowsAreAllDay = ev.IsAllDay;
        foreach (var rem in ev.Reminders.Where(x => x.Method == ReminderMethod.Popup)) AddRow(rem.Minutes);

        // ---------- load the event into the controls ----------
        void LoadRule()
        {
            if (rule is null)
            {
                preset.SelectedIndex = None;
                basis.SelectedIndex = Loc.IsFa ? 0 : 2;
                unit.SelectedIndex = 1;
                pattern.SelectedIndex = 0;
                ends.SelectedIndex = 0;
                foreach (var t in dayToggles) t.Button.IsChecked = t.Day == ev.Start.DayOfWeek;
                return;
            }

            bool simple = rule.Interval <= 1 && rule.Frequency switch
            {
                RecurrenceFrequency.Weekly => rule.WeekDays is { Count: 1 } w && w[0] == ev.Start.DayOfWeek,
                RecurrenceFrequency.Monthly => rule.MonthlyPattern == MonthlyPattern.DayOfMonth,
                _ => true
            };
            preset.SelectedIndex = !simple ? Custom : rule.Frequency switch
            {
                RecurrenceFrequency.Daily => Daily,
                RecurrenceFrequency.Weekly => Weekly,
                RecurrenceFrequency.Monthly => Monthly,
                _ => Yearly
            };
            basis.SelectedItem = basis.Items.OfType<ComboBoxItem>().First(i => (RecurrenceCalendar)i.Tag == rule.Calendar);
            unit.SelectedIndex = (int)rule.Frequency - 1;
            every.Value = rule.Interval;
            pattern.SelectedIndex = (int)rule.MonthlyPattern;
            var chosen = rule.WeekDays is { Count: > 0 } wd ? wd : new List<DayOfWeek> { ev.Start.DayOfWeek };
            foreach (var t in dayToggles) t.Button.IsChecked = chosen.Contains(t.Day);
            ends.SelectedIndex = rule.Count is not null ? 2 : rule.Until is not null ? 1 : 0;
            if (rule.Count is { } n) count.Value = n;
        }
        LoadRule();
        Relabel();
        Refresh();

        title.TextChanged += (_, _) => { titleTouched = true; Refresh(); };
        // like Google: moving the start moves the end with it, so the length of the event stays; editing the end changes the length
        startDate.Changed += () => { if (duration > TimeSpan.Zero) SetEnd(GetStart() + duration); Relabel(); Refresh(); };
        startTime.TimeChanged += (_, _) => { if (!syncing && duration > TimeSpan.Zero) SetEnd(GetStart() + duration); Refresh(); };
        endDate.Changed += () => { duration = GetEnd() - GetStart(); Refresh(); };
        endTime.TimeChanged += (_, _) => { if (!syncing) duration = GetEnd() - GetStart(); Refresh(); };
        untilField.Changed += Refresh;
        allDay.Click += (_, _) =>
        {
            bool nowAllDay = allDay.IsChecked == true;
            if (nowAllDay != rowsAreAllDay)   // the two kinds of reminder are written differently: start again with the default
            {
                rowsAreAllDay = nowAllDay;
                int n = reminderRows.Count;
                reminderRows.Clear();
                reminderPanel.Children.Clear();
                for (int i = 0; i < n; i++) AddRow(DefaultMinutes());
            }
            duration = GetEnd() - GetStart();
            Refresh();
        };
        preset.SelectionChanged += (_, _) => Refresh();
        basis.SelectionChanged += (_, _) => { Relabel(); Refresh(); };
        unit.SelectionChanged += (_, _) => Refresh();
        ends.SelectionChanged += (_, _) => Refresh();
        pattern.SelectionChanged += (_, _) => Refresh();
        every.ValueChanged += (_, _) => Refresh();
        count.ValueChanged += (_, _) => Refresh();
        foreach (var t in dayToggles) { t.Button.Click += (_, _) => Refresh(); }

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Secondary)
            return App.PersonalEvents.Delete(ev.Id) ? Outcome.Deleted : Outcome.Cancelled;
        if (result != ContentDialogResult.Primary) return Outcome.Cancelled;

        // ---------- save ----------
        var eventDay = startDate.Date;
        var firstDay = eventDay;
        RecurrenceRule? newRule = null;
        var freq = Frequency();
        if (freq != RecurrenceFrequency.None)
        {
            bool custom = Pick(preset) == Custom;
            newRule = new RecurrenceRule { Frequency = freq, Interval = custom ? Int(every, 1) : 1 };
            if (freq is RecurrenceFrequency.Monthly or RecurrenceFrequency.Yearly)
            {
                var c = Basis();
                newRule.Calendar = Fields(c)(eventDay) is null ? RecurrenceCalendar.Gregorian : c;   // a day the calendar has no date for
            }
            if (freq == RecurrenceFrequency.Weekly)
            {
                newRule.WeekDays = custom ? dayToggles.Where(t => t.Button.IsChecked == true).Select(t => t.Day).ToList() : new List<DayOfWeek> { eventDay.DayOfWeek };
                // like Google: the event begins on the first chosen weekday
                for (int i = 0; i < 7 && !newRule.WeekDays.Contains(eventDay.DayOfWeek); i++) eventDay = eventDay.AddDays(1);
            }
            if (freq == RecurrenceFrequency.Monthly && custom) newRule.MonthlyPattern = (MonthlyPattern)Pick(pattern);
            if (Pick(ends) == 1) newRule.Until = untilField.Date;
            else if (Pick(ends) == 2) newRule.Count = Int(count, 1);
        }

        ev.Title = title.Text.Trim();
        ev.Description = string.IsNullOrWhiteSpace(notes.Text) ? null : notes.Text.Trim();
        ev.IsAllDay = allDay.IsChecked == true;
        // the start moved to the first chosen weekday (if it had to); the end moves with it
        var shift = eventDay - firstDay;
        ev.Start = GetStart() + shift;
        ev.End = GetEnd() + shift;
        ev.TimeZone = zoneId;
        ev.ColorId = colorId;
        ev.RecurrenceRule = newRule;
        // reminders of other methods (email, from a connected calendar) are not shown here and stay as they are
        ev.Reminders = ev.Reminders.Where(x => x.Method != ReminderMethod.Popup)
            .Concat(reminderRows.Select(x => new EventReminder { Method = ReminderMethod.Popup, Minutes = x.Minutes })).ToList();

        // a failed save is said out loud, with the reason and where to look, instead of closing as if nothing was asked
        string? failure = null;
        try
        {
            if (!App.PersonalEvents.Save(ev))
                failure = App.PersonalEvents.CanWrite
                    ? (Loc.IsFa ? "نوشتن فایل رویدادها ممکن نشد (دسترسی یا قفل بودن فایل)." : "The events file could not be written (permission, or the file is locked).")
                    : (Loc.IsFa ? "فایل رویدادها فقط‌خواندنی است: یا با نسخه‌ی جدیدتری نوشته شده (schemaVersion بزرگ‌تر از ۱) یا خوانده نشده است. فایل را پاک کنید یا schemaVersion را ۱ بگذارید و برنامه را دوباره باز کنید."
                                : "The events file is read-only: it was written by a newer version (schemaVersion above 1) or could not be read. Delete it, or set schemaVersion to 1, and start the app again.");
        }
        catch (Exception ex)
        {
            Log.Write("saving an event failed: " + ex);
            failure = ex.Message;
        }

        if (failure is null) return Outcome.Saved;

        var file = System.IO.Path.Combine(AppPaths.DataDir, "personal-events.json");
        Log.Write($"event not saved: {failure} ({file})");
        await new ContentDialog
        {
            XamlRoot = root,
            Title = Loc.IsFa ? "رویداد ذخیره نشد" : "The event was not saved",
            Content = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
                Text = $"{failure}\n\n{file}\n{Log.FilePath}"
            },
            CloseButtonText = Loc.T("event.cancel"),
            FlowDirection = Loc.Flow,
            FontFamily = (FontFamily)Application.Current.Resources["AppFontFamily"]
        }.ShowAsync();
        return Outcome.Cancelled;
    }

    // In a right-to-left box the text starts on the right by itself, but only when the box itself is right-to-left, which the
    // dialog's direction does not always reach. TextAlignment is left alone on purpose: under RightToLeft "Right" means the
    // opposite side, which is what turned the text to the left before.
    static void AlignToLanguage(TextBox box)
    {
        box.FlowDirection = Loc.Flow;
    }

    static Brush Themed(string key, byte fallbackAlpha) =>
        Application.Current.Resources.TryGetValue(key, out var v) && v is Brush b
            ? b
            : new SolidColorBrush(Windows.UI.Color.FromArgb(fallbackAlpha, 0x80, 0x80, 0x80));

    static StackPanel SectionHeader(string glyph, string text)
    {
        var h = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        h.Children.Add(new FontIcon { Glyph = glyph, FontSize = 14, Opacity = 0.8 });
        h.Children.Add(new TextBlock { Text = text, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        return h;
    }

    static Border Card(string glyph, string title, UIElement content)
    {
        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(SectionHeader(glyph, title));
        body.Children.Add(content);
        return new Border
        {
            Child = body,
            Padding = new Thickness(14),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Background = Themed("CardBackgroundFillColorDefaultBrush", 0x14),
            BorderBrush = Themed("CardStrokeColorDefaultBrush", 0x30)
        };
    }

    static Expander Section(string glyph, string title, UIElement content, bool expanded) => new()
    {
        Header = SectionHeader(glyph, title),
        Content = content,
        IsExpanded = expanded,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        HorizontalContentAlignment = HorizontalAlignment.Stretch
    };

    static StackPanel Labeled(string label, UIElement content)
    {
        var s = new StackPanel { Spacing = 4 };
        s.Children.Add(new TextBlock { Text = label });
        s.Children.Add(content);
        return s;
    }

    /// <summary>
    /// One reminder: "[10] [minutes] before the start", or for an all-day event "[1] [days] before, at [09:00]".
    /// <see cref="Minutes"/> is what is stored (Google's minutes before the start; an all-day start is 00:00).
    /// </summary>
    sealed class ReminderRow
    {
        // the units of the first combo box: minutes per unit, and the largest value (a reminder reaches at most four weeks back)
        static readonly (string Key, int Minutes)[] TimedUnits = { ("unit.minute", 1), ("unit.hour", 60), ("unit.day", 1440), ("unit.week", 10080) };
        static readonly (string Key, int Minutes)[] AllDayUnits = { ("unit.day", 1440), ("unit.week", 10080) };

        readonly (string Key, int Minutes)[] _units;
        readonly bool _allDay;
        readonly NumberBox _number;
        readonly ComboBox _unit;
        readonly TimePicker? _time;

        public Grid Root { get; } = new() { ColumnSpacing = 8, RowSpacing = 6 };
        public event Action? Changed;
        public event Action? Removed;

        public ReminderRow(bool allDay, int minutes)
        {
            _allDay = allDay;
            _units = allDay ? AllDayUnits : TimedUnits;

            int unitIndex, value;
            TimeSpan at = TimeSpan.Zero;
            if (allDay)
            {
                int days = (int)Math.Ceiling(minutes / 1440.0);   // 900 → 1 day before at 09:00 · -540 → on the day at 09:00
                at = TimeSpan.FromMinutes(days * 1440 - minutes);
                unitIndex = days > 0 && days % 7 == 0 ? 1 : 0;
                value = unitIndex == 1 ? days / 7 : days;
                value = Math.Max(0, value);
            }
            else
            {
                unitIndex = minutes > 0 && minutes % 10080 == 0 ? 3 : minutes > 0 && minutes % 1440 == 0 ? 2 : minutes > 0 && minutes % 60 == 0 ? 1 : 0;
                value = minutes / _units[unitIndex].Minutes;
            }

            _number = new NumberBox { Minimum = 0, Value = value, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, Width = 110 };
            _unit = new ComboBox { MinWidth = 110 };
            foreach (var u in _units) _unit.Items.Add(new ComboBoxItem { Content = Loc.T(u.Key) });
            _unit.SelectedIndex = unitIndex;
            LimitNumber();

            var remove = new Button { Content = new FontIcon { Glyph = "\uE711", FontSize = 12 }, Width = 32, Height = 32, Padding = new Thickness(0) };
            AppTip.Set(remove, Loc.T("event.notify.remove"));
            remove.Click += (_, _) => Removed?.Invoke();

            for (int i = 0; i < 4; i++) Root.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 2 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var before = new TextBlock { Text = Loc.T("event.notify.before"), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_unit, 1);
            Grid.SetColumn(before, 2);
            Grid.SetColumn(remove, 3);
            Root.Children.Add(_number);
            Root.Children.Add(_unit);
            Root.Children.Add(before);
            Root.Children.Add(remove);

            if (allDay)
            {
                _time = new TimePicker { Header = Loc.T("event.notify.at"), ClockIdentifier = "24HourClock", MinuteIncrement = 5, Time = at, MinWidth = 100 };
                Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(_time, 1);
                Grid.SetColumnSpan(_time, 2);
                Root.Children.Add(_time);
                _time.TimeChanged += (_, _) => Changed?.Invoke();
            }

            _number.ValueChanged += (_, _) => Changed?.Invoke();
            _unit.SelectionChanged += (_, _) => { LimitNumber(); Changed?.Invoke(); };
        }

        // at most four weeks before the start
        void LimitNumber()
        {
            int unitMinutes = _units[Math.Max(0, _unit.SelectedIndex)].Minutes;
            _number.Maximum = ReminderPlanner.MaxMinutes / unitMinutes;
            if (!double.IsNaN(_number.Value) && _number.Value > _number.Maximum) _number.Value = _number.Maximum;
        }

        public int Minutes
        {
            get
            {
                int value = double.IsNaN(_number.Value) ? 0 : (int)Math.Round(_number.Value);
                int minutes = value * _units[Math.Max(0, _unit.SelectedIndex)].Minutes;
                if (_allDay && _time is not null) minutes -= (int)_time.Time.TotalMinutes;
                return Math.Clamp(minutes, _allDay ? ReminderPlanner.MinAllDayMinutes : 0, ReminderPlanner.MaxMinutes);
            }
        }
    }
}
