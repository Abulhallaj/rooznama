namespace Rooznama.Services;

/// <summary>One colour an event can have. <see cref="Id"/> is Google Calendar's own <c>colorId</c> ("1".."11"), so a Google provider copies it as it is.</summary>
public sealed record EventColor(string Id, string Hex, string Fa, string En);

/// <summary>
/// The colours of an event, the same eleven Google Calendar offers (names and ids are Google's), plus "no colour chosen", which
/// is drawn in the default calendar colour. The id is what is stored; nothing here depends on the UI.
/// </summary>
public static class EventColors
{
    /// <summary>The colour of an event that has no colour of its own (Google's default calendar blue).</summary>
    public const string DefaultHex = "#039BE5";

    public static readonly IReadOnlyList<EventColor> All = new EventColor[]
    {
        new("11", "#D50000", "قرمز", "Tomato"),
        new("4", "#E67C73", "صورتی", "Flamingo"),
        new("6", "#F4511E", "نارنجی", "Tangerine"),
        new("5", "#F6BF26", "زرد", "Banana"),
        new("2", "#33B679", "سبز نعنایی", "Sage"),
        new("10", "#0B8043", "سبز", "Basil"),
        new("7", "#039BE5", "فیروزه‌ای", "Peacock"),
        new("9", "#3F51B5", "آبی", "Blueberry"),
        new("1", "#7986CB", "بنفش روشن", "Lavender"),
        new("3", "#8E24AA", "بنفش", "Grape"),
        new("8", "#616161", "خاکستری", "Graphite"),
    };

    /// <summary>The colour for an id, or null for no colour / an id this version does not know (it is kept in the file untouched).</summary>
    public static EventColor? Find(string? colorId) =>
        colorId is null ? null : All.FirstOrDefault(c => c.Id == colorId);

    /// <summary>"#RRGGBB" of an event's colour; the default blue when there is none.</summary>
    public static string HexOf(string? colorId) => Find(colorId)?.Hex ?? DefaultHex;
}
