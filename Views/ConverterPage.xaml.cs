using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Rooznama.Services;
using Windows.ApplicationModel.DataTransfer;

namespace Rooznama.Views;

public sealed partial class ConverterPage : Page
{
    // The Shamsi and the Gregorian picker hold the same Gregorian DateTimeOffset; they only differ in how they display it.
    // The Hijri picker counts months and days by Umm al-Qura, so it holds the day whose Umm al-Qura date has the same year, month
    // and day as the Hijri date of the selected source: it then shows the date the rest of the app shows.
    bool _sync;
    static readonly UmAlQuraHijriSource UmAlQura = new();
    static readonly HijriProvider UmAlQuraOnly = new(() => HijriProvider.UmAlQuraId, UtHijriSource.Empty);

    // the three date boxes (our own, see DateBox): each shows its calendar and offers only that calendar
    readonly DateBox FaPicker = new(PickerKind.Jalali, allowSwitch: false);
    readonly DateBox GPicker = new(PickerKind.Gregorian, allowSwitch: false);
    readonly DateBox HPicker = new(PickerKind.Hijri, allowSwitch: false);

    public ConverterPage()
    {
        InitializeComponent();
        FaHost.Content = FaPicker;
        GHost.Content = GPicker;
        HHost.Content = HPicker;
        FaPicker.DateChanged += Fa_DateChanged;
        GPicker.DateChanged += G_DateChanged;
        HPicker.DateChanged += H_DateChanged;

        var min = new DateTimeOffset(new DateTime(1900, 1, 1));
        var max = new DateTimeOffset(new DateTime(2200, 12, 31));
        HPicker.MinDate = new DateTimeOffset(new DateTime(1900, 5, 1));      // what Umm al-Qura can count
        HPicker.MaxDate = new DateTimeOffset(new DateTime(2077, 11, 16));
        FaPicker.MinDate = GPicker.MinDate = min;
        FaPicker.MaxDate = GPicker.MaxDate = max;

        var today = new DateTimeOffset(DateTime.Today);
        FaPicker.Date = today;
        GPicker.Date = today;
        UpdateTexts();
    }

    void Fa_DateChanged(DateBox sender, DateTimeOffset? date) => Mirror(date, GPicker);
    void G_DateChanged(DateBox sender, DateTimeOffset? date) => Mirror(date, FaPicker);

    void Mirror(DateTimeOffset? date, DateBox other)
    {
        if (_sync) return;
        _sync = true;
        try { if (other.Date != date) other.Date = date; }
        finally { _sync = false; }
        UpdateTexts();
    }

    // the Hijri box holds the real day and counts it as the app does (the chosen source), like the other two
    void H_DateChanged(DateBox sender, DateTimeOffset? chosen)
    {
        if (_sync || chosen is not { } picked) return;
        var day = picked.Date;
        if (day < GPicker.MinDate.Date || day > GPicker.MaxDate.Date)
        {
            HNum.Text = Loc.T("conv.hijri.invalid");
            return;
        }

        _sync = true;
        try
        {
            var date = new DateTimeOffset(day);
            GPicker.Date = date;
            FaPicker.Date = date;
        }
        finally { _sync = false; }
        UpdateTexts(updateHijriPicker: false);
    }

    void ShowInHijriPicker(DateTime day)
    {
        if (day < HPicker.MinDate.Date || day > HPicker.MaxDate.Date) return;
        _sync = true;
        try { HPicker.Date = new DateTimeOffset(day); }
        finally { _sync = false; }
    }

    void UpdateTexts(bool updateHijriPicker = true)
    {
        if (GPicker.Date is { } d)
        {
            var day = d.Date;
            FaNum.Text = PersianDate.Numeric(day);
            GNum.Text = day.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
            if (HijriService.Get(day) is { } h)
            {
                HNum.Text = HijriService.Digits($"{h.Year:0000}/{h.Month:00}/{h.Day:00}");   // Arabic digits
                if (updateHijriPicker) ShowInHijriPicker(day);
            }
            else HNum.Text = Loc.T("conv.hijri.none");
        }
        else
        {
            FaNum.Text = GNum.Text = HNum.Text = "";
        }
    }

    static void Copy(string text)
    {
        var dp = new DataPackage();
        dp.SetText(text);
        Clipboard.SetContent(dp);
    }

    void CopyFa_Click(object sender, RoutedEventArgs e) => Copy(FaNum.Text);
    void CopyG_Click(object sender, RoutedEventArgs e) => Copy(GNum.Text);
    void CopyH_Click(object sender, RoutedEventArgs e) => Copy(HNum.Text);
}
