using System;
using System.Collections.Concurrent;
using NAudio.Vst3;

namespace WellenEditor;

/// <summary>
/// Hält geladene VST3-Module prozessweit im Speicher.
/// VST3- und JUCE-Plugins registrieren häufig statische COM-Klassen, Hook-Routinen
/// oder Hintergrund-Threads. Ein vorzeitiges FreeLibrary beim Schließen eines Dialogs
/// führt beim erneuten Laden oder beim Zerstören nativer Fenster zu Zugriffsverletzungen (0xC0000005).
/// Dieses Caching verhindert das Entladen und sorgt für stabile, sofortige Dialog-Öffnungen.
/// </summary>
internal static class Vst3ModulePool
{
    private static readonly ConcurrentDictionary<string, Vst3Module> Modules = new(StringComparer.OrdinalIgnoreCase);

    public static Vst3Module GetOrLoad(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Modules.GetOrAdd(path, static p => Vst3Module.Load(p));
    }
}
