using System.Text.Json;
using System.IO;
using WaveBenchPro;

namespace WaveBench.Mcp;

public partial class McpServer
{
    private static object LibraryToolSchema(string name)
    {
        var properties = new Dictionary<string, object>();
        void Field(string key, string type, string description) => properties[key] = new { type, description };
        string[] required = [];
        string description;
        switch (name)
        {
            case "get_library_status":
                description = "Reports library settings and filesystem reachability; cloud sync status remains unknown.";
                break;
            case "search_library":
                description = "Searches existing samples before rendering. Prefers confirmed operator ratings; catalog is rebuildable from WAV files.";
                foreach (var key in new[] { "category", "style", "text" }) Field(key, "string", "Optional search filter");
                Field("min_bpm", "number", "Minimum BPM"); Field("max_bpm", "number", "Maximum BPM");
                Field("rebuild", "boolean", "Explicitly index WAV files in the configured root (max 10,000)");
                Field("root", "string", "local or sync; for rebuild, default local");
                break;
            case "load_library_sample":
                description = "Hydrates and hash-validates a WAV locally by stable ID; optionally inserts it as a clip into the active project.";
                Field("id", "string", "Stable sample ID from search_library"); required = ["id"];
                Field("insert_into_project", "boolean", "Default false; track_index required when true");
                Field("track_index", "integer", "Existing target track, 0-based"); Field("start_bar", "number", "Bar, 1-based");
                break;
            case "save_library_sample":
                description = "Copies a validated WAV from a configured root into selected library destinations; reports partial successes separately.";
                Field("root", "string", "Source root: local or sync"); Field("relative_path", "string", "Relative WAV path within that root");
                Field("category", "string", "Category; unknown if unspecified"); Field("style", "string", "Optional style");
                Field("origin", "string", "Origin"); Field("license", "string", "License or unknown");
                required = ["root", "relative_path"];
                break;
            case "get_library_kit":
                description = "Loads persistent drum kits and style rules; sample references remain stable IDs. Omit id to list all kits/styles.";
                Field("id", "string", "Optional kit ID");
                break;
            default:
                description = "Stores operator ratings separately from technical measurements; never claims automatic listening review. Saves tags as a new metadata version.";
                Field("id", "string", "Sample ID"); Field("style", "string", "Style"); Field("rating", "integer", "Rating -5 to +5, requires explicit operator feedback");
                Field("comment", "string", "Comment"); Field("role", "string", "Preferred or rejected role");
                Field("category", "string", "Optional corrected category");
                Field("operator_confirmed", "boolean", "Must be true for ratings; only set with actual operator feedback");
                properties["tags"] = new { type = "array", items = new { type = "string" } };
                required = ["id"];
                break;
        }
        return new { name, description, inputSchema = new { type = "object", properties, required, additionalProperties = false } };
    }

    private async Task<object> ToolLibraryAsync(string name, JsonElement args)
    {
        // Read settings at operation start: GUI and headless server share the same persisted configuration.
        var library = new SampleLibrary(_librarySettings ?? AppSettings.Load().SampleLibrary ?? new());
        string? Str(string key) => args.TryGetProperty(key, out var value) ? value.GetString() : null;
        bool Flag(string key) => args.TryGetProperty(key, out var value) && value.GetBoolean();
        double? Num(string key) => args.TryGetProperty(key, out var value) ? value.GetDouble() : null;
        switch (name)
        {
            case "get_library_status": return McpContent(await Task.Run(library.Status));
            case "search_library":
                if (Flag("rebuild")) await library.RebuildAsync(Str("root") ?? "local");
                var matches = await Task.Run(() => library.Search(Str("category"), Str("style"), Num("min_bpm"), Num("max_bpm"), Str("text")));
                var ranked = matches.Select(m => new { m.Root, m.Sample, m.Availability, feedback = library.ReadFeedback(m.Sample.Id) })
                    .OrderByDescending(m => m.feedback.OfType<JsonElement>().Sum(f => f.GetProperty("rating").GetInt32())).ToArray();
                return McpContent(new { samples = ranked, synchronization = "unknown" });
            case "save_library_sample":
                var source = SampleLibrary.SafePath(library.Root(Str("root") ?? "local"), Str("relative_path") ?? "");
                if (!source.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("INVALID_AUDIO: Only WAV files are supported.");
                return McpContent(await library.SaveAsync(source, Str("category") ?? "unknown",
                    Str("style") is { } style ? [style] : [], origin: Str("origin") ?? "unknown", license: Str("license") ?? "unknown"));
            case "load_library_sample":
                var candidates = await Task.Run(() => library.Search().Where(m => m.Sample.Id == Str("id")).OrderBy(m => m.Root == "local" ? 0 : 1).ToArray());
                if (candidates.Length == 0) throw new FileNotFoundException("SAMPLE_NOT_FOUND");
                string? local = null;
                var errors = new List<string>();
                foreach (var match in candidates)
                {
                    try { local = await library.MaterializeAsync(match.Root, match.Sample.RelativePath, match.Sample.Sha256); break; }
                    catch (IOException ex) { errors.Add(ex.Message); }
                }
                if (local is null) throw new IOException("SAMPLE_UNAVAILABLE: " + string.Join("; ", errors));
                if (Flag("insert_into_project"))
                {
                    EnsureProject();
                    var index = args.GetProperty("track_index").GetInt32();
                    if (index < 0 || index >= _currentProject!.Tracks.Count) throw new ArgumentOutOfRangeException(nameof(args), "track_index out of range");
                    var clipArgs = JsonSerializer.SerializeToElement(new
                    {
                        audio_path = local,
                        track_id = _currentProject.Tracks[index].Id.ToString(),
                        start_bar = Num("start_bar") ?? 1,
                        auto_bpm_sync = false
                    });
                    return await ToolAddClip(clipArgs);
                }
                return McpContent(new { id = Str("id"), local_path = local, availability = "verified_local_durable" });
            case "get_library_kit":
                return McpContent(await Task.Run(() => new
                {
                    kits = library.ReadJsonFolder("DrumKits").Where(k => Str("id") is null ||
                        k.TryGetProperty("id", out var id) && id.GetString() == Str("id")).ToArray(),
                    styles = library.ReadJsonFolder("Knowledge/MusicStyles")
                }));
            default:
                var sampleId = Str("id") ?? throw new ArgumentException("Missing required parameter: id");
                string? path = null;
                if (args.TryGetProperty("rating", out var rating))
                {
                    if (!Flag("operator_confirmed")) throw new ArgumentException("OPERATOR_FEEDBACK_REQUIRED");
                    path = await library.FeedbackAsync("local", new(sampleId, Str("style") ?? "unknown",
                        rating.GetInt32(), Str("comment") ?? "", Str("role") ?? "unknown", DateTime.UtcNow));
                }
                if (Str("category") is not null || args.TryGetProperty("tags", out _))
                    await library.UpdateTagsAsync(sampleId, Str("category"), args.TryGetProperty("tags", out var tags)
                        ? tags.EnumerateArray().Select(t => t.GetString() ?? "").ToArray() : null);
                return McpContent(new
                {
                    status = library.KnowledgeWrites.Any(w => w.Status is "failed" or "cancelled") ? "partial" : "saved_local",
                    feedback_path = path,
                    targets = library.KnowledgeWrites
                });
        }
    }
}