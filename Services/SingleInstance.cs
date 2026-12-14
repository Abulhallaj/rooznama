using Microsoft.UI.Dispatching;

namespace Rooznama.Services;

/// <summary>
/// What a second copy does: it asks the first one to show its window and waits for the answer instead of quietly exiting. If no
/// answer comes (the first copy is stuck, or still starting) it says so, so the person is never left with nothing.
/// </summary>
internal static class SingleInstance
{
    const string ShowName = @"Local\Rooznama.Show", AckName = @"Local\Rooznama.Ack";
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    /// <summary>Called by the second copy, which exits afterwards.</summary>
    public static void SignalFirst()
    {
        try
        {
            using var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName);
            using var ack = new EventWaitHandle(false, EventResetMode.AutoReset, AckName);
            show.Set();
            if (!ack.WaitOne(Wait)) NativeMessage.Show(Loc.T("run.notresponding"), error: false);
        }
        catch (Exception ex) { Log.Write("second copy could not reach the first: " + ex.Message); }
    }

    /// <summary>Called by the first copy: <paramref name="onShow"/> runs on the UI thread whenever another copy asks.</summary>
    public static void Listen(DispatcherQueue ui, Action onShow)
    {
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName);
        var ack = new EventWaitHandle(false, EventResetMode.AutoReset, AckName);
        new Thread(() =>
        {
            while (show.WaitOne())
            {
                // the answer is given by the UI thread itself, so "no answer" really means "the UI thread is stuck"
                ui.TryEnqueue(() =>
                {
                    try { onShow(); }
                    catch (Exception ex) { Log.Write("showing the window for a second copy failed: " + ex.Message); }
                    finally { ack.Set(); }
                });
            }
        }) { IsBackground = true, Name = "Rooznama.SingleInstance" }.Start();
    }
}
