using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using NAudio.Vst3;

namespace WellenEditor;

internal sealed record InstrumentPresetEntry(Guid Id, string Name, string Sha256);

/// <summary>Personal, per-instrument snapshots. Project state remains independent of this library.</summary>
internal sealed class InstrumentPresetLibrary
{
    private sealed record Catalog(int Version, string ClassId, InstrumentPresetEntry[] Entries);
    private const int MaxCatalogBytes = 512 * 1024;
    private const int MaxEntries = 1000;
    private readonly string directory;
    private readonly string classId;
    private string IndexPath => Path.Combine(directory, "catalog.json");
    internal InstrumentPresetLibrary(string classId, string? root = null)
    {
        this.classId = NormalizeClassId(classId);
        root ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WaveBenchPro", "InstrumentPresets");
        directory = Path.Combine(Path.GetFullPath(root), this.classId);
    }
    internal static string NormalizeClassId(string id) => Guid.Parse(id).ToString("N");
    private string StatePath(Guid id) => Path.Combine(directory, id.ToString("N") + ".state");

    internal IReadOnlyList<InstrumentPresetEntry> List()
    {
        if (!File.Exists(IndexPath)) return Array.Empty<InstrumentPresetEntry>();
        var catalog = JsonSerializer.Deserialize<Catalog>(ReadBounded(IndexPath, MaxCatalogBytes))
            ?? throw new InvalidDataException("Die Klangliste ist beschädigt.");
        if (catalog.Version != 1 || catalog.ClassId != classId || catalog.Entries is null || catalog.Entries.Length > MaxEntries)
            throw new InvalidDataException("Die Klangliste passt nicht zu diesem Instrument oder ist beschädigt.");
        var ids = new HashSet<Guid>();
        foreach (var entry in catalog.Entries)
        {
            if (entry is null || entry.Id == Guid.Empty || !ids.Add(entry.Id) ||
                entry.Sha256 is null || entry.Sha256.Length != 64 || !entry.Sha256.All(Uri.IsHexDigit))
                throw new InvalidDataException("Die Klangliste ist beschädigt.");
            ValidateName(entry.Name);
        }
        return catalog.Entries.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    internal InstrumentPresetEntry Save(string name, byte[] state)
    {
        name = ValidateName(name);
        ValidateState(state);
        using var guard = EnterWrite();
        var entries = List().ToList();
        if (entries.Count >= MaxEntries) throw new InvalidOperationException("Die Klangliste ist voll.");
        var original = name;
        for (int suffix = 2; entries.Any(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)); suffix++)
        {
            var tail = $" ({suffix})";
            name = original[..Math.Min(original.Length, 120 - tail.Length)] + tail;
        }
        var entry = new InstrumentPresetEntry(Guid.NewGuid(), name, Convert.ToHexString(SHA256.HashData(state)));
        var path = StatePath(entry.Id);
        try
        {
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(state); stream.Flush(flushToDisk: true); }
            entries.Add(entry); WriteIndex(entries);
        }
        catch { File.Delete(path); throw; }
        return entry;
    }

    internal byte[] Load(Guid id)
    {
        var entry = List().SingleOrDefault(e => e.Id == id) ?? throw new FileNotFoundException("Dieser Klang steht nicht mehr in der Liste.");
        var state = ReadBounded(StatePath(id), ProjectFileFormat.MaximumPluginStateBytes);
        if (!string.Equals(entry.Sha256, Convert.ToHexString(SHA256.HashData(state)), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Die gespeicherten Klangdaten sind beschädigt.");
        ValidateState(state);
        return state;
    }

    internal InstrumentPresetEntry Import(string path)
    {
        if (!string.Equals(Path.GetExtension(path), ".vstpreset", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Bitte eine einzelne .vstpreset-Datei wählen. .vstsound-Bibliotheken werden im Instrument geladen.");
        var bytes = ReadBounded(path, ProjectFileFormat.MaximumPluginStateBytes + 64 * 1024);
        using var input = new MemoryStream(bytes, writable: false);
        var preset = Vst3Preset.Read(input);
        if (NormalizeClassId(preset.ClassId) != classId)
            throw new InvalidDataException("Dieses Preset gehört zu einem anderen Instrument.");
        return Save(Path.GetFileNameWithoutExtension(path), Vst3MultiOutRenderer.EncodeState(preset.ComponentState,
            preset.ControllerState ?? Array.Empty<byte>()));
    }

    internal void Rename(Guid id, string name)
    {
        name = ValidateName(name);
        using var guard = EnterWrite();
        var entries = List().ToList();
        int index = entries.FindIndex(e => e.Id == id);
        if (index < 0) throw new FileNotFoundException("Dieser Klang steht nicht mehr in der Liste.");
        if (entries.Any(e => e.Id != id && string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Dieser Name ist bereits vergeben.");
        entries[index] = entries[index] with { Name = name };
        WriteIndex(entries);
    }

    internal void Remove(Guid id)
    {
        using var guard = EnterWrite();
        var entries = List().ToList();
        if (entries.RemoveAll(e => e.Id == id) == 0) return;
        WriteIndex(entries);
        // Projects have their own state copy. A concurrent reader may keep its open snapshot.
        try { File.Delete(StatePath(id)); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private FileStream EnterWrite()
    {
        Directory.CreateDirectory(directory);
        try { return new FileStream(Path.Combine(directory, "write.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException ex) { throw new IOException("Die Klangliste wird gerade von einem anderen Fenster geändert. Bitte erneut versuchen.", ex); }
    }
    private void WriteIndex(List<InstrumentPresetEntry> entries)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new Catalog(1, classId, entries.ToArray()), new JsonSerializerOptions { WriteIndented = true });
        if (bytes.Length > MaxCatalogBytes) throw new InvalidOperationException("Die Klangliste ist zu groß.");
        var temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes); stream.Flush(flushToDisk: true); }
            File.Move(temporary, IndexPath, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    private static byte[] ReadBounded(string path, int maximum)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (stream.Length > maximum) throw new InvalidDataException("Die Klangdatei ist zu groß.");
        var bytes = new byte[(int)stream.Length]; stream.ReadExactly(bytes); return bytes;
    }
    private static string ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 120 || name.Any(char.IsControl))
            throw new ArgumentException("Bitte einen Klangnamen mit höchstens 120 Zeichen eingeben.");
        return name.Trim();
    }
    private static void ValidateState(byte[] state)
    {
        if (state.Length > ProjectFileFormat.MaximumPluginStateBytes) throw new InvalidDataException("Der Klangzustand ist zu groß für ein WaveBench-Projekt.");
        var (component, _) = Vst3MultiOutRenderer.DecodeState(state);
        if (component.Length == 0) throw new InvalidDataException("Das Instrument hat keinen speicherbaren Klangzustand geliefert.");
    }
}
