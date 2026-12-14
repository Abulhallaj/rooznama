namespace Rooznama.Help;

public sealed class PersonalEventsHelp : HelpSection
{
    public override string Id => "personal-events";
    public override int Order => 32;
    public override (string Fa, string En) Title => ("رویدادهای شخصی", "Personal events");

    public override (string Fa, string En) Body => (
        """
        رویدادهای شخصی فقط در تقویم اصلی ساخته و ویرایش می‌شوند. روی یک روز **دابل‌کلیک** کنید، یا آن را انتخاب کنید و «افزودن رویداد» را بزنید، یا روی رویدادی که زیر تقویم نوشته شده کلیک کنید تا ویرایش شود. رویدادها در فایل personal-events.json کنار settings.json ذخیره می‌شوند.

        ## عنوان، ایموجی و رنگ
        - در انتهای کادر عنوان دو دکمه هست: **ایموجی** پنل ایموجی ویندوز را باز می‌کند و ایموجی انتخاب‌شده در عنوان نوشته می‌شود؛ **دایره‌ی رنگی** یکی از ۱۱ رنگ رویداد را (مثل Google Calendar) انتخاب می‌کند.
        - رنگ رویداد در تقویم اصلی به‌صورت نقطه‌ی کوچک روی خانه‌ی روز و به‌صورت زمینه‌ی کم‌رنگ در فهرست رویدادهای آن روز دیده می‌شود. اگر رنگی انتخاب نکنید رنگ پیش‌فرض (آبی) استفاده می‌شود.

        ## تاریخ و ساعت
        - **شروع** و **پایان** هر کدام تاریخ و ساعت دارند (مثل Google Calendar)، پس رویداد می‌تواند چند روز طول بکشد. شروع سمت راست است و پایان سمت چپ (در حالت فارسی).
        - تاریخ به تقویم رابط نوشته می‌شود (شمسی در حالت فارسی) و تاریخ میلادی همان روز کم‌رنگ‌تر زیرش است. کلیک روی آن تقویمی باز می‌کند که بالایش می‌توانید بین **شمسی، قمری و میلادی** جابه‌جا شوید؛ ماه‌ها از اولین تا آخرین ماه همان تقویم چیده شده‌اند و هر بار که باز شود روی روز انتخاب‌شده است. ذخیره‌ی داخلی همیشه میلادی است.
        - با جابه‌جا کردن شروع، پایان هم همراهش می‌رود و طول رویداد حفظ می‌شود. «همه روز» ساعت‌ها را برمی‌دارد.
        - اگر پایان قبل از شروع باشد، دکمه‌ی ذخیره خاموش می‌ماند و دلیلش زیر دیالوگ نوشته می‌شود.
        - **منطقه‌ی زمانی** (برای رویداد ساعت‌دار) کم‌رنگ زیر ساعت‌هاست و پیش‌فرضش منطقه‌ی همین کامپیوتر است؛ «تغییر» فهرست را باز می‌کند. ساعت رویداد در منطقه‌ی خودش حساب می‌شود و در تقویم و اعلان‌ها به ساعت این کامپیوتر برمی‌گردد.

        ## تکرار
        - گزینه‌ها: تکرار نمی‌شود، هر روز، هر هفته، هر ماه، هر سال و **سفارشی**. روزِ هفته، روزِ ماه و ماه و روزِ سال همیشه از تاریخ خود رویداد گرفته می‌شود.
        - در حالت **سفارشی** می‌توانید فاصله را بدهید («هر ۲ هفته»)، روزهای هفته را انتخاب کنید، و برای ماهانه بین «روز N ماه»، «آخرین روز ماه»، «اولین/دومین/… شنبه‌ی ماه» و «آخرین شنبه‌ی ماه» یکی را بردارید.
        - برای تکرار ماهانه و سالانه **بر اساس تقویم** را انتخاب کنید: شمسی، قمری یا میلادی. «هر سال ۱ فروردین» یعنی تقویم شمسی؛ «هر سال ۱۰ محرم» یعنی تقویم قمری.
        - **پایان تکرار:** هرگز، در یک تاریخ مشخص، یا بعد از چند بار.

        ## اعلان‌ها
        - «افزودن اعلان» یک اعلان تازه می‌گذارد (تا ۵ تا). برای رویداد ساعت‌دار: چند دقیقه، ساعت، روز یا هفته **قبل از شروع** (تا ۴ هفته). برای رویداد همه‌روز: چند روز قبل در ساعتی که می‌دهید؛ «۰ روز» یعنی همان روز.
        - در زمان اعلان یک پیام از آیکون Tray نشان داده می‌شود و کلیک روی آن تقویم را باز می‌کند. برنامه باید در حال اجرا باشد؛ اگر کامپیوتر خاموش یا در خواب بوده و رویداد هنوز تمام نشده، پیام هنگام بازگشت نشان داده می‌شود.
        - در تنظیمات (بخش «تقویم») گزینه‌ی **اعلان زمان رویدادها** همه‌ی اعلان‌ها را یک‌جا خاموش یا روشن می‌کند.

        > مدل رویداد مثل Google Calendar است (شناسه، ساعت، رنگ، قاعده‌ی تکرار و اعلان‌ها)، تا بعدها اتصال به آن بدون تغییر در داده‌ها ممکن باشد. برای تکرار شمسی و قمری، که Google نمی‌شناسد، همان رویداد با فهرست روزهای میلادی (RDATE) فرستاده می‌شود و خود قاعده در یک فیلد اضافه‌ی همان رویداد می‌ماند تا برنامه بتواند آن را برگرداند.
        """,
        """
        Personal events are created and edited in the main calendar only. **Double-click** a day, or select it and press "Add event", or click an event listed under the calendar to edit it. Events are stored in personal-events.json next to settings.json.

        ## Title, emoji and colour
        - Two buttons sit at the end of the title box: **Emoji** opens the Windows emoji panel and the emoji you pick is typed into the title; the **coloured circle** picks one of 11 event colours (like Google Calendar).
        - The colour shows in the main calendar as a small dot on the day's cell and as a faint background in the list of that day's events. If you pick no colour the default (blue) is used.

        ## Date and time
        - **Start** and **End** each have a date and a time (as in Google Calendar), so an event can last several days. The start is on the right and the end on the left (in Persian).
        - The date is written in the calendar of the interface (Shamsi in Persian) with the Gregorian date of the same day fainter under it. Clicking it opens a calendar; above it you can switch between **Shamsi, Hijri and Gregorian**; the months run from the first to the last month of that calendar, and each time it opens it is on the chosen day. What is stored is always the Gregorian date.
        - Moving the start moves the end with it, so the length of the event stays. "All day" removes the times.
        - If the end is before the start the Save button stays off and the reason is written under the dialog.
        - The **time zone** (for a timed event) is the faint line under the times and defaults to the zone of this computer; "Change" opens the list. The times of an event are counted in its own zone and are shown on the clock of this computer in the calendar and in notifications.

        ## Repeat
        - Choices: Does not repeat, Daily, Weekly, Monthly, Annually and **Custom**. The weekday, the day of the month, and the month and day of the year are always taken from the event's own date.
        - **Custom** lets you give the interval ("every 2 weeks"), choose weekdays, and for monthly choose between "on day N", "on the last day", "on the first/second/... Saturday" and "on the last Saturday".
        - For monthly and annual repetition choose the **calendar**: Shamsi, Hijri or Gregorian. "Every year on 1 Farvardin" means the Shamsi calendar; "every year on 10 Muharram" the Hijri one.
        - **Ends:** never, on a date, or after a number of occurrences.

        ## Notifications
        - "Add notification" adds one (up to 5). For a timed event: minutes, hours, days or weeks **before the start** (up to 4 weeks). For an all-day event: a number of days before, at the time you give; "0 days" means the day itself.
        - At that time a message is shown from the tray icon, and clicking it opens the calendar. The app has to be running; if the computer was off or asleep and the event has not ended yet, the message is shown when it is back.
        - In Settings (section "Calendar") **Notify when an event reminder is due** turns all notifications off or on at once.

        > The event model follows Google Calendar (id, times, colour, repeat rule and reminders) so that connecting to it later needs no change to the data. For Shamsi and Hijri repetition, which Google does not know, the same event is sent with a list of Gregorian days (RDATE) and the rule itself is kept in an extra field of that event so the app can restore it.
        """);
}
