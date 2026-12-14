using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Rooznama.Services;

namespace Rooznama.Views;

/// <summary>
/// A tooltip made in code. A tooltip opens in a popup of its own, which does not inherit the direction or the font of the window,
/// so both are set here: every tooltip of the app reads in the direction of the language and in the chosen font.
/// </summary>
internal static class AppTip
{
    public static ToolTip Make(object content)
    {
        var tip = new ToolTip { Content = content, FlowDirection = Loc.Flow };
        if (Application.Current.Resources["AppFontFamily"] is FontFamily f) tip.FontFamily = f;
        return tip;
    }

    public static void Set(DependencyObject target, string text) => ToolTipService.SetToolTip(target, Make(text));
}
