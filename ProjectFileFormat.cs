using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WellenEditor;

/// <summary>Strict, bounded on-disk representation of a WaveBench multitrack project.</summary>
internal static class ProjectFileFormat
{
    internal const int Version = 5;
    internal const int LegacyVersion = 2;
    internal const int MaximumBytes = 4 * 1024 * 1024;
    internal const int MaximumPluginStateBytes = 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true,
        MaxDepth = 32
    };

    internal sealed record Manifest(int FormatVersion, string Name, int SampleRate, double Bpm,
        Source[] Sources, Track[] Tracks, int BeatsPerBar = 4, int BeatUnit = 4, View? View = null,
        Guid? ProjectId = null, bool Portable = false,
        Effect[]? MasterEffects = null, bool MasterEffectsBypassed = false,
        Marker[]? Markers = null, Metadata? Metadata = null);

    internal static string ResolveDisplayName(string? name, string projectPath)
    {
        var clean = name?.Trim();
        if (string.IsNullOrWhiteSpace(clean) ||
            clean.Equals("Unbenannt", StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("Unbenanntes Projekt", StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("Unbenanntes Objekt", StringComparison.OrdinalIgnoreCase))
        {
            var fileName = Path.GetFileNameWithoutExtension(projectPath).Trim();
            return string.IsNullOrWhiteSpace(fileName) ? "Unbenanntes Projekt" : fileName;
        }
        return clean;
    }

    internal static string? NameMismatch(string? name, string projectPath)
    {
        var storedName = ResolveDisplayName(name, projectPath);
        var fileName = Path.GetFileNameWithoutExtension(projectPath).Trim();
        return string.Equals(storedName, fileName, StringComparison.OrdinalIgnoreCase)
            ? null
            : $"Projektdatei '{Path.GetFileName(projectPath)}' enthält den Projektnamen '{storedName}'. Der Dateiname und der gespeicherte Projektname müssen übereinstimmen. Das Projekt wurde nicht geöffnet.";
    }

    internal sealed record Metadata(string Title = "", string Artist = "", string Album = "", string Genre = "", string Comment = "");

    internal sealed record Marker(Guid Id, string Name, long Frame);

    /// <summary>Persistierte UI-Zustände des Produkts: Loop-Bereich, Auswahl, Cursor, Zoom und Viewport.</summary>
    internal sealed record View(
        long? SelectionStart = null, long? SelectionEnd = null, long? CursorFrame = null,
        double? VerticalZoom = null, long? ViewportStart = null, long? ViewportFrames = null,
        bool LoopPlaybackEnabled = false, long LoopStartFrame = 0, long LoopFrameCount = 0, double? HorizontalZoom = null);
    internal sealed record Source(Guid Id, string Path, long LengthBytes, string Sha256, bool IsAsset = false, string? DisplayName = null);
    internal sealed record Track(Guid Id, string Name, double Gain, double Pan, bool Muted, bool Solo,
        Clip[] Clips, Effect[]? Effects = null,
        Vst? Instrument = null, string? InstrumentStateBase64 = null, string? InstrumentPattern = null,
        string? InstrumentCustomNotes = null, double? InstrumentBpm = null, bool EffectsBypassed = false);
    internal sealed record Clip(Guid Id, Guid SourceId, long StartFrame, double DurationScale,
        long SourceOffsetFrames = 0, long? SourceLengthFrames = null,
        double GainDb = 0, double FadeInMs = 0, double FadeOutMs = 0, string? Name = null, string? ColorHex = null,
        double? SourceBpm = null, double? TargetBpm = null, bool FollowProjectTempo = false);
    internal sealed record Effect(Guid Id, string Kind, bool Enabled, Settings Settings,
        Vst? Vst = null, string? StateBase64 = null);
    internal sealed record Settings(double GainDb, double Frequency, double Q, double ThresholdDb,
        double Ratio, double AttackMs, double ReleaseMs, double MakeupDb);
    // A VST reference is identification only. The loader resolves it from the local scanned cache;
    // a project never supplies a DLL/bundle path to execute.
    internal sealed record Vst(string ClassId, string Name, string Vendor);

    internal static byte[] Serialize(Manifest manifest)
    {
        Validate(manifest);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(manifest, Json);
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("Projektdatei ist zu groß.");
        return bytes;
    }

    internal static Manifest Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("Projektdatei ist zu groß.");
        using (var document = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 32 })) RejectDuplicateFields(document.RootElement);
        var manifest = JsonSerializer.Deserialize<Manifest>(bytes, Json)
            ?? throw new InvalidDataException("Projektdatei ist leer.");
        Validate(manifest);
        return manifest;
    }
    private static void RejectDuplicateFields(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            { if (!names.Add(property.Name)) throw new InvalidDataException("Doppeltes Projektfeld: " + property.Name); RejectDuplicateFields(property.Value); }
        }
        else if (element.ValueKind == JsonValueKind.Array) foreach (var value in element.EnumerateArray()) RejectDuplicateFields(value);
    }

    internal static Settings From(EffectSettings s) => new(s.GainDb, s.Frequency, s.Q, s.ThresholdDb, s.Ratio, s.AttackMs, s.ReleaseMs, s.MakeupDb);
    internal static EffectSettings ToSettings(Settings s) => new()
    {
        GainDb = s.GainDb, Frequency = s.Frequency, Q = s.Q, ThresholdDb = s.ThresholdDb,
        Ratio = s.Ratio, AttackMs = s.AttackMs, ReleaseMs = s.ReleaseMs, MakeupDb = s.MakeupDb
    };

    private static void Validate(Manifest value)
    {
        if (value.FormatVersion is not (Version or 4 or 3 or LegacyVersion)) throw new InvalidDataException("Nicht unterstützte Projektversion.");
        if (string.IsNullOrWhiteSpace(value.Name) || value.Name.Length > 256 || value.SampleRate is < 8000 or > 384000 ||
            !double.IsFinite(value.Bpm) || value.Bpm is < 30 or > 300 || value.BeatsPerBar is < 1 or > 32 ||
            value.BeatUnit is not (1 or 2 or 4 or 8 or 16) || value.Sources is null || value.Tracks is null ||
            value.Sources.Length > 10000 || value.Tracks.Length > 1000)
            throw new InvalidDataException("Ungültige Projekteinstellungen.");
        var ids = new HashSet<Guid>(); var sourceIds = new HashSet<Guid>();
        foreach (var source in value.Sources)
        {
            if (source is null || source.Id == Guid.Empty || !ids.Add(source.Id) || string.IsNullOrWhiteSpace(source.Path) ||
                source.Path.Length > 32767 || source.LengthBytes < 0 || source.Sha256 is null || source.Sha256.Length != 64 ||
                !source.Sha256.All(Uri.IsHexDigit) || Uri.TryCreate(source.Path, UriKind.Absolute, out var uri) && !uri.IsFile ||
                source.DisplayName is { Length: > 256 })
                throw new InvalidDataException("Ungültige Projektquelle.");
            sourceIds.Add(source.Id);
        }
        var clips = 0;
        foreach (var track in value.Tracks)
        {
            if (track is null || track.Id == Guid.Empty || !ids.Add(track.Id) || string.IsNullOrWhiteSpace(track.Name) || track.Name.Length > 256 ||
                !double.IsFinite(track.Gain) || track.Gain is < 0 or > 4 || !double.IsFinite(track.Pan) || track.Pan is < -1 or > 1 ||
                track.Muted && track.Solo || track.Clips is null || track.Effects is { Length: > 128 })
                throw new InvalidDataException("Ungültige Projektspur.");
            clips = checked(clips + track.Clips.Length); if (clips > 100000) throw new InvalidDataException("Zu viele Clips.");
            foreach (var clip in track.Clips)
                if (clip is null || clip.Id == Guid.Empty || !ids.Add(clip.Id) || !sourceIds.Contains(clip.SourceId) || clip.StartFrame < 0 ||
                    (value.FormatVersion < 5 && (clip.SourceOffsetFrames != 0 || clip.SourceLengthFrames is not null)) ||
                    clip.SourceOffsetFrames < 0 || clip.SourceLengthFrames is <= 0 || !double.IsFinite(clip.DurationScale) || clip.DurationScale is <= 0 or > 100 ||
                    !double.IsFinite(clip.GainDb) || clip.GainDb is < -60 or > 24 ||
                    !double.IsFinite(clip.FadeInMs) || clip.FadeInMs is < 0 or > 600000 ||
                    !double.IsFinite(clip.FadeOutMs) || clip.FadeOutMs is < 0 or > 600000 || clip.Name is { Length: > 256 } ||
                    clip.ColorHex is not null && (clip.ColorHex.Length != 7 || clip.ColorHex[0] != '#' || !clip.ColorHex[1..].All(Uri.IsHexDigit)) ||
                    clip.SourceBpm.HasValue && (!double.IsFinite(clip.SourceBpm.Value) || clip.SourceBpm.Value is < 30 or > 300) ||
                    clip.TargetBpm.HasValue && (!double.IsFinite(clip.TargetBpm.Value) || clip.TargetBpm.Value is < 30 or > 300) ||
                    clip.FollowProjectTempo && (!clip.SourceBpm.HasValue || !clip.TargetBpm.HasValue))
                    throw new InvalidDataException("Ungültiger Projektclip.");
            foreach (var effect in track.Effects ?? Array.Empty<Effect>()) ValidateEffect(effect, ids);
            ValidateTrackInstrument(track);
        }
        if (value.MasterEffects is { Length: > 128 }) throw new InvalidDataException("Zu viele Master-Effekte.");
        foreach (var effect in value.MasterEffects ?? Array.Empty<Effect>()) ValidateEffect(effect, ids);
        if (value.ProjectId == Guid.Empty) throw new InvalidDataException("Ungültige Projektidentität.");
        if (value.View is { } view) ValidateView(view);
    }

    private static void ValidateView(View view)
    {
        if (view.SelectionStart is < 0 || view.SelectionEnd is < 0 || view.CursorFrame is < 0 ||
            view.ViewportStart is < 0 || view.ViewportFrames is <= 0 ||
            view.LoopStartFrame < 0 || view.LoopFrameCount < 0 ||
            view.SelectionStart.HasValue != view.SelectionEnd.HasValue || view.SelectionEnd < view.SelectionStart ||
            view.LoopStartFrame > long.MaxValue - view.LoopFrameCount)
            throw new InvalidDataException("Ungültiger Projektansichtszustand.");
        if (view.VerticalZoom is { } zoom && (!double.IsFinite(zoom) || zoom is < 0.25 or > 16))
            throw new InvalidDataException("Ungültiger Projekt-Zoom.");
        if (view.HorizontalZoom is { } horizontal && (!double.IsFinite(horizontal) || horizontal is < 16 or > 256))
            throw new InvalidDataException("Ungültiger horizontaler Projekt-Zoom.");
    }

    private static void ValidateEffect(Effect effect, HashSet<Guid> ids)
    {
        if (effect is null || effect.Id == Guid.Empty || !ids.Add(effect.Id) || !Enum.TryParse<NativeEffectKind>(effect.Kind, out _) || effect.Settings is null ||
            !double.IsFinite(effect.Settings.GainDb) || !double.IsFinite(effect.Settings.Frequency) || !double.IsFinite(effect.Settings.Q) ||
            !double.IsFinite(effect.Settings.ThresholdDb) || !double.IsFinite(effect.Settings.Ratio) || !double.IsFinite(effect.Settings.AttackMs) ||
            !double.IsFinite(effect.Settings.ReleaseMs) || !double.IsFinite(effect.Settings.MakeupDb)) throw new InvalidDataException("Ungültiger Effekt.");
        if (effect.Vst is not null && (string.IsNullOrWhiteSpace(effect.Vst.ClassId) || effect.Vst.ClassId.Length > 256 || effect.Vst.Name.Length > 256 || effect.Vst.Vendor.Length > 256))
            throw new InvalidDataException("Ungültige VST3-Referenz.");
        if (effect.StateBase64 is not null)
        {
            try { if (Convert.FromBase64String(effect.StateBase64).Length > MaximumPluginStateBytes) throw new InvalidDataException("VST3-State ist zu groß."); }
            catch (FormatException) { throw new InvalidDataException("Ungültiger VST3-State."); }
        }
    }

    private static void ValidateTrackInstrument(Track track)
    {
        if (track.Instrument is { } inst && (string.IsNullOrWhiteSpace(inst.ClassId) || inst.ClassId.Length > 256 || inst.Name.Length > 256 || inst.Vendor.Length > 256))
            throw new InvalidDataException("Ungültige VST3-Instrument-Referenz.");
        if (track.InstrumentStateBase64 is not null)
        {
            try { if (Convert.FromBase64String(track.InstrumentStateBase64).Length > MaximumPluginStateBytes) throw new InvalidDataException("VST3-Instrument-State ist zu groß."); }
            catch (FormatException) { throw new InvalidDataException("Ungültiger VST3-Instrument-State."); }
        }
        if (track.InstrumentPattern is not null && !Enum.TryParse<InstrumentPattern>(track.InstrumentPattern, out _))
            throw new InvalidDataException("Ungültiges Instrumenten-Muster.");
        if (track.InstrumentCustomNotes is { Length: > MaximumBytes })
            throw new InvalidDataException("MIDI-Notendaten sind zu groß.");
        if (track.InstrumentBpm is { } bpm && (!double.IsFinite(bpm) || bpm is < 30 or > 300))
            throw new InvalidDataException("Ungültige Instrumenten-BPM.");
    }

    internal static void ValidateMarkers(Marker[]? markers)
    {
        if (markers is null) return;
        foreach (var marker in markers)
        {
            if (marker is null || marker.Id == Guid.Empty || string.IsNullOrWhiteSpace(marker.Name) || marker.Name.Length > 256 || marker.Frame < 0)
                throw new InvalidDataException("Ungültiger Projekt-Marker.");
        }
    }

    internal static void ValidateMetadata(Metadata? metadata)
    {
        if (metadata is null) return;
        if (metadata.Title.Length > 256 || metadata.Artist.Length > 256 || metadata.Album.Length > 256 ||
            metadata.Genre.Length > 128 || metadata.Comment.Length > 2048)
            throw new InvalidDataException("Projekt-Metadaten überschreiten die zulässige Länge.");
    }
}
