using Rooznama.Services;

namespace Rooznama.Views;

public enum PickerKind { Jalali, Hijri, Gregorian }

/// <summary>The few decisions shared by every date picker of the app.</summary>
internal static class PickerCalendars
{
    /// <summary>The calendar a picker opens in: the one of the interface.</summary>
    public static PickerKind Default => Loc.IsFa ? PickerKind.Jalali : PickerKind.Gregorian;

    // Shamsi weeks start on Saturday, Gregorian ones on Monday (the choice of this app) and Hijri ones follow Umm al-Qura, whose
    // week starts on Sunday. Change a day here and every picker follows.
    public static DayOfWeek FirstDay(PickerKind k) => k switch
    {
        PickerKind.Jalali => DayOfWeek.Saturday,
        PickerKind.Hijri => DayOfWeek.Sunday,
        _ => DayOfWeek.Monday
    };
}
