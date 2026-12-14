using System.Runtime.InteropServices;

namespace Rooznama.Services;

/// <summary>
/// A plain Windows message box, for what has to be said when the app's own windows may not exist (it failed to start, or another
/// copy is already running). It is a system dialog, so it uses the system font, but it reads in the direction of the language.
/// </summary>
internal static class NativeMessage
{
    const uint MB_OK = 0, MB_ICONERROR = 0x10, MB_ICONINFORMATION = 0x40, MB_RIGHT = 0x80000, MB_RTLREADING = 0x100000;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int MessageBoxW(IntPtr hwnd, string text, string caption, uint type);

    public static void Show(string text, bool error)
    {
        uint type = MB_OK | (error ? MB_ICONERROR : MB_ICONINFORMATION);
        if (Loc.IsFa) type |= MB_RIGHT | MB_RTLREADING;
        try { MessageBoxW(IntPtr.Zero, text, Loc.T("app.name"), type); } catch { }
    }
}
