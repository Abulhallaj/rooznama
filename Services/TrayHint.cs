using Microsoft.UI.Dispatching;
using Microsoft.Win32;

namespace Rooznama.Services;

/// <summary>
/// First run after install: the app has no window, so say where it lives and, on Windows 11, how to keep its icon
/// visible if Windows put it in the hidden (^) area. Only informs; it never changes the user's taskbar settings.
/// </summary>
public static class TrayHint
{
    static DispatcherQueueTimer? _timer;   // kept in a field so it is not collected before it fires

    public static void ShowOnFirstRun()
    {
        // Explorer registers a new tray icon (and its settings key) a moment after it is added
        var timer = _timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(4);
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            var hidden = IsInOverflow();
            // clicking the balloon opens Settings > Personalization > Taskbar, where "Other system tray icons" is
            App.Tray.Notify(Loc.T("app.name"), Loc.T(hidden ? "tray.hint.hidden" : "tray.hint.shown"),
                hidden ? "ms-settings:taskbar" : null);
        };
        timer.Start();
    }

    // Windows 11 keeps one key per tray icon: HKCU\Control Panel\NotifyIconSettings\<id> with ExecutablePath and
    // IsPromoted (1 = always shown, otherwise it is in the overflow area). Undocumented; on Windows 10 or when the
    // key is not found this returns false and only the plain hint is shown.
    static bool IsInOverflow()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe is null) return false;

            using var root = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings");
            if (root is null) return false;

            foreach (var name in root.GetSubKeyNames())
            {
                using var key = root.OpenSubKey(name);
                if (key?.GetValue("ExecutablePath") is not string path || !SamePath(path, exe)) continue;
                return key.GetValue("IsPromoted") is not int promoted || promoted != 1;
            }
        }
        catch { }
        return false;
    }

    // the stored path may start with a known-folder id: "{GUID}\Rooznama\current\Rooznama.exe"
    static bool SamePath(string stored, string exe)
    {
        if (string.Equals(stored, exe, StringComparison.OrdinalIgnoreCase)) return true;
        var i = stored.IndexOf("}\\", StringComparison.Ordinal);
        return stored.StartsWith('{') && i > 0 && exe.EndsWith(stored[(i + 1)..], StringComparison.OrdinalIgnoreCase);
    }
}
