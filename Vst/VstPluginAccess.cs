using System;
using System.Threading.Tasks;

namespace WaveBenchPro;

/// <summary>
/// Zugriffs-Domäne für genau eine VST3-Plugin-Instanz (striktes Option B,
/// docs/VstPluginThreadDesign.md v3, Übergangslösung für Inkrement 2+4).
/// Bündelt zwei Dinge:
/// 1. einen dedizierten Plugin-Thread, auf dem alle nicht-echtzeitkritischen
///    nativen Aufrufe der Instanz laufen (State, Preset, Programm, Offline-Render),
/// 2. ein gemeinsames SyncGate, das ALLE Zugriffspfade auf die Instanz teilen —
///    Plugin-Thread-Kommandos UND die Echtzeit-Lesepfade (InteractiveVstPreview,
///    Vst3PatternSequencerProvider). Damit ist genau ein gegenseitiger Ausschluss
///    pro Instanz garantiert, statt des bisherigen Flickwerks aus lock(plugin),
///    mehreren renderGates und Zeit-Heuristiken.
/// Das SyncGate ist Übergang: Inkrement 5 verlagert auch das Echtzeit-Read auf
/// den Plugin-Thread (Render-Ahead-Ring) und das Gate entfällt.
/// Parameter-Set/Get bleibt bewusst auf dem UI-Thread (NAudio-Intended-Controller-
/// Kontext, siehe T3 in docs/Vst3ThreadVerification.md) — dokumentierte Deviation.
/// </summary>
public sealed class VstPluginAccess : IDisposable
{
    private readonly PluginThread thread;

    public VstPluginAccess(string name = "VstPluginThread")
    {
        thread = new PluginThread(name: name);
    }

    /// <summary>Gemeinsames Gate aller Zugriffspfade auf die Plugin-Instanz.</summary>
    public object SyncGate { get; } = new();

    /// <summary>Führt ein Kommando auf dem Plugin-Thread unter dem SyncGate aus.</summary>
    public Task Post(Action work)
    {
        ArgumentNullException.ThrowIfNull(work);
        return thread.Post(() =>
        {
            lock (SyncGate) work();
        });
    }

    /// <summary>Führt ein Kommando mit Rückgabewert auf dem Plugin-Thread unter dem SyncGate aus.</summary>
    public Task<T> Post<T>(Func<T> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        return thread.Post(() =>
        {
            lock (SyncGate) return work();
        });
    }

    public void Dispose() => thread.Dispose();
}