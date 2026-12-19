namespace WellenEditor;

/// <summary>Quiesce the track instance before creating an editor-owned instance.</summary>
internal sealed class InstrumentEditorLifetime
{
    internal bool IsOpen { get; private set; }

    internal IDisposable Open(Action suspendTrack, Action resumeTrack)
    {
        if (IsOpen) throw new InvalidOperationException("Ein Instrumentenfenster ist bereits geöffnet.");
        IsOpen = true;
        try { suspendTrack(); }
        catch { IsOpen = false; throw; }
        return new Scope(() => { IsOpen = false; resumeTrack(); });
    }

    private sealed class Scope(Action close) : IDisposable
    {
        private Action? close = close;
        public void Dispose() => Interlocked.Exchange(ref close, null)?.Invoke();
    }
}
