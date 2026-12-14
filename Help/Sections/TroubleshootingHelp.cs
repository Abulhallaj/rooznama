namespace Rooznama.Help;

public sealed class TroubleshootingHelp : HelpSection
{
    public override string Id => "troubleshooting";
    public override int Order => 90;
    public override (string Fa, string En) Title => ("رفع اشکال و پرسش‌ها", "Troubleshooting and questions");

    public override (string Fa, string En) Body => (
        """
        - **آیکون را نمی‌بینم:** در ویندوز ۱۱ آیکون ممکن است داخل «آیکون‌های پنهان» باشد. آن را به نوار وظیفه بکشید.
        - **زبان، فونت یا تم عوض نشد:** این‌ها بعد از «راه‌اندازی مجدد» (در همان بخش تنظیمات) اعمال می‌شوند.
        - **تاریخ قمری یک روز با جای دیگری فرق دارد:** در تنظیمات، «منبع تاریخ قمری» را روی «مرکز تقویم دانشگاه تهران (رسمی ایران)» بگذارید. برای روزهایی که این منبع داده ندارد (از ۲۰ مارس ۲۰۲۷ به بعد) ام‌القری به‌کار می‌رود و ممکن است یک روز فرق کند.
        - **برای سال‌های بعد از ۱۴۰۵ فقط بعضی مناسبت‌ها را می‌بینم:** داده‌ی سالانه‌ی مناسبت‌ها تا پایان ۱۴۰۵ است. بعد از آن فقط مناسبت‌های ثابت (۱۰ تعطیلی شمسی، ۱۷ تعطیلی قمری و ۴ مناسبت میلادی) نشان داده می‌شوند و تعطیلات قمری برچسب «تقریبی» می‌گیرند.
        - **ستون شماره‌ی هفته را نمی‌بینم:** فقط در تقویم اصلی است و با «نمایش شماره هفته در تقویم» در تنظیمات (بخش «تقویم») روشن می‌شود.
        - **فلش‌های صفحه‌کلید در تقویم اصلی کار نمی‌کنند:** یک بار روی تقویم کلیک کنید تا صفحه‌کلید به آن برسد.
        - **تنظیمات و گزارش کجا ذخیره می‌شود؟** در پوشه‌ی `%AppData%\Rooznama`. اگر فایل `portable.flag` کنار برنامه باشد (حالت پرتابل)، در پوشه‌ی `data` کنار برنامه. فایل `rooznama.log` همان‌جاست.
        - **نسخه جدید آمده ولی اطلاع نمی‌دهد:** در صفحه‌ی «درباره» «بررسی اکنون» را بزنید. نسخه‌ی پایدار نسخه‌های پیش‌انتشار (Pre-release) را اعلام نمی‌کند؛ نسخه‌ی بتا آن‌ها را هم می‌بیند.
        - **دانلود به‌روزرسانی را رها کردم، چه می‌شود؟** دانلود ادامه می‌یابد و می‌توانید به صفحه‌ی «درباره» برگردید تا پیشرفتش را ببینید. اگر ناموفق باشد از آیکون Tray پیام می‌آید.
        - **برنامه باز نمی‌شود:** اگر پنجره‌ی اصلی باز می‌شود یعنی برنامه از قبل اجرا بوده است. اگر پیام «در حال اجراست اما پاسخ نمی‌دهد» آمد، آن را از Task Manager ببندید. اگر پیام «شروع نشد» آمد، علت و مسیر فایل `rooznama.log` در همان پیام است.
        - **پیام «حالت امن» آمد:** برنامه چند بار پشت‌سرهم هنگام شروع بسته شده است. در این حالت اعلان رویدادها و بررسی به‌روزرسانی خاموش است. اگر برنامه چند دقیقه بدون مشکل کار کند، دفعه‌ی بعد عادی باز می‌شود؛ وگرنه فایل `rooznama.log` را بررسی کنید.
        - **مشکل یا پیشنهادی دارم:** در صفحه‌ی «درباره» گزینه‌ی «گزارش مشکل یا پیشنهاد» را بزنید.
        """,
        """
        - **I cannot see the icon:** on Windows 11 the icon may be in the hidden icons. Drag it onto the taskbar.
        - **The language, font or theme did not change:** they apply after "Restart" (in the same part of Settings).
        - **The Hijri date differs by a day from another source:** in Settings set "Hijri date source" to "Tehran University Calendar Center (official Iran)". For the days that source has no data for (from 20 March 2027 on) Umm al-Qura is used and can differ by a day.
        - **For the years after 1405 I see only some occasions:** the yearly occasion data ends with 1405. After that only the fixed occasions are shown (10 Shamsi holidays, 17 Hijri holidays and 4 Gregorian observances) and Hijri holidays get the label "approximate".
        - **I do not see the week-number column:** it exists only in the main calendar and is turned on with "Show the week number in the calendar" in Settings (section "Calendar").
        - **The arrow keys do nothing in the main calendar:** click the calendar once so that the keyboard reaches it.
        - **Where are the settings and the log stored?** In the folder `%AppData%\Rooznama`. If a file `portable.flag` sits next to the app (portable mode), in the folder `data` next to the app. The file `rooznama.log` is there too.
        - **A new version came out but I was not told:** on the About page press "Check now". A stable version does not announce pre-releases; a beta version sees them too.
        - **I left the page while an update was downloading:** the download goes on, and you can return to the About page to see its progress. If it fails a message comes from the tray icon.
        - **The app does not open:** if the main window opens, the app was already running. If you get "already running but not answering", end it in Task Manager. If you get "could not start", the reason and the path of `rooznama.log` are in that message.
        - **I got a "safe mode" message:** the app closed with an error several times in a row while starting. In this mode event notifications and the update check are off. If it then runs for a few minutes without a problem the next start is normal; otherwise look at `rooznama.log`.
        - **I have a problem or a suggestion:** on the About page use "Report an issue / suggest".
        """);
}
