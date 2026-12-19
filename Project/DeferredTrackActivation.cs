using System.Windows.Input;
using System.Windows.Threading;

namespace WellenEditor;

/// <summary>Keep native instrument loading out of an unfinished mouse click.</summary>
internal sealed class DeferredTrackActivation : IDisposable
{
    private readonly DispatcherTimer timer;
    private readonly Func<bool> pointerPressed;
    private Action? pending;

    internal DeferredTrackActivation(Func<bool>? pointerPressed = null)
    {
        this.pointerPressed = pointerPressed ?? (() => Mouse.LeftButton == MouseButtonState.Pressed);
        timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(20) };
        timer.Tick += (_, _) => RunPending();
    }

    internal void Schedule(Action activate)
    {
        Cancel();
        pending = activate;
        timer.Start();
    }

    internal void RunPending()
    {
        if (pending is null || pointerPressed()) return;
        var activate = pending;
        Cancel();
        activate();
    }

    internal void Cancel() { timer.Stop(); pending = null; }
    public void Dispose() => Cancel();
}
