using System.Text.Json;
using Microsoft.Win32;

namespace Rooznama.Services;

public sealed class AppSettings
{
    public bool ShowGregorianInTooltip { get; set; } = true;
    public string IconColor { get; set; } = "#0078D7";
    public bool AutoHide { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public bool CalendarCollapsed { get; set; }
    public string Language { get; set; } = "fa";          // fa | en
    public string FontName { get; set; } = "Vazirmatn";   // Vazirmatn | Tahoma
    public string Theme { get; set; } = "auto";           // auto | light | dark
    public bool CustomTooltip { get; set; } = true;       // own right-to-left tray tooltip instead of the system one
    public bool CheckUpdates { get; set; } = true;
    public DateTime LastUpdateCheckUtc { get; set; }
    public string LastNotifiedVersion { get; set; } = "";
    public string HijriSource { get; set; } = "ut";       // ut (Tehran University Calendar Center) | umalqura; umalqura also fills any day ut has no data for
    public bool ShowHijriInTooltip { get; set; } = true;  // Hijri date in the day hover text and the tray tooltip
    public bool ShowHijriInCells { get; set; } = true;    // small Hijri day in the large calendar's cells
    public bool ShowWeekNumbers { get; set; } = true;     // week-of-year column in the large calendar
    public bool EventNotifications { get; set; } = true;  // tray notification when a reminder of an event is due
    public DateTime LastReminderCheck { get; set; }       // local time up to which reminders have been handled (so none repeats or is lost across restarts)
    public bool GoogleEnabled { get; set; }               // experimental: show the events of the user's Google calendars (read-only)
    public string GoogleAccount { get; set; } = "";       // the signed-in Google account, as Settings shows it
    public List<string> GoogleCalendarIds { get; set; } = new();   // the Google calendars the user chose to show
    public DateTime GoogleLastSyncUtc { get; set; }       // when a sync last finished without errors

    static string FilePath => Path.Combine(AppPaths.DataDir, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch (Exception ex)
        {
            // keep the damaged file for a look instead of overwriting it with the defaults at the next save
            Log.Write("settings could not be read, using defaults: " + ex.Message);
            try { File.Copy(FilePath, FilePath + ".bad", true); } catch { }
        }
        return new();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public void ApplyStartup()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
            if (key is null) return;
            if (StartWithWindows && Environment.ProcessPath is { } exe)
                key.SetValue("Rooznama", $"\"{exe}\"");
            else
                key.DeleteValue("Rooznama", false);
        }
        catch { }
    }
}
