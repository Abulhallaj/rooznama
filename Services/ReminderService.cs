using Microsoft.UI.Dispatching;

namespace Rooznama.Services;

/// <summary>
/// Shows a tray notification when a reminder of an event comes due. It reads the events through App.Events, so reminders of a
/// future Google provider work without a change. A timer looks every 30 seconds at the time since the last look
/// (<see cref="AppSettings.LastReminderCheck"/>, kept across restarts), so a reminder fires once, and one that came due while the
/// computer slept or the app was closed is still shown when the event has not ended yet.
/// </summary>
public static class ReminderService
{
    static readonly TimeSpan Tick = TimeSpan.FromSeconds(30);
    static readonly TimeSpan MaxCatchUp = TimeSpan.FromHours(36);

    static DispatcherQueueTimer? _timer;   // kept in a field so it is not collected
    static DateTime _lastCheck;
    static DateTime _lastSaved;
    static bool _busy;

    public static void Start()
    {
        var now = DateTime.Now;
        var saved = App.Settings.LastReminderCheck;
        _lastCheck = saved == default || saved > now ? now : (now - saved > MaxCatchUp ? now - MaxCatchUp : saved);

        var timer = _timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        timer.Interval = Tick;
        timer.IsRepeating = true;
        timer.Tick += (_, _) => _ = CheckAsync();
        timer.Start();
        Log.Write($"reminders started (notifications {(App.Settings.EventNotifications ? "on" : "off")}, checked up to {_lastCheck:yyyy-MM-dd HH:mm:ss})");
        _ = CheckAsync();
    }

    /// <summary>Remembers where the check stopped (called on exit too).</summary>
    public static void Save()
    {
        App.Settings.LastReminderCheck = _lastCheck;
        App.Settings.Save();
        _lastSaved = DateTime.Now;
    }

    static async Task CheckAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var now = DateTime.Now;
            if (now < _lastCheck) _lastCheck = now;   // the clock was set back

            var due = new List<DueReminder>();
            if (App.Settings.EventNotifications)
            {
                // reminders reach up to four weeks ahead; "on the day" ones of an all-day event fire after its start
                var events = await App.Events.GetEventsAsync(_lastCheck.AddDays(-1), now.AddMinutes(ReminderPlanner.MaxMinutes + 1440));
                var candidates = events
                    .Where(e => e.Reminders.Count > 0)
                    .Select(e => new ReminderCandidate($"{e.Source}:{e.Id}", e.Title, e.Start, e.End, e.IsAllDay, e.Reminders));
                due = ReminderPlanner.Due(candidates, _lastCheck, now);
            }

            _lastCheck = now;
            foreach (var d in due) Log.Write($"reminder due: {d.Event.Title} (event {d.Event.Start:yyyy-MM-dd HH:mm}, {d.Reminder.Minutes} min before, was due {d.At:HH:mm:ss})");
            if (due.Count > 0) Show(due, now);
            if (due.Count > 0 || now - _lastSaved > TimeSpan.FromMinutes(5)) Save();
        }
        catch (Exception ex)
        {
            Log.Write("reminders: " + ex.Message);
        }
        finally { _busy = false; }
    }

    static void Show(List<DueReminder> due, DateTime now)
    {
        string title, text;
        if (due.Count == 1)
        {
            title = due[0].Event.Title;
            text = When(due[0].Event, now);
        }
        else
        {
            title = string.Format(Loc.T("event.notify.many"), PersianDate.Num(due.Count));
            text = string.Join("\n", due.Take(4).Select(d => $"{d.Event.Title} · {When(d.Event, now)}"));
        }
        bool toast = ToastService.Show(title, text);
        if (!toast) App.Tray.Notify(title, text, () => App.ShowShell("calendar"));
        Log.Write($"reminder shown ({(toast ? "toast" : "tray balloon")}): {title} | {text.Replace('\n', ' ')}");
    }

    /// <summary>"in 10 minutes · 14:30", "Today", "Tomorrow", or the date.</summary>
    public static string When(ReminderCandidate e, DateTime now)
    {
        if (e.IsAllDay)
        {
            int days = (e.Start.Date - now.Date).Days;
            return days == 0 ? Loc.T("event.when.today") : days == 1 ? Loc.T("event.when.tomorrow") : PersianDate.Full(e.Start);
        }

        var time = PersianDate.Digits($"{e.Start:HH:mm}");
        var left = e.Start - now;
        if (left < TimeSpan.Zero) return $"{Loc.T("event.when.started")} · {time}";
        if (left < TimeSpan.FromMinutes(1)) return $"{Loc.T("event.when.now")} · {time}";

        string rel;
        if (left.TotalMinutes < 60) rel = Amount((int)Math.Round(left.TotalMinutes), "unit.minute");
        else if (left.TotalHours < 24) rel = Amount((int)Math.Round(left.TotalHours), "unit.hour");
        else rel = Amount((int)Math.Round(left.TotalDays), "unit.day");
        var day = e.Start.Date == now.Date ? "" : " · " + PersianDate.Full(e.Start);
        return $"{string.Format(Loc.T("event.when.in"), rel)} · {time}{day}";
    }

    static string Amount(int n, string key) => $"{PersianDate.Num(n)} {RecurrenceText.Unit(n, key)}";
}
