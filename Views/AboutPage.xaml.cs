using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Rooznama.Services;

namespace Rooznama.Views;

public sealed partial class AboutPage : Page
{
    public AboutPage()
    {
        InitializeComponent();

        // the number is forced left-to-right (LRE…PDF) so "0.6.0" / "0.0.0-dev.5" aren't re-ordered inside the RTL line
        VersionText.Text = $"{Loc.T("about.version")} \u202A{PersianDate.Digits(AppInfo.DisplayText)}\u202C";
        ProjectLink.NavigateUri = new Uri(AppInfo.RepoUrl);
        IssuesLink.NavigateUri = new Uri(AppInfo.IssuesUrl);
        FontText.Text = $"{Loc.T("about.font")}: {App.FontSource}";

        if (AppPaths.IsPortable)
        {
            PortableText.Text = Loc.T("about.portable");
            PortableText.Visibility = Visibility.Visible;
        }

        ShowState();
        Loaded += (_, _) =>
        {
            UpdateService.InstallProgress += OnProgress;
            ShowState();   // the download may have moved on while this page was not on screen
        };
        Unloaded += (_, _) => UpdateService.InstallProgress -= OnProgress;
    }

    // the service keeps the state; this page only shows it
    void OnProgress(int percent) => DispatcherQueue.TryEnqueue(() => ShowProgress(percent));

    void ShowProgress(int percent)
    {
        Progress.Visibility = Visibility.Visible;
        Progress.Value = percent;
        CheckStatus.Text = string.Format(Loc.T("upd.installing"), PersianDate.Num(percent));
    }

    void ShowState()
    {
        if (UpdateService.IsInstalling)
        {
            CheckBtn.IsEnabled = InstallLink.IsEnabled = false;
            InstallLink.Visibility = Visibility.Collapsed;
            ShowProgress(UpdateService.Percent);
            return;
        }

        Progress.Visibility = Visibility.Collapsed;
        CheckBtn.IsEnabled = true;
        if (UpdateService.InstallFailed)
        {
            CheckStatus.Text = Loc.T("upd.installfailed");
            if (UpdateService.Available is not null) ShowAvailable(UpdateService.Available);
        }
        else if (UpdateService.Available is { } u) ShowAvailable(u);
    }

    void ShowAvailable(Services.UpdateInfo u)
    {
        CheckStatus.Text = string.Format(Loc.T("upd.available"), u.Tag);
        UpdateLink.Content = Loc.T("upd.download");
        UpdateLink.NavigateUri = new Uri(u.Url);
        UpdateLink.Visibility = Visibility.Visible;
        if (UpdateService.IsInstalled)
        {
            InstallLink.Content = Loc.T("upd.install");
            InstallLink.IsEnabled = true;
            InstallLink.Visibility = Visibility.Visible;
        }
    }

    async void Check_Click(object sender, RoutedEventArgs e)
    {
        InstallLink.Visibility = UpdateLink.Visibility = Visibility.Collapsed;
        if (AppInfo.IsDev)
        {
            CheckStatus.Text = Loc.T("upd.dev");
            return;
        }

        CheckBtn.IsEnabled = false;
        CheckStatus.Text = Loc.T("upd.checking");
        var r = await UpdateService.CheckAsync();
        CheckBtn.IsEnabled = true;

        if (!r.Ok) CheckStatus.Text = Loc.T("upd.failed");
        else if (r.Update is { } u) ShowAvailable(u);
        else CheckStatus.Text = Loc.T("upd.uptodate");
    }

    // on success the app restarts and never comes back here; leaving the page does not stop the download
    async void Install_Click(object sender, RoutedEventArgs e)
    {
        InstallLink.IsEnabled = CheckBtn.IsEnabled = false;
        ShowProgress(0);
        var ok = await UpdateService.InstallAsync();
        if (!ok) ShowState();   // the page may have been left and rebuilt: ShowState reads the failure from the service
    }
}
