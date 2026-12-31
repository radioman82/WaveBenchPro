using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using NAudio.Vst3;

namespace WaveBenchPro;

/// <summary>Ein im Dateisystem gefundenes, ladbares VST3-Instrumentenmodul.</summary>
public sealed record Vst3InstrumentDescriptor(string Name, string Vendor, string Path, Vst3ClassInfo ClassInfo, string SubCategories)
    : Vst3PluginDescriptorBase(Name, Vendor, Path, ClassInfo, SubCategories);

/// <summary>Fortschritt eines VST3-Scans. <paramref name="Total"/> ist in der Prüf-Phase die Gesamtzahl der Dateien, sonst 0.</summary>
// Wiederverwendung der bestehenden Progress-Struktur aus Vst3EffectCatalog.

/// <summary>Durchsucht Verzeichnisse rekursiv und liest die exportierten Instrumenten-Klassen aus.</summary>
public static class Vst3InstrumentCatalog
{
    /// <summary>Alle bekannten Standard-VST3-Ordner auf fixen Laufwerken.</summary>
    public static IReadOnlyList<string> GetDefaultFolders()
    {
        var folders = new HashSet<string>(Vst3PluginScanner.DefaultSearchPaths, StringComparer.OrdinalIgnoreCase);
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
        {
            var root = drive.RootDirectory.FullName;
            folders.Add(Path.Combine(root, "Program Files", "Common Files", "VST3"));
            folders.Add(Path.Combine(root, "VST3"));
            folders.Add(Path.Combine(root, "VSTPlugins"));
        }
        return folders.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Scannt die bekannten Ordner (Rückwärtskompatibilität zum Start-Scan).</summary>
    public static IReadOnlyList<Vst3InstrumentDescriptor> Scan() => Scan(GetDefaultFolders());

    /// <summary>Scannt eine Liste von Startordnern rekursiv nach *.vst3.</summary>
    public static IReadOnlyList<Vst3InstrumentDescriptor> Scan(
        IEnumerable<string> roots,
        IProgress<Vst3ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;
            CollectVst3FilesRecursive(root, files, cancellationToken, progress);
        }

        var ordered = files.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        return ScanFiles(ordered, progress, cancellationToken);
    }

    private static void CollectVst3FilesRecursive(string root, HashSet<string> files, CancellationToken cancellationToken, IProgress<Vst3ScanProgress>? progress = null)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        var examined = 0;
        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var dir = stack.Pop();
            examined++;
            if (examined % 50 == 0)
                progress?.Report(new Vst3ScanProgress(examined, files.Count, dir, "Durchsuche"));
            try
            {
                foreach (var file in Directory.EnumerateFiles(dir, "*.vst3", SearchOption.TopDirectoryOnly))
                    files.Add(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Nicht lesbarer Ordner – einfach überspringen, andere weiterverfolgen.
            }
            try
            {
                foreach (var sub in Directory.EnumerateDirectories(dir))
                    stack.Push(sub);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Nicht lesbare Unterordner überspringen.
            }
        }
    }

    private static IReadOnlyList<Vst3InstrumentDescriptor> ScanFiles(
        IReadOnlyList<string> files,
        IProgress<Vst3ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var result = new List<Vst3InstrumentDescriptor>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var examined = 0;
        var total = files.Count;
        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            examined++;
            progress?.Report(new Vst3ScanProgress(examined, result.Count, file, "Prüfe", total));
            try
            {
                using var loaded = Vst3Module.Load(file);
                foreach (var info in loaded.GetClasses())
                {
                    // Erkennung von VSTi: Audio Module Class UND SubCategories enthält "Instrument" (oder ähnliches)
                    if (!IsInstrumentClass(info)) continue;

                    var key = $"{file}|{info.Name}|{info.Vendor}";
                    if (!seen.Add(key)) continue;
                    result.Add(new Vst3InstrumentDescriptor(
                        string.IsNullOrWhiteSpace(info.Name) ? Path.GetFileNameWithoutExtension(file) : info.Name,
                        info.Vendor ?? string.Empty,
                        file,
                        info,
                        info.SubCategories ?? string.Empty));
                }
            }
            catch (Exception ex) when (ex is BadImageFormatException or FileNotFoundException or DllNotFoundException
                                       or InvalidOperationException or UnauthorizedAccessException or IOException)
            {
                // 32-Bit-Plugins im 64-Bit-Host und beschädigte Bundles werden übersprungen.
            }
        }
        progress?.Report(new Vst3ScanProgress(examined, result.Count, "Fertig.", "Fertig", total));
        return result;
    }

    /// <summary>
    /// Prüft, ob eine exportierte Klasse ein Instrument (VSTi) ist:
    /// Kategorie „Audio Module Class“ und SubCategories mit Instrumenten-Kennung.
    /// </summary>
    internal static bool IsInstrumentClass(Vst3ClassInfo info)
    {
        if (!string.Equals(info.Category, "Audio Module Class", StringComparison.OrdinalIgnoreCase)) return false;
        var subCategories = info.SubCategories ?? string.Empty;
        return subCategories.Contains("Instrument", StringComparison.OrdinalIgnoreCase)
            || subCategories.Contains("Synth", StringComparison.OrdinalIgnoreCase)
            || subCategories.Contains("Sampler", StringComparison.OrdinalIgnoreCase)
            || subCategories.Contains("Drum", StringComparison.OrdinalIgnoreCase)
            || subCategories.Contains("Generator", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Löst die echte <see cref="Vst3ClassInfo"/> aus einem geladenen Modul anhand der ClassId (TUID-Hex).
    /// Damit funktioniert CreatePlugin auch mit einer aus dem JSON-Cache rekonstruierten ClassInfo.
    /// </summary>
    public static Vst3ClassInfo ResolveClassInfo(Vst3Module module, string classId)
    {
        foreach (var info in module.GetClasses())
        {
            if (string.Equals(info.ClassId, classId, StringComparison.OrdinalIgnoreCase))
                return info;
        }
        throw new InvalidOperationException($"ClassId '{classId}' wurde im Modul nicht gefunden.");
    }

    // ---------- Persistenz: gefundene Plugins als JSON-Cache ----------

    private sealed class CacheEntry
    {
        public string Name { get; set; } = "";
        public string Vendor { get; set; } = "";
        public string Path { get; set; } = "";
        public string SubCategories { get; set; } = "";
        public string ClassId { get; set; } = "";
        public string Category { get; set; } = "Audio Module Class";
        public string ClassName { get; set; } = "";
        public string ClassVendor { get; set; } = "";
        public string Version { get; set; } = "";
        public string SdkVersion { get; set; } = "";
    }

    private static string CacheFilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                     "WaveBenchPro", "vst3-instruments-cache.json");

    private static string PortableCacheFilePath =>
        Path.Combine(AppContext.BaseDirectory, "vst3-instruments-cache.json");

    /// <summary>Lädt den gespeicherten Plugin-Katalog (nur noch vorhandene Dateien).</summary>
    public static IReadOnlyList<Vst3InstrumentDescriptor> LoadCache()
    {
        var primary = LoadCacheFrom(CacheFilePath);
        return primary.Count > 0 ? primary : LoadCacheFrom(PortableCacheFilePath);
    }

    /// <summary>Lädt den Plugin-Katalog aus einer bestimmten Datei (testbar).</summary>
    internal static IReadOnlyList<Vst3InstrumentDescriptor> LoadCacheFrom(string path)
    {
        try
        {
            if (!File.Exists(path)) return Array.Empty<Vst3InstrumentDescriptor>();
            var entries = JsonSerializer.Deserialize<List<CacheEntry>>(File.ReadAllText(path)) ?? new();
            var result = new List<Vst3InstrumentDescriptor>();
            foreach (var e in entries)
            {
                if (string.IsNullOrWhiteSpace(e.Path) || !File.Exists(e.Path)) continue;
                var classInfo = new Vst3ClassInfo(e.ClassId, e.Category, e.ClassName, e.ClassVendor, e.Version, e.SdkVersion, e.SubCategories);
                result.Add(new Vst3InstrumentDescriptor(e.Name, e.Vendor, e.Path, classInfo, e.SubCategories));
            }
            return result;
        }
        catch { return Array.Empty<Vst3InstrumentDescriptor>(); }
    }

    /// <summary>Speichert die Liste dauerhaft (angehakt übernommene und neu gefundene).</summary>
    public static void SaveCache(IEnumerable<Vst3InstrumentDescriptor> descriptors) => SaveCacheTo(CacheFilePath, descriptors);

    /// <summary>Speichert die Liste in eine bestimmte Datei (testbar).</summary>
    internal static void SaveCacheTo(string path, IEnumerable<Vst3InstrumentDescriptor> descriptors)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var entries = descriptors.Select(d => new CacheEntry
            {
                Name = d.Name,
                Vendor = d.Vendor,
                Path = d.Path,
                SubCategories = d.SubCategories,
                ClassId = d.ClassInfo.ClassId,
                Category = d.ClassInfo.Category,
                ClassName = d.ClassInfo.Name,
                ClassVendor = d.ClassInfo.Vendor,
                Version = d.ClassInfo.Version,
                SdkVersion = d.ClassInfo.SdkVersion
            }).ToList();
            File.WriteAllText(path, JsonSerializer.Serialize(entries, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3InstrumentCatalog.SaveCache"); }
    }
}