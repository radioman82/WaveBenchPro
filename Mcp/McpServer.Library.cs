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
                description = "Bibliothekseinstellungen und Dateisystem-Erreichbarkeit; Cloud-Synchronisierung bleibt unbekannt.";
                break;
            case "search_library":
                description = "Vor dem Rendern vorhandene Samples suchen. Bestaetigte Bewertungen bevorzugen; Katalog aus WAVs rekonstruierbar.";
                foreach (var key in new[] { "category", "style", "text" }) Field(key, "string", "Optionaler Suchfilter");
                Field("min_bpm", "number", "Untere BPM-Grenze"); Field("max_bpm", "number", "Obere BPM-Grenze");
                Field("rebuild", "boolean", "Explizit WAV-Dateien der konfigurierten Wurzel indexieren, maximal 10000");
                Field("root", "string", "local oder sync; fuer rebuild, Standard local");
                break;
            case "load_library_sample":
                description = "WAV per stabiler ID vollstaendig lokal bereitstellen; optional als Clip ins aktive Projekt einfuegen.";
                Field("id", "string", "Stabile Sample-ID aus search_library"); required = ["id"];
                Field("insert_into_project", "boolean", "Standard false; bei true track_index erforderlich");
                Field("track_index", "integer", "Vorhandene Zielspur, 0-basiert"); Field("start_bar", "number", "Takt, 1-basiert");
                break;
            case "save_library_sample":
                description = "WAV aus einer konfigurierten Wurzel validiert in eingestellte Speicherziele uebernehmen; Teilerfolge getrennt melden.";
                Field("root", "string", "Quellwurzel local oder sync"); Field("relative_path", "string", "Relativer WAV-Pfad innerhalb dieser Wurzel");
                Field("category", "string", "Kategorie; unbekannt ist unknown"); Field("style", "string", "Optionaler Stil");
                Field("origin", "string", "Herkunft"); Field("license", "string", "Nutzungsrechte oder unknown");
                required = ["root", "relative_path"];
                break;
            case "get_library_kit":
                description = "Persistente Drumkits und Stilregeln laden; Sample-Referenzen bleiben stabile IDs. Ohne id alle Kits/Stile listen.";
                Field("id", "string", "Optionale Kit-ID");
                break;
            default:
                description = "Betreiberbewertung getrennt von Messwerten speichern; niemals automatisch Hoerpruefung behaupten. Tags als neue Metadatenversion ablegen.";
                Field("id", "string", "Sample-ID"); Field("style", "string", "Stil"); Field("rating", "integer", "Bewertung -5 bis +5, ausdrueckliches Betreiberfeedback erforderlich");
                Field("comment", "string", "Kommentar"); Field("role", "string", "Bevorzugte oder abgelehnte Rolle");
                Field("category", "string", "Optionale korrigierte Kategorie");
                Field("operator_confirmed", "boolean", "Muss fuer Feedback true sein; nur mit tatsaechlichem Betreiberfeedback");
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
                if (!source.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("INVALID_AUDIO: Nur WAV.");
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
                    if (index < 0 || index >= _currentProject!.Tracks.Count) throw new ArgumentOutOfRangeException(nameof(args), "track_index außerhalb des Bereichs");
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
                var sampleId = Str("id") ?? throw new ArgumentException("id fehlt");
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