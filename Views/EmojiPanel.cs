using System.Runtime.InteropServices;

namespace Rooznama.Views;

/// <summary>Opens the Windows emoji panel (the same one Win + . opens) for the text box that has the focus; the emoji is typed into it.</summary>
internal static class EmojiPanel
{
    const byte VK_LWIN = 0x5B, VK_OEM_PERIOD = 0xBE;
    const uint KEYEVENTF_KEYUP = 2;

    [DllImport("user32.dll")] static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    public static void Open()
    {
        keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
        keybd_event(VK_OEM_PERIOD, 0, 0, UIntPtr.Zero);
        keybd_event(VK_OEM_PERIOD, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }
}
