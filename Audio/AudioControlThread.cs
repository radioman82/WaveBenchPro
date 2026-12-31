using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace WaveBenchPro;

/// <summary>
/// ASIO COM/control calls stay on one STA thread with a Win32 message pump (WPF-free);
/// real-time audio callbacks never marshal here.
/// </summary>
internal sealed class AudioControlThread : IDisposable
{
    private const uint QsAllInput = 0x04FF;
    private const uint PmRemove = 0x0001;
    private const uint Infinite = 0xFFFFFFFF;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMsg
    {
        public IntPtr Hwnd;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public NativePoint Pt;
    }

    [DllImport("user32.dll")]
    private static extern uint MsgWaitForMultipleObjects(uint count, IntPtr[] handles, bool waitAll, uint milliseconds, uint wakeMask);

    [DllImport("user32.dll")]
    private static extern bool PeekMessage(out NativeMsg msg, IntPtr hwnd, uint filterMin, uint filterMax, uint removeMsg);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref NativeMsg msg);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessage(ref NativeMsg msg);

    private readonly Thread thread;
    private readonly ConcurrentQueue<Action> queue = new();
    private readonly AutoResetEvent wakeEvent = new(false);
    private volatile bool shutdown;
    private int disposed;

    internal AudioControlThread()
    {
        using var ready = new ManualResetEventSlim();
        thread = new Thread(() =>
        {
            ready.Set();
            RunLoop();
        })
        {
            IsBackground = true,
            Name = "WaveBench ASIO control"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
    }

    private void RunLoop()
    {
        var handles = new[] { wakeEvent.SafeWaitHandle.DangerousGetHandle() };
        while (true)
        {
            PumpMessages();
            DrainQueue();
            if (shutdown && queue.IsEmpty) break;
            _ = MsgWaitForMultipleObjects(1, handles, waitAll: false, Infinite, QsAllInput);
        }
    }

    private static void PumpMessages()
    {
        while (PeekMessage(out var msg, IntPtr.Zero, 0, 0, PmRemove))
        {
            TranslateMessage(ref msg);
            DispatchMessage(ref msg);
        }
    }

    private void DrainQueue()
    {
        while (queue.TryDequeue(out var item))
            item();
    }

    internal T Invoke<T>(Func<T> work)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
        if (Thread.CurrentThread == thread) return work();
        T result = default!;
        Exception? failure = null;
        using var done = new ManualResetEventSlim();
        queue.Enqueue(() =>
        {
            try { result = work(); }
            catch (Exception ex) { failure = ex; }
            finally { done.Set(); }
        });
        wakeEvent.Set();
        done.Wait();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        return result;
    }

    internal void Invoke(Action work) => Invoke<object?>(() => { work(); return null; });

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        shutdown = true;
        wakeEvent.Set();
        if (Thread.CurrentThread != thread) thread.Join();
        wakeEvent.Dispose();
    }
}