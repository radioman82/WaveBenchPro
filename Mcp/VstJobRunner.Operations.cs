using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using NAudio.Vst3;

namespace WaveBenchPro.Mcp;

internal static partial class VstJobRunner
{
    private static VstJobResult ExecuteRenderInstrumentClip(VstJobRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.OutputWavPath))
            throw new ArgumentException("OutputWavPath fehlt.");

        var customNotes = req.Notes?.Select(n => new MidiNoteEvent(n.Pitch, n.Velocity, n.StartSec, n.DurSec)).ToList();
        var maxEndSeconds = customNotes is { Count: > 0 } ? customNotes.Max(n => n.StartSeconds + n.DurationSeconds) : 0;
        var pattern = ParsePattern(req.Pattern);

        var module = Vst3ModulePool.GetOrLoad(req.PluginPath);
        var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, req.ClassId);
        Vst3Plugin? plugin = null;
        try
        {
            plugin = module.CreatePlugin(classInfo, req.SampleRate, 512);
        }
        catch (Exception ex) when (Vst3MultiOutRenderer.IsMultiOutBusError(ex))
        {
            float[] multiSamples;
            string patName;
            if (customNotes is not null)
            {
                multiSamples = Vst3MultiOutRenderer.RenderNotes(req.PluginPath, req.ClassId, req.SampleRate, req.Bpm, customNotes, (float)(maxEndSeconds + 1.0));
                patName = "CustomMIDI";
            }
            else
            {
                var notes = Vst3OfflineRenderer.GetPatternNotes(pattern, req.Bpm, out var durSec);
                multiSamples = Vst3MultiOutRenderer.RenderNotes(req.PluginPath, req.ClassId, req.SampleRate, req.Bpm, notes, durSec + 1.0f);
                patName = pattern.ToString();
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(req.OutputWavPath))!);
            using var doc = AudioDocument.FromSamples(multiSamples, 2, req.SampleRate);
            doc.SaveAsWave(req.OutputWavPath);
            return new VstJobResult { Success = true, PatternName = patName, FrameCount = doc.FrameCount };
        }
        using var ownedPlugin = plugin;

        if (req.PresetState is { Length: > 0 })
        {
            plugin.LoadState(req.PresetState);
            Vst3OfflineRenderer.WarmupPlugin(plugin, req.SampleRate, blocks: 3);
        }

        if (!string.IsNullOrWhiteSpace(req.PresetPath))
        {
            if (!File.Exists(req.PresetPath)) throw new FileNotFoundException($"Preset-Datei nicht gefunden: {req.PresetPath}");
            plugin.LoadPreset(req.PresetPath);
            Vst3OfflineRenderer.WarmupPlugin(plugin, req.SampleRate, blocks: 3);
        }

        string? programWarning = null;
        if (req.ProgramIndex.HasValue)
        {
            plugin.SendProgramChange(req.ProgramIndex.Value, 0);
        }
        else if (!string.IsNullOrWhiteSpace(req.ProgramName))
        {
            var allPrograms = new List<(int Index, string Name)>();
            int? matchedIndex = null;
            foreach (var pl in plugin.ProgramLists)
            {
                for (int idx = 0; idx < pl.Programs.Count; idx++)
                {
                    var pname = pl.Programs[idx] ?? string.Empty;
                    allPrograms.Add((idx, pname));
                    if (!matchedIndex.HasValue && pname.Contains(req.ProgramName, StringComparison.OrdinalIgnoreCase))
                        matchedIndex = idx;
                }
                if (matchedIndex.HasValue) break;
            }
            if (!matchedIndex.HasValue)
            {
                var words = req.ProgramName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (words.Length > 1)
                {
                    var wordMatch = allPrograms.FirstOrDefault(p => words.All(w => p.Name.Contains(w, StringComparison.OrdinalIgnoreCase)));
                    if (!string.IsNullOrEmpty(wordMatch.Name)) matchedIndex = wordMatch.Index;
                }
            }
            bool onlyGenericPrograms = allPrograms.Count <= 1 || allPrograms.All(p =>
                string.IsNullOrWhiteSpace(p.Name) ||
                p.Name.StartsWith("ProgramChange", StringComparison.OrdinalIgnoreCase) ||
                p.Name.StartsWith("MIDI Channel", StringComparison.OrdinalIgnoreCase));
            if (matchedIndex.HasValue)
            {
                plugin.SendProgramChange(matchedIndex.Value, 0);
            }
            else if (onlyGenericPrograms)
            {
                programWarning = $"Plugin '{req.PluginName}' does not expose named presets via VST3 ProgramLists (only generic entries); rendered with the current/default preset.";
            }
            else
            {
                var sampleNames = string.Join(", ", allPrograms.Where(p => !string.IsNullOrWhiteSpace(p.Name)).Take(25).Select(p => $"'{p.Name}'"));
                throw new KeyNotFoundException($"Program/preset '{req.ProgramName}' not found in {req.PluginName}. Available presets (sample): {sampleNames}");
            }
        }

        if (req.Parameters is not null)
        {
            foreach (var ps in req.Parameters)
            {
                Vst3Parameter? targetParam = ps.Id.HasValue
                    ? plugin.Parameters.FirstOrDefault(x => x.Id == ps.Id.Value)
                    : !string.IsNullOrWhiteSpace(ps.Name)
                        ? plugin.Parameters.FirstOrDefault(x => x.Title.Contains(ps.Name, StringComparison.OrdinalIgnoreCase))
                        : null;
                if (targetParam != null && !targetParam.IsReadOnly)
                    targetParam.NormalizedValue = Math.Clamp(ps.Value, 0.0, 1.0);
            }
        }

        float[] rendered;
        string finalPattern;
        if (customNotes is not null)
        {
            var dur = req.TotalDurationSeconds is > 0
                ? (float)req.TotalDurationSeconds.Value
                : (float)(maxEndSeconds + 1.0);
            rendered = req.SeamlessLoop
                ? Vst3OfflineRenderer.RenderSeamlessLoopNotes(plugin, req.SampleRate, customNotes, dur)
                : Vst3OfflineRenderer.RenderInstrumentNotes(plugin, req.SampleRate, customNotes, dur);
            finalPattern = "CustomMIDI";
        }
        else
        {
            rendered = Vst3OfflineRenderer.RenderInstrumentPattern(plugin, req.SampleRate, pattern);
            finalPattern = pattern.ToString();
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(req.OutputWavPath))!);
        using var outDoc = AudioDocument.FromSamples(rendered, 2, req.SampleRate);
        outDoc.SaveAsWave(req.OutputWavPath);
        return new VstJobResult
        {
            Success = true,
            PatternName = finalPattern,
            ProgramWarning = programWarning,
            FrameCount = outDoc.FrameCount
        };
    }

    private static VstJobResult ExecuteLoadVstPreset(VstJobRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.PresetPath) || !File.Exists(req.PresetPath))
            throw new FileNotFoundException($"Preset-Datei nicht gefunden: {req.PresetPath}");

        var module = Vst3ModulePool.GetOrLoad(req.PluginPath);
        var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, req.ClassId);
        using var plugin = module.CreatePlugin(classInfo, req.SampleRate > 0 ? req.SampleRate : 44100, 512);
        plugin.LoadPreset(req.PresetPath);
        Vst3OfflineRenderer.WarmupPlugin(plugin, req.SampleRate > 0 ? req.SampleRate : 44100, blocks: 3);
        var state = plugin.SaveState();
        var payload = new
        {
            state_base64 = state is { Length: > 0 } ? Convert.ToBase64String(state) : null,
            state_bytes = state?.Length ?? 0
        };
        return new VstJobResult { Success = true, ResultJson = JsonSerializer.Serialize(payload) };
    }

    private static VstJobResult ExecuteAuditionInstrument(VstJobRequest req)
    {
        var probeNotes = new[]
        {
            new MidiNoteEvent(48, 0.85f, 0.0, 0.25),
            new MidiNoteEvent(60, 0.85f, 0.28, 0.30)
        };
        var presets = req.IncludePresets ? VstAudioProbe.DiscoverPresets(req.PluginName, req.Vendor, maxResults: 16) : Array.Empty<DiscoveredVstPreset>();
        var module = Vst3ModulePool.GetOrLoad(req.PluginPath);
        var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, req.ClassId);
        using var plugin = module.CreatePlugin(classInfo, req.SampleRate, 512);

        var totalPrograms = plugin.ProgramLists.Sum(pl => pl.Programs.Count);
        var probeCount = totalPrograms > 0
            ? Math.Clamp(req.MaxPrograms, 1, Math.Min(32, totalPrograms - Math.Max(0, req.StartIndex)))
            : 1;

        var programNames = plugin.ProgramLists.SelectMany(pl => pl.Programs).ToList();
        var programResults = new List<object>();
        var hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < probeCount; i++)
        {
            var idx = Math.Max(0, req.StartIndex) + i;
            if (totalPrograms > 0) plugin.SendProgramChange(idx, 0);
            var samples = Vst3OfflineRenderer.RenderInstrumentNotes(plugin, req.SampleRate, probeNotes, 0.70f);
            var profile = VstAudioProbe.ClassifyInstrumentAudio(samples, req.SampleRate);
            hashes.Add(profile.AudioHash);
            programResults.Add(new
            {
                program_index = idx,
                program_name = idx < programNames.Count ? programNames[idx] : "Current",
                profile.IsSilent,
                profile.SuggestedRole,
                profile.AttackMs,
                profile.SustainRatio,
                profile.LowEnergyRatio,
                profile.HighEnergyRatio,
                profile.ZeroCrossingRate,
                profile.AudioHash
            });
        }

        var presetResults = new List<object>();
        foreach (var preset in presets)
        {
            try
            {
                plugin.LoadPreset(preset.Path);
                var samples = Vst3OfflineRenderer.RenderInstrumentNotes(plugin, req.SampleRate, probeNotes, 0.70f);
                var profile = VstAudioProbe.ClassifyInstrumentAudio(samples, req.SampleRate);
                presetResults.Add(new
                {
                    preset.Name,
                    preset.Category,
                    preset.Path,
                    profile.IsSilent,
                    profile.SuggestedRole,
                    profile.AttackMs,
                    profile.SustainRatio,
                    profile.LowEnergyRatio,
                    profile.HighEnergyRatio,
                    profile.ZeroCrossingRate
                });
            }
            catch (Exception ex)
            {
                presetResults.Add(new { preset.Name, preset.Category, preset.Path, error = ex.Message });
            }
        }

        var programChangeEffective = probeCount <= 1 || hashes.Count > 1;
        var payload = new
        {
            instrument = req.PluginName,
            program_change_effective = programChangeEffective,
            note = programChangeEffective
                ? "ProgramChange wechselt den Klang."
                : "ProgramChange liefert bei diesem Plugin identisches Audio (wird ignoriert); nutze .vstpreset-Dateien oder Parameter.",
            probed_programs = programResults,
            probed_vstpresets = presetResults
        };

        return new VstJobResult { Success = true, ResultJson = JsonSerializer.Serialize(payload) };
    }

    private static VstJobResult ExecuteAuditionEffect(VstJobRequest req)
    {
        var dry = VstAudioProbe.CreateEffectProbeInput(req.SampleRate);
        var module = Vst3ModulePool.GetOrLoad(req.PluginPath);
        var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, req.ClassId);
        var descriptor = new Vst3EffectDescriptor(req.PluginName, req.Vendor, req.PluginPath, classInfo, classInfo.SubCategories);

        if (!string.IsNullOrWhiteSpace(req.PresetPath))
        {
            if (!File.Exists(req.PresetPath)) throw new FileNotFoundException($"Preset-Datei nicht gefunden: {req.PresetPath}");
            using var plugin = module.CreatePlugin(classInfo, req.SampleRate, 512);
            plugin.LoadPreset(req.PresetPath);
        }

        var slot = new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.Gain, new EffectSettings(), true, descriptor);
        var warnings = new List<string>();
        var wet = TrackEffectChainRenderer.Process(dry, new[] { slot }, req.SampleRate, w => warnings.Add(w), failOnVstError: true);
        var profile = VstAudioProbe.ClassifyEffectAudio(dry, wet, req.SampleRate);

        var payload = new
        {
            effect = req.PluginName,
            preset_path = req.PresetPath,
            subCategories = classInfo.SubCategories,
            warnings,
            profile
        };

        return new VstJobResult { Success = true, ResultJson = JsonSerializer.Serialize(payload) };
    }

    private static VstJobResult ExecuteInspectInstrument(VstJobRequest req)
    {
        try
        {
            var module = Vst3ModulePool.GetOrLoad(req.PluginPath);
            var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, req.ClassId);
            using var plugin = module.CreatePlugin(classInfo, 44100, 512);

            var programLists = plugin.ProgramLists.Select(pl => new
            {
                id = pl.Id,
                name = pl.Name,
                program_count = pl.Programs.Count,
                programs = pl.Programs.Select((pname, idx) => new { index = idx, name = pname }).Take(128).ToArray(),
                drum_programs = pl.Programs
                    .Select((pname, idx) => new { index = idx, name = pname })
                    .Where(x => x.name.Contains("drum", StringComparison.OrdinalIgnoreCase) ||
                                x.name.Contains("kit", StringComparison.OrdinalIgnoreCase) ||
                                x.name.Contains("perc", StringComparison.OrdinalIgnoreCase) ||
                                x.name.Contains("808", StringComparison.OrdinalIgnoreCase) ||
                                x.name.Contains("909", StringComparison.OrdinalIgnoreCase))
                    .Take(32).ToArray()
            }).ToArray();

            var parameters = plugin.Parameters
                .Where(p => !p.IsHidden && !p.IsReadOnly)
                .Where(p => string.IsNullOrWhiteSpace(req.ParameterFilter) || p.Title.Contains(req.ParameterFilter, StringComparison.OrdinalIgnoreCase))
                .Take(Math.Clamp(req.MaxParameters, 1, 256))
                .Select(p => new
                {
                    id = p.Id,
                    title = p.Title,
                    units = p.Units,
                    normalized_value = Math.Round(p.NormalizedValue, 4),
                    display_value = p.DisplayValue
                }).ToArray();

            var discoveredPresets = VstAudioProbe.DiscoverPresets(req.PluginName, req.Vendor);
            var hasNamedPrograms = programLists.Any(pl => pl.programs.Any(p =>
                !string.IsNullOrWhiteSpace(p.name) &&
                !p.name.StartsWith("ProgramChange", StringComparison.OrdinalIgnoreCase) &&
                !p.name.StartsWith("MIDI Channel", StringComparison.OrdinalIgnoreCase)));

            var firstList = plugin.ProgramLists.Count > 0 ? plugin.ProgramLists[0].Programs : null;
            var resolvedProgramName = VstProgramQuery.ResolveActiveProgramName(
                firstList,
                plugin.CurrentProgram,
                () => plugin.SaveState());

            var payload = new
            {
                name = req.PluginName,
                vendor = req.Vendor,
                subCategories = req.SubCategories ?? "",
                role_hints = req.RoleHints ?? Array.Empty<string>(),
                supports_drums_or_percussion = req.HasDrums || programLists.Any(pl => pl.drum_programs.Length > 0),
                is_instrument = plugin.IsInstrument,
                input_channels = plugin.InputChannelCount,
                output_channels = plugin.OutputChannelCount,
                supports_program_change = plugin.SupportsProgramChange,
                has_named_vst3_programs = hasNamedPrograms,
                current_program = plugin.CurrentProgram,
                resolved_current_program_name = resolvedProgramName,
                program_lists = programLists,
                vstpresets = discoveredPresets.Select(p => new { p.Name, p.Category, p.Path }).ToArray(),
                total_parameters = plugin.Parameters.Count,
                parameters = parameters
            };

            return new VstJobResult { Success = true, ResultJson = JsonSerializer.Serialize(payload) };
        }
        catch (Exception ex) when (Vst3MultiOutRenderer.IsMultiOutBusError(ex))
        {
            var info = Vst3MultiOutRenderer.Inspect(req.PluginPath, req.ClassId);
            var payload = new
            {
                name = req.PluginName,
                vendor = req.Vendor,
                subCategories = req.SubCategories ?? "",
                role_hints = req.RoleHints ?? Array.Empty<string>(),
                supports_drums_or_percussion = true,
                multi_bus_fallback = true,
                audio_output_buses = info.AudioOutputBuses,
                event_input_buses = info.EventInputBuses,
                bus_names = info.BusNames
            };
            return new VstJobResult { Success = true, ResultJson = JsonSerializer.Serialize(payload) };
        }
    }

    private static InstrumentPattern ParsePattern(string? patternStr) => patternStr?.ToLowerInvariant() switch
    {
        "chordcmajor" or "chord" => InstrumentPattern.ChordCMajor,
        "chordaminor" => InstrumentPattern.ChordAMinor,
        "arpeggio" => InstrumentPattern.Arpeggio120Bpm,
        "notec2" or "bass" => InstrumentPattern.NoteC2Bass,
        "notec4" => InstrumentPattern.NoteC4High,
        "notec3" => InstrumentPattern.NoteC3Mid,
        _ => InstrumentPattern.Bassline120Bpm
    };
}