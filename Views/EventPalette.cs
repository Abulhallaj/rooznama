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
}
