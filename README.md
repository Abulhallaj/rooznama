<div align="center">

<img src="Assets/AppIcon.png" width="128" alt="Rooznama icon"/>

# روزنما · Rooznama

**تقویم شمسی سبک برای system tray ویندوز**
*A lightweight Shamsi (Jalali) calendar for the Windows system tray*

[![build](https://github.com/Abulhallaj/rooznama/actions/workflows/build.yml/badge.svg)](https://github.com/Abulhallaj/rooznama/actions/workflows/build.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![GitHub Downloads (all assets, all releases)](https://img.shields.io/github/downloads/abulhallaj/rooznama/total)

[فارسی](#فارسی) · [English](#english) · [Changelog](CHANGELOG.md)

</div>


## اسکرین‌شات‌ها

| صفحه اصلی تقویم | صفحه جهنده تقویم |
|:---:|:---:|
| ![صفحه اصلی برنامه](docs/screenshots/Rooznama_CalendarWindow.png) | ![صفحه جهنده تقویم](docs/screenshots/Rooznama_FlyoutWindow.png) |

---

## فارسی

> وضعیت: در حال توسعه. هنوز روی همه نسخه‌های ویندوز آزمایش نشده است.

روزنما روز شمسی را به‌صورت عدد روی آیکون tray نشان می‌دهد؛ با نگه‌داشتن ماوس تاریخ دقیق شمسی و میلادی دیده می‌شود و با کلیک یک تقویم شمسی شبیه تقویم ویندوز ۱۱ باز می‌شود.

### امکانات
- آیکون tray با عدد روز شمسی (رنگ قابل تنظیم) و tooltip شمسی و میلادی
- تقویم بازشونده کنار tray: پس‌زمینه acrylic، انیمیشن، نمای روز / ماه / سال، روزهای ماه قبل و بعد به‌صورت کم‌رنگ، و تاریخ میلادی با هاور روی هر روز
- پنجره اصلی: تقویم بزرگ با روز میلادی کنار هر روز، مبدل تاریخ شمسی ↔ میلادی، تنظیمات، درباره
- فارسی (پیش‌فرض) و انگلیسی، فونت وزیرمتن، تم خودکار / روشن / تیره
- تعطیلات رسمی و مناسبت‌ها (۱۳۸۳ تا ۱۴۰۵، آفلاین؛ داده‌ها بر پایه‌ی سایت رسمی مرکز تقویم دانشگاه تهران. ساختار رویدادها از [تقویم FarsiUI](https://farsiui.ir/calendar)) وام گرفته شده است.
- تاریخ قمری (با ارقام عربی) از تقویم رسمی مرکز تقویم دانشگاه تهران یا ام‌القری (قابل انتخاب در تنظیمات)؛ تبدیل تاریخ شمسی، میلادی و قمری در صفحه تبدیل
- مناسبت‌های ثابت هر تقویم (شمسی، قمری، میلادی) برای سال‌های بعد از ۱۴۰۵؛ شماره هفته و حرکت با کلیدهای جهت‌دار و زمینه قرمز تعطیلی در تقویم اصلی (تقویم کوچک نوار وظیفه بدون تغییر)
- رویدادهای شخصی (تمام‌روز یا ساعت‌دار، با رنگ و ایموجی، تکرار روزانه/هفتگی/ماهانه/سالانه/سفارشی بر اساس تقویم شمسی، قمری یا میلادی، و اعلان قبل از شروع) و، آزمایشی و به‌طور پیش‌فرض خاموش، همگام‌سازی دو‌طرفه با Google Calendar (از تنظیمات ← امکانات آزمایشی؛ با OAuth client خودتان؛ راهنما در پایین)
- اجرا با ویندوز (اختیاری)

### دانلود
از بخش [Releases](https://github.com/Abulhallaj/rooznama/releases) یکی از چهار فایل را بگیرید (همه بدون نیاز به نصب .NET یا چیز دیگری کار می‌کنند):

| | پرتابل (ZIP) | نصبی (Setup) |
|---|---|---|
| ویندوز ۶۴ بیتی | `Rooznama-<نسخه>-portable-x64.zip` | `Rooznama-<نسخه>-setup-x64.exe` |
| ویندوز ۳۲ بیتی | `Rooznama-<نسخه>-portable-x86.zip` | `Rooznama-<نسخه>-setup-x86.exe` |

- **پرتابل:** ZIP را در هر پوشه‌ای باز کنید و `Rooznama.exe` را اجرا کنید. تنظیمات و لاگ در پوشه `data` کنار برنامه می‌مانند.
- **نصبی:** بدون نیاز به دسترسی ادمین برای کاربر جاری نصب می‌شود و میانبر Start و حذف تمیز دارد.
- آیکون در system tray ظاهر می‌شود (در ویندوز ۱۱ ممکن است داخل overflow باشد؛ به نوار بکشیدش).

### به‌روزرسانی
برنامه به‌صورت دوره‌ای (حداکثر روزی یک بار) آخرین نسخه را از GitHub می‌خواند و در صورت وجود نسخه جدید اعلان می‌دهد. فقط آخرین نسخه خوانده می‌شود و هیچ اطلاعات شخصی یا آماری ارسال نمی‌شود. از تنظیمات قابل خاموش‌کردن است.
«دکمه‌ی «بررسی اکنون» و «دانلود و نصب» در صفحه‌ی «درباره» است؛ دانلود با رفتن به صفحه‌ی دیگر قطع نمی‌شود.»

### حمایت
روزنما رایگان و متن‌باز است. اگر برایتان مفید بود، می‌توانید از [این لینک](https://www.coffeete.ir/abulhallaj) حمایت کنید (اختیاری است).

### ساخت از سورس
پیش‌نیاز: ویندوز ۱۰ نسخه ۱۸۰۹ یا بالاتر، [.NET 8 SDK](https://dotnet.microsoft.com/download)، و ترجیحاً Visual Studio 2022 با workload «.NET desktop development».

```powershell
git clone https://github.com/Abulhallaj/rooznama.git
cd rooznama
dotnet run
# نسخه خودکفا (۶۴ بیتی؛ برای ۳۲ بیتی win-x86 و -p:PlatformTarget=x86):
dotnet publish -c Release -r win-x64 --self-contained -p:WindowsAppSDKSelfContained=true -o publish
```

اگر بعد از جایگزینی فایل‌ها خطای `XamlCompiler` دیدید، پوشه‌های `bin` و `obj` را پاک کنید.

### فونت وزیرمتن
فایل‌های [Vazirmatn](https://github.com/rastikerdar/vazirmatn) (`Vazirmatn-Regular.ttf` و `Vazirmatn-Bold.ttf` و `OFL.txt`) در `Assets/Fonts` قرار دارند، به منظور اطمینان بیشتر می توانید آنها را نصب کنید. در صفحه «درباره» فونتِ اعمال‌شده دیده می‌شود. بدون آنها، از Segoe UI استفاده می‌شود.

### داده‌ها و لاگ
- نصبی: `%AppData%\Rooznama\settings.json` و `rooznama.log`
- پرتابل: پوشه `data` کنار برنامه

### نقشه راه
اتصال به Google Calendar، به‌روزرسانی آنلاین داده‌های مناسبت‌ها.

---

## English

> Status: early development. Not yet tested on every Windows build.

Rooznama shows the Shamsi (Jalali) day number on a system-tray icon. Hover for the exact Shamsi and Gregorian date; click for a Windows 11–style Shamsi calendar flyout.

### Features
- Tray icon with the Shamsi day number (configurable color) and a Shamsi + Gregorian tooltip
- Calendar flyout next to the tray: acrylic background, animations, day / month / year views, dimmed days of adjacent months, Gregorian date on hover
- Main window: large calendar with the Gregorian day beside each day, Shamsi ↔ Gregorian converter, settings, about
- Persian (default) and English, Vazirmatn font, automatic / light / dark theme
- Official holidays and observances for 1383–1405, offline (data based on the [FarsiUI calendar](https://farsiui.ir/calendar))
- Hijri dates (Arabic digits) from the official Tehran University calendars or Umm al-Qura, selectable in Settings; Shamsi, Gregorian and Hijri conversion
- Fixed occasions per calendar (Shamsi, Hijri, Gregorian) fill in for years after 1405; week numbers, arrow-key navigation and a light red holiday background in the main calendar (the tray flyout is unchanged)
- Personal events (all-day or timed, with colour and emoji, daily/weekly/monthly/yearly/custom repeat by the Shamsi, Hijri or Gregorian calendar, and notifications before the start) and, experimental and off by default, two-way Google Calendar sync (Settings > Experimental features; needs your own Google Cloud OAuth client, see below)
- Optional start with Windows

### Download
Get one of the four files from [Releases](https://github.com/Abulhallaj/rooznama/releases). All of them are self-contained: no .NET or other prerequisites to install.

| | Portable (ZIP) | Installer |
|---|---|---|
| Windows 64-bit | `Rooznama-<version>-portable-x64.zip` | `Rooznama-<version>-setup-x64.exe` |
| Windows 32-bit | `Rooznama-<version>-portable-x86.zip` | `Rooznama-<version>-setup-x86.exe` |

- **Portable:** extract anywhere and run `Rooznama.exe`. Settings and the log stay in the `data` folder in the extracted `Rooznama` folder.
- **Installer:** **one-click, no wizard.** Running `Setup.exe` installs immediately and without asking anything: for the current user only (no admin rights), into `%LocalAppData%\Rooznama`, with Start menu and Desktop shortcuts, and then starts the app. On the first run a tray notification says where the icon is (on Windows 11, if it landed in the hidden area, clicking the notification opens the taskbar settings to keep it visible). Rooznama has no window at startup, so look for its icon in the system tray. To choose another folder use the portable ZIP, or run `Setup.exe --installto "D:\Apps\Rooznama"`. Uninstall from Windows Settings > Apps.
- Both update themselves in place (see Updates). Versions older than the first Velopack release have to be replaced once by hand.
- The icon appears in the system tray (on Windows 11 it may be in the overflow area — drag it to the bar).

### Updates
The app periodically (at most once a day) checks the GitHub releases and shows a notification when a newer version exists. On the About page, **Check now** and **Download and install** download only the files that changed (delta packages, via [Velopack](https://velopack.io)) and restart the app. No personal data or usage statistics are sent. The automatic check can be turned off in Settings. A stable version follows stable releases only; a beta version (for example `0.11.0-beta.1`) also follows pre-releases.

### Support
Rooznama is free and open source. If it's useful to you, you can [support it here](https://www.coffeete.ir/abulhallaj) (optional).

### Build from source
Requirements: Windows 10 1809+ (best on Windows 11), [.NET 8 SDK](https://dotnet.microsoft.com/download), preferably Visual Studio 2022 with the ".NET desktop development" workload.

```powershell
git clone https://github.com/Abulhallaj/rooznama.git
cd rooznama
dotnet run
# self-contained build (64-bit; for 32-bit use win-x86 and -p:PlatformTarget=x86):
dotnet publish -c Release -r win-x64 --self-contained -p:WindowsAppSDKSelfContained=true -o publish
```

If you get `XamlCompiler` errors after replacing files, delete the `bin` and `obj` folders.

### Vazirmatn font
Put [Vazirmatn](https://github.com/rastikerdar/vazirmatn) (`Vazirmatn-Regular.ttf`, `Vazirmatn-Bold.ttf`, `OFL.txt`) in `Assets/Fonts`, or install the font on Windows (the most reliable option). The About page shows the font string that was applied. Without it the app falls back to Segoe UI.

### Data and logs
- Installed: `%AppData%\Rooznama\settings.json` and `rooznama.log`
- Portable: the `data` folder in the extracted `Rooznama` folder (next to `Update.exe`)

### Project layout
```
App.xaml(.cs)            app startup, theme, font, single instance
FlyoutWindow             tray calendar flyout
ShellWindow              main window (navigation)
Views/                   CalendarPanel, CalendarPage, ConverterPage, SettingsPage, SupportPage, AboutPage
Services/                TrayService (Shell_NotifyIcon), PersianDate, Loc (fa/en), AppSettings,
                         UpdateService, AppInfo, AppPaths, DayInfo, CalendarEvents (provider hook),
                         CalendarEventService + CalendarEventModels (holidays/observances),
                         HijriService + HijriSources, CalendarRules + CalendarOccasions (fixed rules, merge, audit), WeekNumbers,
                         PersonalEvents + Recurrence + Reminders + ReminderService + EventColors + PersonalEventProvider, Google* (sign-in, API client, sync, scheduler), Log
calendar/                bundled holidays, observances, fixed rules and Hijri data (JSON, copied next to the exe); see calendar/RULES.md
tests/                   xunit tests for the calendar data service
TipWindow                right-to-left tray tooltip
Assets/                  icons, fonts
```

### Roadmap
Google Calendar integration, online updates of the occasions data.

### License
[MIT](LICENSE). Third-party components: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
