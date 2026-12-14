namespace Rooznama.Services;

/// <summary>Words for repetition rules and for units of time, in the language of the app.</summary>
public static class RecurrenceText
{
    /// <summary>"minute" / "minutes" (English adds an s unless n is 1); Persian has no plural form.</summary>
    public static string Unit(int n, string key)
    {
        var word = Loc.T(key);
        return Loc.IsFa || n == 1 ? word : word + "s";
    }

    /// <summary>"Every day", "Every 2 weeks", ... for the event list.</summary>
    public static string Short(RecurrenceRule rule)
    {
        string unit = rule.Frequency switch
        {
            RecurrenceFrequency.Daily => "unit.day",
            RecurrenceFrequency.Weekly => "unit.week",
            RecurrenceFrequency.Monthly => "unit.month",
            _ => "unit.year"
        };
        if (rule.Interval <= 1) return $"{Loc.T("rep.every")} {Loc.T(unit)}";
        return string.Format(Loc.T("rep.every.n"), PersianDate.Num(rule.Interval), Unit(rule.Interval, unit));
    }
}
