using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace WaveBenchPro;

public sealed record SampleEmbeddingEntry
{
    [JsonPropertyName("path")]
    public string Path { get; init; } = string.Empty;

    [JsonPropertyName("sha256")]
    public string Sha256 { get; init; } = string.Empty;

    [JsonPropertyName("role")]
    public string? Role { get; init; }

    [JsonPropertyName("bpm")]
    public double? Bpm { get; init; }

    [JsonPropertyName("key")]
    public string? Key { get; init; }

    [JsonPropertyName("model_id")]
    public string ModelId { get; init; } = string.Empty;

    [JsonPropertyName("embedding")]
    public float[] Embedding { get; init; } = Array.Empty<float>();
}

public sealed record SampleEmbeddingMatch(SampleEmbeddingEntry Entry, double CosineSimilarity);

/// <summary>
/// Acoustic sample index backed by normalized CLAP embeddings + BPM/key/role metadata.
/// Enables similarity search instead of relying solely on filenames.
/// </summary>
public sealed class SampleEmbeddingIndex
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly List<SampleEmbeddingEntry> _entries = new();

    public const string DefaultFileName = "clap_embedding_index.json";

    public string ModelId { get; private set; } = string.Empty;
    public IReadOnlyList<SampleEmbeddingEntry> Entries => _entries;

    public void Upsert(SampleEmbeddingEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (string.IsNullOrWhiteSpace(entry.Path) || entry.Embedding.Length == 0)
            throw new ArgumentException("Entry requires a path and non-empty embedding vector.");

        var normalized = NormalizeL2(entry.Embedding);
        var clean = entry with { Embedding = normalized };
        if (string.IsNullOrWhiteSpace(ModelId)) ModelId = clean.ModelId;

        int existingIdx = _entries.FindIndex(e =>
            string.Equals(e.Path, clean.Path, StringComparison.OrdinalIgnoreCase) ||
            (!string.IsNullOrWhiteSpace(clean.Sha256) && string.Equals(e.Sha256, clean.Sha256, StringComparison.OrdinalIgnoreCase)));

        if (existingIdx >= 0) _entries[existingIdx] = clean;
        else _entries.Add(clean);
    }

    public IReadOnlyList<SampleEmbeddingMatch> Search(
        float[] queryEmbedding,
        int limit = 10,
        string? role = null,
        double? minBpm = null,
        double? maxBpm = null,
        string? key = null)
    {
        if (queryEmbedding is null || queryEmbedding.Length == 0 || limit <= 0)
            return Array.Empty<SampleEmbeddingMatch>();

        var q = NormalizeL2(queryEmbedding);
        return _entries
            .Where(e => e.Embedding.Length == q.Length)
            .Where(e => string.IsNullOrWhiteSpace(role) || string.Equals(e.Role, role, StringComparison.OrdinalIgnoreCase))
            .Where(e => !minBpm.HasValue || (e.Bpm.HasValue && e.Bpm.Value >= minBpm.Value))
            .Where(e => !maxBpm.HasValue || (e.Bpm.HasValue && e.Bpm.Value <= maxBpm.Value))
            .Where(e => string.IsNullOrWhiteSpace(key) || string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase))
            .Select(e => new SampleEmbeddingMatch(e, Math.Round(Dot(q, e.Embedding), 6)))
            .OrderByDescending(m => m.CosineSimilarity)
            .Take(limit)
            .ToList();
    }

    public void SaveAtomic(string indexPath)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(indexPath));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var payload = new IndexFilePayload(ModelId, _entries);
        var tmp = $"{indexPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(payload, JsonOptions));
            File.Move(tmp, indexPath, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                DiagnosticsLog.TraceCatch(ex, "SampleEmbeddingIndex.SaveAtomic.Cleanup");
            }
            throw;
        }
    }

    public static SampleEmbeddingIndex Load(string indexPath)
    {
        var index = new SampleEmbeddingIndex();
        if (!File.Exists(indexPath)) return index;
        var payload = JsonSerializer.Deserialize<IndexFilePayload>(File.ReadAllText(indexPath));
        if (payload is null) return index;
        index.ModelId = payload.ModelId ?? string.Empty;
        if (payload.Entries is not null)
        {
            foreach (var entry in payload.Entries)
                if (!string.IsNullOrWhiteSpace(entry.Path) && entry.Embedding.Length > 0)
                    index.Upsert(entry);
        }
        return index;
    }

    public static async Task<(SampleEmbeddingIndex Index, int Added, int Skipped, int Failed, string? Error)> IndexDirectoryAsync(
        string directory,
        string indexPath,
        string? roleHint = null,
        CancellationToken cancellationToken = default)
    {
        var index = Load(indexPath);
        if (!Directory.Exists(directory))
            return (index, 0, 0, 0, $"Directory not found: {directory}");

        using var runner = new AudioCriticRunner();
        var files = Directory.GetFiles(directory, "*.wav", SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        int added = 0, skipped = 0, failed = 0;
        var existingHashes = new HashSet<string>(
            index.Entries.Where(e => !string.IsNullOrWhiteSpace(e.Sha256)).Select(e => e.Sha256),
            StringComparer.OrdinalIgnoreCase);

        foreach (var wav in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string hash;
            try
            {
                hash = AudioCritic.ComputeFileSha256(wav);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failed++;
                DiagnosticsLog.TraceCatch(ex, $"SampleEmbeddingIndex.Hash:{wav}");
                continue;
            }

            if (existingHashes.Contains(hash))
            {
                skipped++;
                continue;
            }

            var emb = await runner.EmbedAsync(wav, cancellationToken).ConfigureAwait(false);
            if (!emb.Available || emb.Embedding is null || emb.Embedding.Length == 0)
                return (index, added, skipped, failed, emb.Reason ?? "CLAP embedding worker unavailable.");

            double? bpm = null;
            string? key = null;
            try
            {
                using var doc = AudioDocument.Load(wav);
                doc.EnsureMaterialized();
                var analysis = AudioAnalysis.Analyze(doc.Samples, doc.Channels, doc.SampleRate);
                bpm = analysis.EstimatedBpm;
                key = analysis.EstimatedKey;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException)
            {
                DiagnosticsLog.TraceCatch(ex, $"SampleEmbeddingIndex.Analyze:{wav}");
            }

            index.Upsert(new SampleEmbeddingEntry
            {
                Path = wav,
                Sha256 = hash,
                Role = roleHint,
                Bpm = bpm,
                Key = key,
                ModelId = emb.Model ?? runner.ModelId,
                Embedding = emb.Embedding
            });
            existingHashes.Add(hash);
            added++;
        }

        index.SaveAtomic(indexPath);
        return (index, added, skipped, failed, null);
    }

    private static float[] NormalizeL2(float[] v)
    {
        double sumSq = 0;
        for (int i = 0; i < v.Length; i++) sumSq += (double)v[i] * v[i];
        double norm = Math.Sqrt(sumSq);
        if (norm <= 1e-12) return (float[])v.Clone();
        var outVec = new float[v.Length];
        for (int i = 0; i < v.Length; i++) outVec[i] = (float)(v[i] / norm);
        return outVec;
    }

    private static double Dot(float[] a, float[] b)
    {
        double acc = 0;
        for (int i = 0; i < a.Length; i++) acc += (double)a[i] * b[i];
        return acc;
    }

    private sealed record IndexFilePayload(
        [property: JsonPropertyName("model_id")] string ModelId,
        [property: JsonPropertyName("entries")] List<SampleEmbeddingEntry> Entries);
}