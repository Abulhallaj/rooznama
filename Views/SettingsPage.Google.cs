using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Rooznama.Services;

namespace Rooznama.Views;

// The "Connected calendars (experimental)" card of the settings page. All the work is done by GoogleSyncService; this only shows its state.
public sealed partial class SettingsPage
{
    bool _googleLoading;
    string _calendarsKey = "";

    void InitGoogle()
    {
        GoogleSwitch.IsOn = App.Settings.GoogleEnabled;
        Loaded += (_, _) =>
        {
            GoogleSyncService.StatusChanged -= UpdateGoogle;   // never twice, however often the page is shown
            GoogleSyncService.StatusChanged += UpdateGoogle;
            UpdateGoogle();
            _ = GoogleSyncService.EnsureCalendarsAsync();
        };
        Unloaded += (_, _) => GoogleSyncService.StatusChanged -= UpdateGoogle;
    }

    void Google_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Settings.GoogleEnabled = GoogleSwitch.IsOn;
        App.Settings.Save();
        GoogleSyncService.SettingsChanged();
        UpdateGoogle();
    }

    async void GoogleConnect_Click(object sender, RoutedEventArgs e) => await GoogleSyncService.ConnectAsync();
    void GoogleCancel_Click(object sender, RoutedEventArgs e) => GoogleSyncService.CancelConnect();
    void GoogleSync_Click(object sender, RoutedEventArgs e) => GoogleSyncService.SyncNow();
    async void GoogleDisconnect_Click(object sender, RoutedEventArgs e) => await GoogleSyncService.DisconnectAsync();

    void UpdateGoogle()
    {
        bool on = App.Settings.GoogleEnabled;
        GooglePanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (!on) return;

        var state = GoogleSyncService.State;
        bool signedIn = state is GoogleSyncState.Idle or GoogleSyncState.Syncing or GoogleSyncState.Offline or GoogleSyncState.Error;
        var account = App.Settings.GoogleAccount;

        GoogleAccountText.Text = signedIn && account.Length > 0 ? string.Format(Loc.T("g.account"), account) : "";
        GoogleAccountText.Visibility = GoogleAccountText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        GoogleStatusText.Text = StatusText(state);

        GoogleConnectBtn.Visibility = state is GoogleSyncState.NotConnected or GoogleSyncState.AuthRequired ? Visibility.Visible : Visibility.Collapsed;
        GoogleConnectBtn.Content = Loc.T(state == GoogleSyncState.AuthRequired ? "g.reconnect" : "g.connect");
        GoogleCancelBtn.Visibility = state == GoogleSyncState.Connecting ? Visibility.Visible : Visibility.Collapsed;
        GoogleSyncBtn.Visibility = signedIn ? Visibility.Visible : Visibility.Collapsed;
        GoogleSyncBtn.IsEnabled = state != GoogleSyncState.Syncing;
        GoogleDisconnectBtn.Visibility = signedIn || state == GoogleSyncState.AuthRequired ? Visibility.Visible : Visibility.Collapsed;

        BuildCalendars(signedIn);
    }

    static string StatusText(GoogleSyncState state)
    {
        switch (state)
        {
            case GoogleSyncState.NoClientFile:
                return GoogleSyncService.ClientProblem is { } problem
                    ? string.Format(Loc.T("g.st.badclient"), problem)
                    : string.Format(Loc.T("g.st.noclient"), GoogleSyncService.ClientFolder);
            case GoogleSyncState.NotConnected:
                return GoogleSyncService.LastError is { } why ? Loc.T("g.st.notconnected") + " " + why : Loc.T("g.st.notconnected");
            case GoogleSyncState.Connecting: return Loc.T("g.st.connecting");
            case GoogleSyncState.Syncing: return Loc.T("g.st.syncing");
            case GoogleSyncState.AuthRequired: return Loc.T("g.st.auth");
            case GoogleSyncState.Offline: return Loc.T("g.st.offline");
            case GoogleSyncState.Error: return string.Format(Loc.T("g.st.error"), GoogleSyncService.LastError);
            case GoogleSyncState.Idle:
                var last = GoogleSyncService.LastSuccessLocal;
                return string.Format(Loc.T("g.st.ok"), last is { } t ? When(t) : Loc.T("g.st.never"));
            default: return "";
        }
    }

    // the date in the calendar of the interface language, then the time
    static string When(DateTime t) => Loc.IsFa
        ? PersianDate.Numeric(t) + " " + PersianDate.Digits(t.ToString("HH:mm"))
        : t.ToString("yyyy-MM-dd HH:mm");

    // One check box per calendar. The list is rebuilt only when the calendars themselves change, never because a box was ticked
    // (that would take the box away from under the user's finger); the ticks belong to the user.
    void BuildCalendars(bool signedIn)
    {
        var list = signedIn ? GoogleSyncService.Calendars : Array.Empty<RemoteCalendarInfo>();
        GoogleCalendarsBox.Visibility = list.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        var key = string.Join("|", list.Select(c => c.Id + "/" + c.DisplayName + "/" + c.BackgroundColor));
        if (key == _calendarsKey) return;
        _calendarsKey = key;

        var chosen = App.Settings.GoogleCalendarIds.ToHashSet();
        _googleLoading = true;
        GoogleCalendarsPanel.Children.Clear();
        foreach (var calendar in list)
        {
            var swatch = new Rectangle
            {
                Width = 12, Height = 12, RadiusX = 3, RadiusY = 3, VerticalAlignment = VerticalAlignment.Center,
                Fill = EventPalette.TryHex(calendar.BackgroundColor, out var color) ? new SolidColorBrush(color) : EventPalette.Brush(null),
            };
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            content.Children.Add(swatch);
            content.Children.Add(new TextBlock { Text = calendar.DisplayName, VerticalAlignment = VerticalAlignment.Center });

            var box = new CheckBox { Content = content, IsChecked = chosen.Contains(calendar.Id), Tag = calendar.Id };
            box.Checked += Calendar_Toggled;
            box.Unchecked += Calendar_Toggled;
            GoogleCalendarsPanel.Children.Add(box);
        }
        _googleLoading = false;
    }

    void Calendar_Toggled(object sender, RoutedEventArgs e)
    {
        if (_googleLoading) return;
        var ids = GoogleCalendarsPanel.Children.OfType<CheckBox>().Where(b => b.IsChecked == true).Select(b => (string)b.Tag).ToList();
        GoogleSyncService.SetSelected(ids);
    }
}
