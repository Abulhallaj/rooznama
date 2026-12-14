using Microsoft.UI.Dispatching;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;

namespace Rooznama.Services;

/// <summary>
/// Real Windows notifications (the ones that slide in, wait in the notification centre and can be turned off per app in
/// Settings > System > Notifications), made with the Windows App SDK. The tray balloon is only the fallback: it is the old
/// mechanism, which Windows may hide (Focus assist, presentation mode) and does not keep in the notification centre.
/// Everything is written to the log, so "no notification" can be explained.
/// </summary>
internal static class ToastService
{
    static bool _ready;

    public static void Init(DispatcherQueue ui, Action onClick)
    {
        try
        {
            var manager = AppNotificationManager.Default;
            // the click arrives on a background thread
            manager.NotificationInvoked += (_, _) => ui.TryEnqueue(() => onClick());
            manager.Register();
            _ready = true;
            Log.Write($"toast notifications registered (setting: {manager.Setting})");
        }
        catch (Exception ex)
        {
            Log.Write("toast notifications are not available, tray balloons will be used: " + ex.Message);
        }
    }

    /// <summary>true when Windows accepted the notification; false means the caller should use the tray balloon.</summary>
    public static bool Show(string title, string text)
    {
        if (!_ready) return false;
        try
        {
            var manager = AppNotificationManager.Default;
            if (manager.Setting != AppNotificationSetting.Enabled)
            {
                Log.Write($"toast notifications are off for this app ({manager.Setting}); using the tray balloon");
                return false;
            }
            manager.Show(new AppNotificationBuilder().AddText(title).AddText(text).BuildNotification());
            return true;
        }
        catch (Exception ex)
        {
            Log.Write("showing a toast failed, using the tray balloon: " + ex.Message);
            return false;
        }
    }
}
