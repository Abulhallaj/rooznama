using Microsoft.UI.Xaml.Media;
using Rooznama.Services;
using Windows.UI;

namespace Rooznama.Views;

/// <summary>Turns the colour id of an event into brushes (the hex values themselves live in <see cref="EventColors"/>).</summary>
internal static class EventPalette
{
    public static Color Of(string? colorId, byte alpha = 255)
    {
        var hex = EventColors.HexOf(colorId);
        return Color.FromArgb(alpha, Convert.ToByte(hex.Substring(1, 2), 16), Convert.ToByte(hex.Substring(3, 2), 16), Convert.ToByte(hex.Substring(5, 2), 16));
    }

    public static SolidColorBrush Brush(string? colorId, byte alpha = 255) => new(Of(colorId, alpha));

    /// <summary>Like the one above, but an event without a colour of its own takes <paramref name="sourceHex"/> (its calendar's colour, #rrggbb) when there is one.</summary>
    public static SolidColorBrush Brush(string? colorId, string? sourceHex, byte alpha = 255) =>
        EventColors.Find(colorId) is null && TryHex(sourceHex, out var color)
            ? new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B))
            : Brush(colorId, alpha);

    /// <summary>Reads #rrggbb; false for anything else.</summary>
    public static bool TryHex(string? hex, out Color color)
    {
        color = default;
        if (hex is not { Length: 7 } || hex[0] != '#') return false;
        if (!byte.TryParse(hex.AsSpan(1, 2), System.Globalization.NumberStyles.HexNumber, null, out var r)
            || !byte.TryParse(hex.AsSpan(3, 2), System.Globalization.NumberStyles.HexNumber, null, out var g)
            || !byte.TryParse(hex.AsSpan(5, 2), System.Globalization.NumberStyles.HexNumber, null, out var b)) return false;
        color = Color.FromArgb(255, r, g, b);
        return true;
    }
}
