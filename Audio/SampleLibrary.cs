using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WaveBenchPro;

public enum LibraryDestination { Local, SyncFolder, Both }

public sealed class SampleLibrarySettings
{
    public bool Enabled { get; set; }
    public string LocalPath { get; set; } = "";
    public string SyncPath { get; set; } = "";
    public string CachePath { get; set; } = "";
    public LibraryDestination Destination { get; set; }
    public int CacheLimitMb { get; set; } = 512;
}

public sealed record LibrarySample(
    string Id, string RelativePath, string Sha256, int SampleRate, int Channels,
    double DurationSeconds, string Category = "unknown", string[]? Styles = null,
    double? Bpm = null, string? Key = null, string Origin = "unknown", string License = "unknown",
    JsonElement? Source = null, AudioAnalysisResult? Analysis = null, int SchemaVersion = 1,
    string Format = "WAV", int? BitsPerSample = null);
public sealed record LibraryMatch(string Root, LibrarySample Sample, string Availability);
public sealed record LibraryWrite(string Root, string Status, string? Path, string? Error);
public sealed record LibrarySaveResult(LibrarySample Sample, string RecoveryPath, IReadOnlyList<LibraryWrite> Targets);
public sealed record LibraryFeedback(string SampleId, string Style, int Rating, string Comment,
    string Role, DateTime CreatedUtc);
public sealed record LibraryTagRevision(string SampleId, string? Category, string[]? Tags, DateTime CreatedUtc);

/// <summary>Filesystem library. Never invoked by an audio callback. Sync provider state is unknown.</summary>
public sealed class SampleLibrary
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly SampleLibrarySettings settings;
    public List<LibraryWrite> KnowledgeWrites { get; } = new();
    public SampleLibrary(SampleLibrarySettings settings) => this.settings = settings;

    public string LocalRoot => Root("local");
    public string CacheRoot => Path.Combine(string.IsNullOrWhiteSpace(settings.CachePath)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WaveBenchPro", "LibraryCache")
        : Path.GetFullPath(settings.CachePath), "WaveBenchTransfers");

    public string Root(string name)
    {
        if (!settings.Enabled) throw new InvalidOperationException("LIBRARY_DISABLED: Samplebibliothek ist ausgeschaltet.");
        var path = name switch
        {
            "local" => settings.LocalPath,
            "sync" => settings.SyncPath,
            _ => throw new ArgumentException("INVALID_ROOT: local oder sync erforderlich.")
        };
        if (string.IsNullOrWhiteSpace(path)) throw new InvalidOperationException($"ROOT_NOT_CONFIGURED: {name}");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    public static string SafePath(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Contains(':') ||
            relative.Split('/', '\\').Any(s => s is ".." or "." || s.EndsWith(' ') || s.EndsWith('.')))
            throw new ArgumentException("INVALID_PATH: Relativer Bibliothekspfad erforderlich.");
        var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var full = Path.GetFullPath(Path.Combine(fullRoot, relative));
        var prefix = Path.EndsInDirectorySeparator(fullRoot) ? fullRoot : fullRoot + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("INVALID_PATH: Pfad außerhalb der Bibliothek.");
        // Junctions/symlinks must not escape the configured boundary. Cloud placeholders
        // can carry ReparsePoint without LinkTarget and are hydrated by ordinary file I/O.
        for (var item = full; item is not null; item = Path.GetDirectoryName(item))
        {
            FileSystemInfo info = Directory.Exists(item) ? new DirectoryInfo(item) : new FileInfo(item);
            if (info.LinkTarget is not null) throw new IOException("UNSAFE_LINK: Verknüpfungen sind hier nicht zulässig.");
        }
        return full;
    }

    public object Status() => new
    {
        enabled = settings.Enabled,
        destination = settings.Destination.ToString(),
        roots = new[] { ("local", settings.LocalPath), ("sync", settings.SyncPath) }.Select(r => new
        {
            name = r.Item1,
            path = r.Item2,
            reachable = !string.IsNullOrWhiteSpace(r.Item2) && Directory.Exists(r.Item2),
            synchronization = "unknown", // Reachability is not a provider acknowledgement.
            error = string.IsNullOrWhiteSpace(r.Item2) ? "not_configured" : Directory.Exists(r.Item2) ? null : "unavailable"
        }).ToArray(),
        cachePath = CacheRoot,
        cacheLimitMb = settings.CacheLimitMb
    };

    public IReadOnlyList<LibraryMatch> Search(string? category = null, string? style = null,
        double? minBpm = null, double? maxBpm = null, string? text = null)
    {
        var results = new List<LibraryMatch>();
        foreach (var name in new[] { "local", "sync" })
        {
            string root;
            try { root = Root(name); } catch (InvalidOperationException) { continue; }
            if (!Directory.Exists(root)) continue;
            var catalog = SafePath(root, "Knowledge/InstrumentCatalog");
            if (!Directory.Exists(catalog)) continue;
            foreach (var file in Directory.EnumerateFiles(catalog, "*.json").Take(10000))
            {
                try
                {
                    SafePath(root, Path.GetRelativePath(root, file));
                    var entry = JsonSerializer.Deserialize<LibrarySample>(File.ReadAllText(file), JsonOptions);
                    if (entry is null || string.IsNullOrEmpty(entry.Id) || string.IsNullOrEmpty(entry.Sha256)) continue;
                    var revisions = ReadJsonFolder("Knowledge/Metadata").Select(x => x.Deserialize<LibraryTagRevision>(JsonOptions))
                        .Where(x => x?.SampleId == entry.Id).OrderBy(x => x!.CreatedUtc);
                    foreach (var rev in revisions)
                        entry = entry with { Category = rev!.Category ?? entry.Category, Styles = rev.Tags ?? entry.Styles };
                    if (category is not null && !entry.Category.Equals(category, StringComparison.OrdinalIgnoreCase)) continue;
                    if (style is not null && !(entry.Styles ?? []).Contains(style, StringComparer.OrdinalIgnoreCase)) continue;
                    if (minBpm.HasValue && (!entry.Bpm.HasValue || entry.Bpm < minBpm)) continue;
                    if (maxBpm.HasValue && (!entry.Bpm.HasValue || entry.Bpm > maxBpm)) continue;
                    if (text is not null && !JsonSerializer.Serialize(entry, JsonOptions).Contains(text, StringComparison.OrdinalIgnoreCase)) continue;
                    results.Add(new(name, entry, File.Exists(SafePath(root, entry.RelativePath)) ? "filesystem_visible_not_hydration_verified" : "missing"));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { }
            }
        }
        return results;
    }

    public async Task<LibrarySaveResult> SaveAsync(string sourcePath, string category = "unknown", string[]? styles = null,
        double? bpm = null, string? key = null, string origin = "unknown", string license = "unknown",
        JsonElement? source = null, IProgress<long>? progress = null, CancellationToken token = default)
    {
        // Always preserve a full local recovery copy before touching either destination.
        Root("local");
        if (!Directory.Exists(LocalRoot)) throw new DirectoryNotFoundException("ROOT_UNAVAILABLE: Lokalen Bibliotheksordner zuerst auswählen/anlegen.");
        var spool = SafePath(LocalRoot, "Recovery/" + Guid.NewGuid().ToString("N") + ".wav");
        await AtomicCopyAsync(sourcePath, spool, null, progress, token);
        var preferredStem = Path.GetFileNameWithoutExtension(sourcePath);
        var sample = await Task.Run(() => Inspect(spool, category, styles, bpm, key, origin, license, source, preferredStem), token);
        var targets = new List<LibraryWrite>();
        var roots = settings.Destination switch
        {
            LibraryDestination.Local => new[] { "local" },
            LibraryDestination.SyncFolder => new[] { "sync" },
            _ => new[] { "local", "sync" }
        };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in roots)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                var root = Root(name);
                if (!seen.Add(root)) { targets.Add(new(name, "same_target", null, null)); continue; }
                if (!Directory.Exists(root)) throw new DirectoryNotFoundException("ROOT_UNAVAILABLE: Zielordner nicht erreichbar.");
                var target = SafePath(root, sample.RelativePath);
                await AtomicCopyAsync(spool, target, sample.Sha256, progress, token);
                await WriteImmutableJsonAsync(SafePath(root, $"Knowledge/InstrumentCatalog/{sample.Id}.json"), sample, token);
                targets.Add(new(name, name == "sync" ? "provided_for_sync_unconfirmed" : "saved_local", target, null));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or OperationCanceledException)
            { targets.Add(new(name, ex is OperationCanceledException ? "cancelled" : "failed", null, ex.Message)); }
        }
        // Retain recovery on all outcomes, including partial success; never auto-delete recordings.
        return new(sample, spool, targets);
    }

    public async Task<IReadOnlyList<LibrarySaveResult>> SaveBatchAsync(
        string sourceDirectory,
        IReadOnlyList<SampleFactoryManifestEntry> entries,
        CancellationToken token = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDirectory);
        ArgumentNullException.ThrowIfNull(entries);

        var results = new List<LibrarySaveResult>(entries.Count);
        foreach (var entry in entries)
        {
            token.ThrowIfCancellationRequested();
            var fullPath = Path.Combine(sourceDirectory, entry.RelativePath);
            if (!File.Exists(fullPath)) continue;

            var category = string.IsNullOrWhiteSpace(entry.Bucket) ? entry.Role : entry.Bucket;
            var tagList = new List<string> { entry.InstrumentName };
            if (!string.IsNullOrWhiteSpace(entry.ProgramName)) tagList.Add(entry.ProgramName);
            if (!string.IsNullOrWhiteSpace(entry.Style)) tagList.Add(entry.Style);
            if (entry.Tags is { Length: > 0 }) tagList.AddRange(entry.Tags);
            var distinctTags = tagList.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

            var sourceJson = JsonSerializer.SerializeToElement(entry, JsonOptions);
            var saved = await SaveAsync(
                fullPath,
                category: category,
                styles: distinctTags,
                bpm: entry.Bpm,
                key: entry.Key ?? entry.DetectedKey,
                origin: entry.InstrumentName,
                source: sourceJson,
                token: token).ConfigureAwait(false);
            results.Add(saved);
        }
        return results;
    }

    private static LibrarySample Inspect(string path, string category, string[]? styles, double? bpm,
        string? key, string origin, string license, JsonElement? source, string? preferredStem = null)
    {
        using var doc = AudioDocument.OpenWaveForProcessing(path);
        if (doc.FrameCount <= 0) throw new InvalidDataException("INVALID_AUDIO: Leere WAV.");
        // Bound in-memory analysis to small samples. Technical header data still available for longer audio.
        var analysis = doc.Duration.TotalSeconds <= 30 ? AudioAnalysis.Analyze(doc) : null;
        var hash = Hash(path);
        var fileName = BuildReadableFileName(preferredStem, hash);
        return new(hash, $"Samples/Imported/{fileName}", hash, doc.SampleRate, doc.Channels,
            doc.Duration.TotalSeconds, category, styles ?? [], bpm, key, origin, license, source, analysis,
            BitsPerSample: doc.OriginalWaveBitsPerSample);
    }

    private static string BuildReadableFileName(string? preferredStem, string hash)
    {
        var shortHash = hash.Length >= 8 ? hash[..8] : hash;
        if (string.IsNullOrWhiteSpace(preferredStem)) return $"{hash}.wav";
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(preferredStem.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim(' ', '.');
        if (string.IsNullOrWhiteSpace(clean)) return $"{hash}.wav";
        if (clean.Length > 48) clean = clean[..48].TrimEnd(' ', '.');
        return $"{clean}_{shortHash}.wav";
    }

    public async Task<string> MaterializeAsync(string rootName, string relativePath, string? expectedHash = null,
        IProgress<long>? progress = null, CancellationToken token = default)
    {
        var path = SafePath(Root(rootName), relativePath);
        if (!Path.GetExtension(path).Equals(".wav", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("INVALID_AUDIO: Nur WAV-Bibliotheksmedien werden bereitgestellt.");
        if (!Directory.Exists(LocalRoot)) throw new DirectoryNotFoundException("ROOT_UNAVAILABLE: Lokale Bibliothek fehlt.");
        // Hydrate into a local temporary cache first. Do not retain network-backed sources in the project.
        Directory.CreateDirectory(CacheRoot);
        var temp = Path.Combine(CacheRoot, Guid.NewGuid().ToString("N") + ".partial");
        using var lease = new FileStream(temp + ".lease", FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
            1, FileOptions.DeleteOnClose);
        try
        {
            await AtomicCopyAsync(path, temp, expectedHash, progress, token,
                Math.Max(1L, settings.CacheLimitMb) * 1024 * 1024);
            var entry = await Task.Run(() => Inspect(temp, "unknown", [], null, null, "library", "unknown", null), token);
            // Project references point to durable local media, never the clearable transfer cache.
            var preferredName = Path.GetFileName(relativePath);
            var durableName = !string.IsNullOrWhiteSpace(preferredName) &&
                              !string.Equals(Path.GetFileNameWithoutExtension(preferredName), entry.Sha256, StringComparison.OrdinalIgnoreCase)
                ? preferredName
                : entry.Sha256 + ".wav";
            var durable = SafePath(LocalRoot, "Available/" + durableName);
            await AtomicCopyAsync(temp, durable, entry.Sha256, progress, token);
            return durable;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        { throw new IOException("SAMPLE_UNAVAILABLE: Datei konnte nicht vollständig lokal bereitgestellt werden. Offline/Drive/Platz prüfen. " + ex.Message, ex); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public int ClearTransferCache()
    {
        if (!Directory.Exists(CacheRoot)) return 0;
        int count = 0;
        // Only our GUID-named transfers. Library, durable Available media, recovery and undo are excluded.
        foreach (var file in Directory.EnumerateFiles(CacheRoot, "*.partial"))
        {
            var name = Path.GetFileName(file).Split('.')[0];
            if (!Guid.TryParseExact(name, "N", out _)) continue;
            try
            {
                using var lease = new FileStream(Path.Combine(CacheRoot, name + ".partial.lease"),
                    FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
                File.Delete(file); count++;
            }
            catch (IOException) { } // An active transfer owns its lease; never delete it.
        }
        return count;
    }

    public async Task<string> PreparePathAsync(string path, CancellationToken token = default)
    {
        if (!settings.Enabled) return path;
        var full = Path.GetFullPath(path);
        // Local files may themselves be in a mirrored sync folder; copy every configured library source.
        foreach (var name in new[] { "sync", "local" })
        {
            string root;
            try { root = Root(name); } catch (InvalidOperationException) { continue; }
            if (full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                var relative = Path.GetRelativePath(root, full);
                if (name == "local" && relative.StartsWith("Available" + Path.DirectorySeparatorChar, StringComparison.Ordinal)) return full;
                return await MaterializeAsync(name, relative, token: token);
            }
        }
        return path;
    }

    public async Task UpdateTagsAsync(string id, string? category, string[]? tags, CancellationToken token = default)
    {
        if (!Directory.Exists(LocalRoot)) throw new DirectoryNotFoundException("ROOT_UNAVAILABLE");
        if (!Search().Any(m => m.Sample.Id == id)) throw new FileNotFoundException("SAMPLE_NOT_FOUND");
        var relative = $"Knowledge/Metadata/{Guid.NewGuid():N}.json";
        var path = SafePath(LocalRoot, relative);
        await WriteImmutableJsonAsync(path, new LibraryTagRevision(id, category, tags, DateTime.UtcNow), token);
        await PublishKnowledgeAsync(relative, path, token);
    }

    public async Task<int> RebuildAsync(string rootName, IProgress<long>? progress = null, CancellationToken token = default)
    {
        var root = Root(rootName);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException("ROOT_UNAVAILABLE");
        int count = 0;
        // Skip links during enumeration, keeping existing folder layout intact.
        var opts = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = true
        };
        foreach (var file in Directory.EnumerateFiles(root, "*.wav", opts).Take(10000))
        {
            token.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(root, file);
            if (rel.StartsWith("Recovery" + Path.DirectorySeparatorChar, StringComparison.Ordinal) || rel.StartsWith("Available" + Path.DirectorySeparatorChar, StringComparison.Ordinal)) continue;
            SafePath(root, rel);
            var entry = await Task.Run(() => Inspect(file, "unknown", [], null, null, "existing library", "unknown", null), token);
            entry = entry with { RelativePath = rel };
            var meta = SafePath(root, $"Knowledge/InstrumentCatalog/{entry.Id}.json");
            // Existing tags, source metadata and reviews always win over reconstructed defaults.
            if (!File.Exists(meta)) await WriteImmutableJsonAsync(meta, entry, token);
            count++;
            progress?.Report(count);
        }
        return count;
    }

    public async Task<string> FeedbackAsync(string rootName, LibraryFeedback feedback, CancellationToken token = default)
    {
        if (!Directory.Exists(LocalRoot)) throw new DirectoryNotFoundException("ROOT_UNAVAILABLE");
        if (feedback.Rating is < -5 or > 5) throw new ArgumentOutOfRangeException(nameof(feedback), "Rating muss zwischen -5 und 5 liegen.");
        if (!Search().Any(m => m.Sample.Id == feedback.SampleId)) throw new FileNotFoundException("SAMPLE_NOT_FOUND");
        // A durable local copy is always retained, even for a sync-only destination.
        if (rootName != "local") throw new ArgumentException("INVALID_ROOT: Feedback wird zuerst lokal gesichert.");
        var relative = $"Knowledge/Experience/{Guid.NewGuid():N}.json";
        var path = SafePath(LocalRoot, relative);
        await WriteImmutableJsonAsync(path, feedback, token);
        await PublishKnowledgeAsync(relative, path, token);
        return path;
    }

    private async Task PublishKnowledgeAsync(string relative, string localPath, CancellationToken token)
    {
        KnowledgeWrites.Add(new("local", "saved_local", localPath, null));
        if (settings.Destination == LibraryDestination.Local) return;
        try
        {
            var root = Root("sync");
            if (string.Equals(root, LocalRoot, StringComparison.OrdinalIgnoreCase))
            { KnowledgeWrites.Add(new("sync", "same_target", localPath, null)); return; }
            if (!Directory.Exists(root)) throw new DirectoryNotFoundException("ROOT_UNAVAILABLE");
            var target = SafePath(root, relative);
            await AtomicCopyAsync(localPath, target, await Task.Run(() => Hash(localPath), token), token: token);
            KnowledgeWrites.Add(new("sync", "provided_for_sync_unconfirmed", target, null));
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or OperationCanceledException)
        { KnowledgeWrites.Add(new("sync", ex is OperationCanceledException ? "cancelled" : "failed", null, ex.Message)); }
    }

    public object[] ReadFeedback(string id) => ReadJsonFolder("Knowledge/Experience")
        .Where(x => x.TryGetProperty("sampleId", out var sid) && sid.GetString() == id).Cast<object>().ToArray();

    public JsonElement[] ReadJsonFolder(string relative)
    {
        var result = new List<JsonElement>();
        foreach (var name in new[] { "local", "sync" })
        {
            string folder;
            try { folder = SafePath(Root(name), relative); } catch (InvalidOperationException) { continue; }
            if (!Directory.Exists(folder)) continue;
            foreach (var file in Directory.EnumerateFiles(folder, "*.json").Take(10000))
            {
                SafePath(Root(name), Path.GetRelativePath(Root(name), file));
                try { result.Add(JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(file))); } catch (JsonException) { }
            }
        }
        return result.DistinctBy(x => x.GetRawText()).ToArray();
    }

    public static string Hash(string path)
    { using var stream = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant(); }

    internal static async Task AtomicCopyAsync(string source, string target, string? expectedHash,
        IProgress<long>? progress = null, CancellationToken token = default, long? maxBytes = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            long total = 0;
            using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true))
            {
                var expectedLength = input.Length;
                if (maxBytes.HasValue && expectedLength > maxBytes)
                    throw new IOException("CACHE_LIMIT: Sample größer als eingestellte Transfer-Cachegrenze.");
                using var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
                var buffer = new byte[81920];
                int n;
                while ((n = await input.ReadAsync(buffer, token)) > 0)
                { await output.WriteAsync(buffer.AsMemory(0, n), token); total += n; progress?.Report(total); }
                await output.FlushAsync(token);
                output.Flush(true);
                if (total == 0 || total != expectedLength || input.Length != expectedLength)
                    throw new InvalidDataException("INCOMPLETE_FILE: Dateigröße während Kopieren verändert.");
            }
            var hash = await Task.Run(() => Hash(temp), token);
            if (expectedHash is not null && !hash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("HASH_MISMATCH: Datei verändert oder unvollständig.");
            token.ThrowIfCancellationRequested();
            try { File.Move(temp, target, false); }
            catch (IOException) when (File.Exists(target))
            {
                if (!hash.Equals(await Task.Run(() => Hash(target), token), StringComparison.OrdinalIgnoreCase))
                    throw new IOException("CONFLICT: Ziel existiert mit anderem Inhalt; Original bleibt erhalten.");
            }
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static async Task WriteImmutableJsonAsync<T>(string target, T value, CancellationToken token)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (File.Exists(target)) return;
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(value, JsonOptions), token);
            token.ThrowIfCancellationRequested();
            try { File.Move(temp, target, false); } catch (IOException) when (File.Exists(target)) { }
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}