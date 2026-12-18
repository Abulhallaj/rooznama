# Changelog

All notable changes to **Rooznama (روزنما)** are documented here.
Format based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/); versions follow [Semantic Versioning](https://semver.org/).

## Unreleased
### Fixed
- A `personal-events.json` written by a newer version is now recognised by its `schemaVersion` before anything else is read. Before, a value this version did not know (a new member of an enum, say) made the file look damaged and it was moved away as `.bad`.

## [0.12.0] - 2026-12-14
### Added (personal event)
- **Personal events** in the main calendar: add, edit and delete (all-day or timed, with notes). They are stored in `personal-events.json` next to `settings.json` (atomic writes; a damaged file is kept as `.bad`; a file from a newer version is never overwritten).
- **Colour and emoji.** Two buttons at the end of the title box: an emoji button (opens the Windows emoji panel; the emoji becomes part of the title, as it is in Google) and a coloured circle with the 11 Google Calendar event colours. The colour is drawn as a dot (up to three) on the day's cell in the main calendar and as a faint background of the event in the day's list (`MainCalendarMetrics.EventDot*`).
- **Date box** shows the date in the calendar of the interface (Shamsi in Persian) with the Gregorian date fainter beside it, and opens a calendar of the same kind; the stored date is still Gregorian.
- **Start and end time side by side** (start on the right in Persian).
- **Repeat like Google Calendar:** does not repeat, daily, weekly, monthly, annually or custom (every N days/weeks/months/years, weekdays, "day N / last day / Nth weekday / last weekday" of the month, ends never / on a date / after N times). Monthly and annual rules count in the Shamsi, Hijri or Gregorian calendar. This replaces the old "repeat every year" check box.
- **Notifications:** up to five per event (minutes, hours, days or weeks before the start; for an all-day event a number of days before at a chosen time). `ReminderService` shows a tray notification at the time (click opens the calendar); a reminder that came due while the app was closed or the computer asleep is shown on return if the event has not ended. New setting **Notify when an event reminder is due** (Settings > Calendar).
- Help: new topic "Personal events"; the main calendar and settings topics are updated.
- Tests for the rules (days, counts, end dates, monthly patterns, Shamsi and Hijri), the RRULE conversion both ways, the reminders and the colours.

### Added (more)
- **Event dialog in boxes:** title, time, repeat, notifications and notes each in a box of their own; repeat and notifications fold away when the event has none; the dialog scrolls when the window is small.
- **Our own date picker** (`DateBox` / `DatePanel`) replaces the system's CalendarDatePicker in the event dialog and the converter: days of the month, a list of the months in the order of the calendar (Farvardin first, Muharram first, January first), a list of years, "today", the Persian weekday letters, and in the event dialog tabs to switch between Shamsi, Hijri (Umm al-Qura) and Gregorian. It opens on the chosen day every time. Weeks start on Saturday (Shamsi), Sunday (Hijri) or Monday (Gregorian) (`PickerCalendars`).
- **Start and end each have a date and a time** (Google's `start`/`end`, iCalendar's DTSTART/DTEND), so an event can last several days; the end follows the start when it moves; a message under the dialog says why Save is off (end before start, no title, no weekday, ...).
- **Time zone** of an event: a faint line with the zone of the computer and a "Change" link. It is stored as an IANA id (`TimeZones`), times are kept on the clock of the event's zone and shown on the clock of the computer.
- The title and notes boxes are right-to-left in Persian (the direction is set on the boxes themselves).
- **Double-click a day** in the main calendar opens "add event" for it.
- **About page:** "Check now", the result, "Download and install" and a progress bar (moved from Settings).
- **Single instance, said aloud:** a second start asks the running copy to show its window; if it does not answer within 5 seconds a message says so. A start that fails shows the reason and the log path instead of vanishing. After 3 failed starts within 10 minutes the app starts in **safe mode** (no event notifications, no update check) and says so.
- `settings.json` that cannot be read is kept as `settings.json.bad` before the defaults are used.

### Changed
- Repeat rules are stored in the event as `recurrenceRule` (the file is still schema 1: nothing of this was released). The anchor of a rule (weekday, day of the month, month and day of the year) is not stored; it is always the event's start, as in an RRULE.
- The update download belongs to the service (`UpdateService.InstallAsync()` has no callback): it goes on when the page is left and its progress is shown again when the page is opened. A failure also shows a tray message.
- All tooltips made in code get the direction and the font of the app (`AppTip`); the navigation pane gets the font too.

### Fixed
- The Hijri date of the pickers is the Hijri date of the app (the source chosen in the settings), so today is the same day everywhere; the Hijri picker used Umm al-Qura's days under another source and showed today one day off, with the wrong weekday.
- A double click on the tray icon opens the main window instead of opening and closing the small calendar.
- The title/arrows of the date picker follow the Windows 11 calendar (the title at the start, up and down triangles at the end).
- The custom tray tooltip also shows the Hijri date (when "Hijri date in the tooltip" is on).
- Event reminders are shown as real Windows notifications (`ToastService`, Windows App SDK) and kept in the notification centre; the tray balloon is only the fallback. Every reminder, and the reason when a notification cannot be shown, is written to `rooznama.log`.
- The Velopack Desktop shortcut that appeared after an update is removed again (and a release can leave it out with `vpk pack --shortcuts StartMenuRoot`).

### Google Calendar readiness
- Every field maps one to one: `colorId` is Google's id ("1".."11"); `reminders` are `reminders.overrides` (method and minutes before the start); `PersonalEvent.Rrule` gives the RRULE for any Gregorian rule (`UNTIL` as a date for all-day events and in UTC for timed ones) and `RecurrenceRule.FromRrule` reads one, refusing what the app cannot express so that event can stay read-only.
- **Shamsi and Hijri monthly or yearly rules**, which Google cannot hold, go as one event with an `RDATE` list of the Gregorian days (`PersonalEvent.Rdate`, five years or so, made again at every sync) and with the rule itself in `extendedProperties.private["rooznamaRule"]` (`PersonalEvent.RuleProperty`, read back with `RecurrenceRule.FromProperty`). To check when the provider is written: Google's limits on the size of extended properties and on the length of an RDATE list.
- The reminder service reads `CalendarEvent.Reminders` from `App.Events`, so events of a Google provider get notifications without a change.
- To check as well: an all-day reminder on the day itself is stored as negative minutes (09:00 on the day = -540); if the API rejects that, the provider has to convert it.

## [0.11.0] - 2026-11-29
### Added
- **In-place updates with Velopack.** Settings > Updates: **Download and install** downloads only the changed files (delta packages) from the GitHub release and restarts the app. The automatic check and its switch work as before; the notification still opens the release page.
- **First-run hint after installing:** a tray notification says the app runs in the system tray. On Windows 11, if the icon landed in the hidden area, the notification says so and a click opens the taskbar settings ("Other system tray icons") to keep it visible. Nothing is changed automatically.
- A beta version (for example `0.11.0-beta.1`) also follows pre-releases. A stable version follows stable releases only.

### Changed
- **The version is calculated by MinVer from the git tags** (`v0.11.0` -> `0.11.0`; commits after it -> `0.11.1-dev.0.<commits>`), so local and CI builds show exactly which commit they come from (the About page and the log add the short commit hash only on development builds, i.e. not on an installed or portable release). `IsDev` now means "not installed by Velopack". Needs `fetch-depth: 0` in CI (already set).
- **The installer and its Start menu / Desktop shortcuts use the main icon** (`packaging/AppIcon.ico`, built from `AppIcon.png`) instead of the small tray/taskbar icon `Rooznama.ico`, which stays as the window and exe icon.
- **Installer and portable ZIP are built by Velopack** (`vpk pack`, one channel per architecture: `win-x64`, `win-x86`) instead of Inno Setup. The file names of the four downloads stay the same. Uninstalling removes the "Start with Windows" entry.
- **Portable mode:** `portable.flag` and the `data` folder now sit in the extracted `Rooznama` folder next to `Update.exe`, one level above the exe, because the `current` folder is replaced on every update. A flag next to the exe (plain publish folder) still works.
- The release workflow marks tags with a suffix (`v0.11.0-beta.1`) as pre-releases.

### Notes
- This is the first Velopack release: versions installed with the old Inno Setup installer or extracted from an old portable ZIP do not update in place. Install the new version once by hand (uninstall the old one first); from then on updates are automatic. For portable, copy the old `data` folder into the new `Rooznama` folder.
- The installer is now one-click (Velopack): no wizard, installs for the current user into `%LocalAppData%\Rooznama`. The README and every release's notes say so; use the portable ZIP or `Setup.exe --installto <folder>` for another location.
- The `installer` folder (Inno Setup script) is no longer used and can be deleted.

## [0.10.0] - 2026-11-23
### Added
- **In-app help**: a Help page with expandable topics and a search box (Persian and English), opened from the navigation, the tray menu or the **F1** key. Topics: getting started, the small calendar, the main calendar, keys, holidays and occasions, Hijri date, the date converter, settings and troubleshooting. Each topic is one small class in `Help/Sections`.
- Tests for the help markup, the topics and the search.

### Changed
- The About item uses an info icon, since the question mark now belongs to Help.

## [0.9.0] - 2026-11-21
### Added
- **Fixed occasions per calendar**: `calendar/rules/fixed-jalali.json` (existing), new `fixed-hijri.json` (the 17 official religious holidays; `day: -1` is the last day of the month) and `fixed-gregorian.json` (New Year's Day, 8 March, 21 September, Christmas). Rules fill in wherever the yearly dataset has nothing, for example Nowruz and the religious holidays of 1406 onwards; Hijri dates that did not come from the official data are labelled *approximate*. The yearly dataset always wins and nothing is listed twice. See `calendar/RULES.md`.
- **Rules vs. dataset comparison** (`CalendarRuleAudit`, run by the tests): for every year the official Hijri data covers, all fixed rules agree with the dataset. The only differences are in 1384, where the dataset places Arbaeen and Eid al-Adha one day before the official qamari date.
- **Week numbers** in the main calendar, in a column in front of the first (Saturday) column, by the Iranian rule (the week with 1 Farvardin is week 1). Turn it off in Settings.
- **Arrow-key navigation** in the main calendar: arrow keys move the selected day (←/→ one day, ↑/↓ one week, in the direction of the right-to-left grid; the next or previous month opens by itself), PageUp/PageDown change the month.
- **Holiday background** in the main calendar: holidays get a light red tile that is readable on the light and the dark theme.
- Tests for the fixed rules, their link to the dataset, the occasion merge, the audit and the week numbers.

### Changed
- **The main calendar and the tray flyout are separate controls.** `MainCalendarView` (new) is the main calendar page and carries the new features; `CalendarPanel` is now the flyout only and looks and behaves as before. The sizes, weights and places of the Shamsi, Gregorian and Hijri numbers in the main calendar's cells are plain constants in `Views/MainCalendarMetrics.cs`.
- Occasions come from `CalendarOccasionService` (yearly dataset + fixed rules), so the flyout also shows the fixed occasions of years without dataset.
- `calendar/schema.json` describes the rule calendars, `aliases` and `day: -1`.

## [0.8.2] - 2026-11-20
Version 0.8.1 was not released; its changes are included in 0.8.2.

### Changed
- **Converter:** the Hijri date is now chosen with a date picker, like the Shamsi and Gregorian ones (it replaces the year, month and day boxes). The picker counts days by Umm al-Qura but is set so that it shows the date of the selected Hijri source, which keeps it in agreement with the rest of the app; the line under it always gives the exact date. An official 30th day in a month that Umm al-Qura counts as 29 days is shown only in that line.

## [0.8.0] - 2026-11-11
### Added
- **Hijri (qamari) dates.** Shown in the day hover text and the tray tooltip (Settings: "Show the Hijri date in tooltips") and as a small day in the large calendar's cells, with the month name on the 1st (Settings: "Show the Hijri day in calendar cells"). Hijri numbers use **Arabic digits** (٠١٢٣…), not Persian ones.
- **Hijri source choice** in Settings > Calendar: *Tehran University Calendar Center* (official Iranian dates, `calendar/hijri/ut.json`) or *Umm al-Qura* (`UmAlQuraCalendar`). **Umm al-Qura is used automatically for any day the selected source does not cover**, so every date always has a Hijri date. `calendar/sources/extract-hijri-anchors.mjs` builds the official data from the Tehran University yearly calendars; it ships with 12 verified Jalali years (1384, 1391, 1393, 1395, 1397-1401, 1403-1405). Years whose text fails the checks are skipped, and five unreadable rows were repaired where the neighbouring Hijri days force the value (`repairedDays`). Adding a year only needs its `Calendar-<year>.norm.txt` and a re-run.
- **Hijri in the converter**: convert between Shamsi, Gregorian and Hijri dates; the Hijri date follows the selected source.
- Tests for the Hijri sources, the shipped data and the Hijri-to-Gregorian lookup.

### Changed
- The build output ships only the Persian and English language folders (`SatelliteResourceLanguages`, plus a clean-up of the `*.mui` and `*.resources.dll` folders the Windows App SDK leaves after build and publish).

### Notes
- Hijri dates after the last official calendar (currently 20 March 2027) come from Umm al-Qura and can differ from Iran's official calendar by a day.

## [0.7.0] - 2026-11-03
### Added
- **Official holidays and observances** (Jalali years 1383-1405) from the bundled calendar dataset, based on FarsiUI's calendar data (credited in `THIRD-PARTY-NOTICES.md`). Holiday days turn red in the calendar, hovering a day lists its occasions, and the area under the calendar shows the selected day's holidays and observances separately. Works fully offline; the data ships in the `calendar` folder next to the exe.
- `CalendarEventService` (loads and caches each year asynchronously; missing years, malformed JSON and unsupported schema versions are logged and skipped) and a `tests/Rooznama.Tests` xunit project.

## [0.6.2] - 2026-11-01
### Fixed
- **Tray day number not updating after manual date change.** The number stayed stale when the manually date change occured. Besides the earlier midnight timer and watchdog, the app now also listens for suspend/resume notifications (including Modern Standby), session unlock/connect and clock changes, and runs a thread-pool heartbeat that detects a long gap between beats; every one of these events refreshes the icon and re-arms the timers. All events are written to the log (`rooznama.log`).

### Docs
- **Readme updated with screenshots

## [0.6.1] - 2026-10-30
### Fixed
- A small empty system tooltip box appeared over or under the custom tray tooltip; the icon is now registered without a system tip when the custom tooltip is on.
- About page version display

### Changed
- Build workflow triggers on version tags

## [0.6.0] - 2026-10-29
### Added
- **Four release downloads** from CI, all self-contained (no .NET or Windows App SDK installation needed): portable ZIP and installer, each for 64-bit (x64) and 32-bit (x86).
- **Installer** (Inno Setup): per-user by default (no admin rights), Start menu entry, optional desktop icon, clean uninstall (also removes the "start with Windows" entry).
- **Portable mode**: a `portable.flag` file next to the exe (included in the portable ZIPs) keeps settings and the log in `.\data` instead of `%AppData%`.
- **Update check**: the app periodically reads the latest GitHub release (at most once a day), shows a tray notification once per new version, and the About and Settings pages show the update with a download link. It can be turned off in Settings and has a "Check now" button. Only the latest release is read; no personal data or usage statistics are sent.
- **Support page** in the side menu with a button linking to https://www.coffeete.ir/abulhallaj, plus a link to star the project; `.github/FUNDING.yml` adds GitHub's Sponsor button.
- **Project and issue links** on the About page.
- **Custom right-to-left tooltip** for the tray icon (themed, shows the Shamsi date and optionally the Gregorian date); it can be switched back to the system tooltip in Settings.
- Settings: "Check for updates automatically", "Custom tooltip", and a "Check now" button.

### Changed
- The app version is no longer hard-coded: CI builds with the version taken from the git tag (`v0.6.0` → `0.6.0`), so the About page and the update check always match the GitHub release. Local builds show `0.0.0-dev`.
- The project no longer pins `x64`: the platform follows the runtime identifier, so `win-x86` and `win-x64` builds both work.
- Settings page: related options are grouped in a grid inside three cards (appearance, tray icon and calendar, updates).
- The release workflow builds both architectures in a matrix and attaches all four files to the GitHub Release when a `v*` tag is pushed.
- "Start with Windows" re-writes the startup entry on every launch, so it keeps working after the exe is moved or updated.

### Fixed
- **Tray day number not updating after a long sleep or hibernate.** The number stayed stale when the PC was resumed days later. Besides the earlier midnight timer and watchdog, the app now also listens for suspend/resume notifications (including Modern Standby), session unlock/connect and clock changes, and runs a thread-pool heartbeat that detects a long gap between beats; every one of these events refreshes the icon and re-arms the timers. All events are written to the log (`rooznama.log`).
- Tray tooltip not being right-to-left (see "Custom right-to-left tooltip").

## [0.5.0] - Initial release

First public version: a Shamsi (Jalali) calendar for the Windows system tray, built with .NET 8 and WinUI 3 (Windows App SDK 1.7).

### Added
- Tray icon showing the Shamsi day number (Persian digits, largest size that fits), tooltip with Shamsi and Gregorian dates, native right-to-left, dark-mode-aware menu, single-instance protection.
- Calendar flyout: borderless acrylic window with rounded corners and an animated slide/fade; header with today's date and a collapse arrow; day, month and year views (click the title); up/down arrows with a sliding grid; dimmed days of adjacent months; Gregorian date on hover.
- Main window: large calendar with the Gregorian day beside each day and a Today button; Shamsi ↔ Gregorian converter with two linked date pickers; settings; about.
- Settings: language (Persian default, English), font (Vazirmatn, Tahoma), theme (automatic, light, dark), icon color, Gregorian date in the tooltip, close on focus loss, start with Windows.
- Extension points: `ICalendarEventProvider` (events list; Google Calendar later) and `DayInfo.Lines()` (Hijri/lunar dates and occasions).
- Diagnostic log and application icon.

### Known limitations
- Language, font and theme changes need a restart.
- The dark tray menu relies on undocumented `uxtheme.dll` entry points.
- Loading fonts from the app folder in an unpackaged WinUI 3 app can be unreliable; installing Vazirmatn on Windows is the most reliable option.
- Dates use .NET's arithmetic `PersianCalendar`, which can differ from the official calendar in some years.
- Holidays and occasions exist for Jalali years 1383-1405 only. They are matched to days with .NET's `PersianCalendar`, so on days where it disagrees with the official calendar the occasion can land one day off.

### Planned
- Hijri/lunar dates in the day tooltip.
- Google Calendar integration.
