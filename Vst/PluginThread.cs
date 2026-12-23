using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace WaveBenchPro;

/// <summary>
/// Dedizierter Plugin-Thread für genau eine VST3-Instanz (striktes Option B,
/// siehe docs/VstPluginThreadDesign.md v3, Regeln P1/P2).
/// Alle nativen Verarbeitungsaufrufe dieser Instanz (Process/Read, Parameter,
/// Noten, State) laufen ausschließlich auf diesem Thread. Andere Kontexte
/// (UI, Dialog, Sequencer, Offline-Render) reichen Kommandos über eine
/// begrenzte Queue ein und warten auf deren Task.
/// Die Queue ist bewusst begrenzt: Ein blockierter Plugin-Thread darf nicht
/// unbegrenzt Kommandos anhäufen. Accepted Kommandos werden bei Dispose
/// noch vollständig abgearbeitet (graceful drain), danach beendet sich der Thread.
/// </summary>
public sealed class PluginThread : IDisposable
{
    private sealed class WorkItem
    {
        public required Action Body { get; init; }
        public required TaskCompletionSource<object?> Completion { get; init; }
    }

    private static readonly TimeSpan DefaultPostTimeout = TimeSpan.FromSeconds(1);

    private readonly BlockingCollection<WorkItem> _queue;
    private readonly Thread _thread;
    private int _disposed;

    public PluginThread(int capacity = 64, string name = "VstPluginThread")
    {
        if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        _queue = new BlockingCollection<WorkItem>(capacity);
        _thread = new Thread(Run)
        {
            IsBackground = true,
            Name = name
        };
        // STA wie alle bisherigen VST3-Hosting-Threads (RunStaAsync, VstJobRunner).
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    /// <summary>Managed Thread-ID des Plugin-Threads (für Affinitäts-Prüfungen und Tests).</summary>
    public int ThreadId => _thread.ManagedThreadId;

    /// <summary>Reicht ein Kommando ein; der Task endet, wenn das Kommando auf dem Plugin-Thread lief.</summary>
    /// <exception cref="InvalidOperationException">Die Queue ist voll (Timeout beim Einstellen).</exception>
    /// <exception cref="ObjectDisposedException">Der Plugin-Thread wurde bereits entsorgt.</exception>
    public Task Post(Action work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var tcs = NewCompletion();
        Enqueue(new WorkItem
        {
            Body = () => { work(); tcs.TrySetResult(null); },
            Completion = tcs
        }, DefaultPostTimeout);
        return tcs.Task;
    }

    /// <summary>Reicht ein Kommando mit Rückgabewert ein.</summary>
    public Task<T> Post<T>(Func<T> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var tcs = NewCompletion();
        Enqueue(new WorkItem
        {
            Body = () => tcs.TrySetResult(work()),
            Completion = tcs
        }, DefaultPostTimeout);
        return Cast<T>(tcs.Task);
    }

    /// <summary>
    /// Nicht blockierende Variante für latenzkritische Absender: stellt das Kommando
    /// innerhalb des Timeouts ein und meldet false, wenn die Queue voll ist oder
    /// der Thread entsorgt wurde. Der zurückgegebene Task endet wie bei Post.
    /// </summary>
    public bool TryPost(Action work, TimeSpan timeout, out Task task)
    {
        ArgumentNullException.ThrowIfNull(work);
        var tcs = NewCompletion();
        var item = new WorkItem
        {
            Body = () => { work(); tcs.TrySetResult(null); },
            Completion = tcs
        };
        task = tcs.Task;
        if (Volatile.Read(ref _disposed) != 0)
        {
            tcs.TrySetException(new ObjectDisposedException(nameof(PluginThread)));
            return false;
        }
        try
        {
            if (_queue.TryAdd(item, timeout)) return true;
            tcs.TrySetException(new InvalidOperationException("Die Kommandoqueue des Plugin-Threads ist voll."));
            return false;
        }
        catch (InvalidOperationException)
        {
            // CompleteAdding wurde zwischen Dispose-Check und TryAdd schon gezogen.
            tcs.TrySetException(new ObjectDisposedException(nameof(PluginThread)));
            return false;
        }
    }

    private static TaskCompletionSource<object?> NewCompletion() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task<T> Cast<T>(Task<object?> task) =>
        (T)(await task.ConfigureAwait(false))!;

    private void Enqueue(WorkItem item, TimeSpan timeout)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        try
        {
            if (!_queue.TryAdd(item, timeout))
                throw new InvalidOperationException("Die Kommandoqueue des Plugin-Threads ist voll.");
        }
        catch (InvalidOperationException ex) when (_queue.IsAddingCompleted)
        {
            throw new ObjectDisposedException(nameof(PluginThread), ex);
        }
    }

    private void Run()
    {
        // GetConsumingEnumerable endet erst, wenn CompleteAdding gerufen wurde
        // UND die Queue leer ist: angenommene Kommandos werden also immer
        // vollständig abgearbeitet, bevor der Thread beendet wird.
        foreach (var item in _queue.GetConsumingEnumerable())
        {
            try
            {
                item.Body();
            }
            catch (Exception ex)
            {
                // Ein fehlschlagendes Kommando darf den Plugin-Thread nicht killen.
                item.Completion.TrySetException(ex);
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _queue.CompleteAdding();
        // Nicht auf sich selbst warten (Dispose aus einem Kommando heraus).
        if (Environment.CurrentManagedThreadId == _thread.ManagedThreadId) return;
        // Nur aufräumen, wenn der Thread tatsächlich beendet ist; bei einem
        // in einem nativen Call hängenden Thread bleibt die Queue bestehen
        // (Hintergrund-Thread beendet sich später selbst).
        if (_thread.Join(TimeSpan.FromSeconds(5)))
            _queue.Dispose();
    }
}