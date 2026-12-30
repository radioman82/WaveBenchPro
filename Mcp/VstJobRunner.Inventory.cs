using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using NAudio.Vst3;

namespace WaveBenchPro.Mcp;

internal static partial class VstJobRunner
{
    private static VstJobResult ExecuteInventoryInstrument(VstJobRequest req)
    {
        var pluginDir = string.IsNullOrWhiteSpace(req.PluginPath) ? null : Path.GetDirectoryName(req.PluginPath);
        var extraRoots = string.IsNullOrWhiteSpace(pluginDir) ? null : new[] { pluginDir };
        var presets = VstAudioProbe.DiscoverPresets(req.PluginName, req.Vendor, extraRoots, maxResults: int.MaxValue);

        var module = Vst3ModulePool.GetOrLoad(req.PluginPath);
        var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, req.ClassId);
        using var plugin = module.CreatePlugin(classInfo, req.SampleRate, 512);

        var lists = plugin.ProgramLists
            .Select(pl => (pl.Name ?? string.Empty, (IReadOnlyList<string>)pl.Programs))
            .ToList();
        var programs = VstProgramQuery.EnumerateProgramLists(lists);
        int maxPerInst = req.MaxPrograms > 0 ? req.MaxPrograms : int.MaxValue;
        bool hasOnlyGenericPrograms = programs.Count > 1 && programs.All(p =>
            string.IsNullOrWhiteSpace(p.Name) ||
            p.Name.StartsWith("ProgramChange", StringComparison.OrdinalIgnoreCase) ||
            p.Name.StartsWith("MIDI Channel", StringComparison.OrdinalIgnoreCase));

        // Always prioritize user-saved/discovered .vstpreset files first so generic ProgramChange lists never starve them.
        var presetsToProbe = presets.Take(maxPerInst).ToList();
        int remainingBudget = maxPerInst == int.MaxValue ? int.MaxValue : Math.Max(0, maxPerInst - presetsToProbe.Count);
        var programsToProbe = hasOnlyGenericPrograms && presetsToProbe.Count > 0
            ? programs.Take(Math.Min(2, remainingBudget)).ToList()
            : hasOnlyGenericPrograms
                ? programs.Take(Math.Min(4, maxPerInst)).ToList()
                : programs.Take(remainingBudget).ToList();
        int totalToProbe = programsToProbe.Count + presetsToProbe.Count;
        int doneProbe = 0;

        static void ReportProgress(int done, int total, string label)
        {
            Console.Out.WriteLine($"WB_PROGRESS|{done}|{total}|{label}");
            Console.Out.Flush();
        }

        VstAudioProbe.RegisterProbeSummary FastProbe(Vst3Plugin targetPlugin)
        {
            var c3Audio = Vst3OfflineRenderer.RenderInstrumentNotes(
                targetPlugin, req.SampleRate, [new MidiNoteEvent(48, 0.85f, 0.0, 0.25)], 0.45f);
            var c3 = VstAudioProbe.ClassifyInstrumentAudio(c3Audio, req.SampleRate);
            if (!c3.IsSilent && c3.LowEnergyRatio <= 0.35)
                return new VstAudioProbe.RegisterProbeSummary("C3", "C3", "C3", c3);

            var c2Audio = Vst3OfflineRenderer.RenderInstrumentNotes(
                targetPlugin, req.SampleRate, [new MidiNoteEvent(36, 0.85f, 0.0, 0.25)], 0.45f);
            var c2 = VstAudioProbe.ClassifyInstrumentAudio(c2Audio, req.SampleRate);
            if (!c2.IsSilent && (c3.IsSilent || c2.Rms >= c3.Rms))
                return new VstAudioProbe.RegisterProbeSummary("C2", "C2", c3.IsSilent ? "C2" : "C3", c2);

            return new VstAudioProbe.RegisterProbeSummary("C3", c2.IsSilent ? "C3" : "C2", "C3", c3);
        }

        if (programs.Count == 0 && presets.Count == 0)
        {
            var unsupported = new PresetInventoryInstrument(
                req.ClassId,
                req.PluginName,
                req.Vendor,
                req.PluginPath,
                File.Exists(req.PluginPath) ? File.GetLastWriteTimeUtc(req.PluginPath) : DateTime.MinValue,
                string.Empty,
                "unsupported",
                ProgramChangeEffective: false,
                PresetFileOnly: false,
                ErrorMessage: "Plugin exposes neither VST3 ProgramLists nor discoverable .vstpreset files.",
                LastProbedUtc: DateTime.UtcNow,
                Entries: Array.Empty<PresetInventoryEntry>());
            return new VstJobResult { Success = true, ResultJson = JsonSerializer.Serialize(unsupported) };
        }

        var entries = new List<PresetInventoryEntry>();
        var programHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? firstProgramHash = null;

        for (int i = 0; i < programsToProbe.Count; i++)
        {
            var prog = programsToProbe[i];
            doneProbe++;
            ReportProgress(doneProbe, totalToProbe, prog.Name);
            try
            {
                plugin.SendProgramChange(prog.GlobalIndex, 0);
                var reg = FastProbe(plugin);
                var p = reg.BestProfile;
                if (!string.IsNullOrWhiteSpace(p.AudioHash))
                {
                    programHashes.Add(p.AudioHash);
                    firstProgramHash ??= p.AudioHash;
                }

                var status = p.IsSilent ? "silent" : "ok";
                var bucket = SampleBuckets.MapProfileToBucket(p);
                entries.Add(new PresetInventoryEntry(
                    $"prog_{prog.GlobalIndex}",
                    "program",
                    prog.GlobalIndex,
                    prog.Name,
                    PresetPath: null,
                    VendorFolder: null,
                    Status: status,
                    SuggestedRole: p.SuggestedRole,
                    Bucket: bucket,
                    BestRegister: reg.BestRegister,
                    RegisterLow: reg.RegisterLow,
                    RegisterHigh: reg.RegisterHigh,
                    AttackMs: p.AttackMs,
                    SustainRatio: p.SustainRatio,
                    LowEnergyRatio: p.LowEnergyRatio,
                    HighEnergyRatio: p.HighEnergyRatio,
                    ZeroCrossingRate: p.ZeroCrossingRate,
                    Peak: p.Peak,
                    Rms: p.Rms,
                    AudioHash: p.AudioHash,
                    IsSilent: p.IsSilent,
                    ErrorMessage: null,
                    ProbedUtc: DateTime.UtcNow));
            }
            catch (Exception ex)
            {
                entries.Add(new PresetInventoryEntry(
                    $"prog_{prog.GlobalIndex}",
                    "program",
                    prog.GlobalIndex,
                    prog.Name,
                    null,
                    null,
                    "failed",
                    null,
                    null,
                    null,
                    null,
                    null,
                    0, 0, 0, 0, 0, 0, 0,
                    null,
                    false,
                    ex.Message,
                    DateTime.UtcNow));
            }
        }

        bool allGenericProgramNames = programsToProbe.Count > 1 && programsToProbe.All(p =>
            string.IsNullOrWhiteSpace(p.Name) ||
            p.Name.StartsWith("ProgramChange", StringComparison.OrdinalIgnoreCase) ||
            p.Name.StartsWith("MIDI Channel", StringComparison.OrdinalIgnoreCase));

        bool profilesNearlyIdentical = false;
        var probedProgramEntries = entries.Where(e => e.SourceKind == "program" && !e.IsSilent).ToList();
        if (allGenericProgramNames && probedProgramEntries.Count > 1)
        {
            var first = probedProgramEntries[0];
            profilesNearlyIdentical = probedProgramEntries.Skip(1).All(e =>
                Math.Abs(e.Rms - first.Rms) < 0.025f &&
                Math.Abs(e.AttackMs - first.AttackMs) < 8.0 &&
                Math.Abs(e.LowEnergyRatio - first.LowEnergyRatio) < 0.025 &&
                Math.Abs(e.HighEnergyRatio - first.HighEnergyRatio) < 0.025 &&
                Math.Abs(e.ZeroCrossingRate - first.ZeroCrossingRate) < 0.015);
        }

        bool programChangeEffective = programsToProbe.Count <= 1 || (programHashes.Count > 1 && !profilesNearlyIdentical);
        bool presetFileOnly = programsToProbe.Count > 1 && (programHashes.Count <= 1 || profilesNearlyIdentical);
        if (presetFileOnly)
        {
            bool keptFirst = false;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].SourceKind != "program") continue;
                if (!keptFirst) { keptFirst = true; continue; }
                entries[i] = entries[i] with { Status = "duplicate-of-first" };
            }
        }

        for (int i = 0; i < presetsToProbe.Count; i++)
        {
            var preset = presetsToProbe[i];
            doneProbe++;
            ReportProgress(doneProbe, totalToProbe, preset.Name);
            try
            {
                plugin.LoadPreset(preset.Path);
                var reg = FastProbe(plugin);
                var p = reg.BestProfile;
                var status = p.IsSilent ? "silent" : "ok";
                var bucket = SampleBuckets.MapProfileToBucket(p);
                entries.Add(new PresetInventoryEntry(
                    $"preset_{i}",
                    "vstpreset",
                    ProgramIndex: null,
                    ProgramName: preset.Name,
                    PresetPath: preset.Path,
                    VendorFolder: preset.VendorFolder ?? preset.Category,
                    Status: status,
                    SuggestedRole: p.SuggestedRole,
                    Bucket: bucket,
                    BestRegister: reg.BestRegister,
                    RegisterLow: reg.RegisterLow,
                    RegisterHigh: reg.RegisterHigh,
                    AttackMs: p.AttackMs,
                    SustainRatio: p.SustainRatio,
                    LowEnergyRatio: p.LowEnergyRatio,
                    HighEnergyRatio: p.HighEnergyRatio,
                    ZeroCrossingRate: p.ZeroCrossingRate,
                    Peak: p.Peak,
                    Rms: p.Rms,
                    AudioHash: p.AudioHash,
                    IsSilent: p.IsSilent,
                    ErrorMessage: null,
                    ProbedUtc: DateTime.UtcNow));
            }
            catch (Exception ex)
            {
                entries.Add(new PresetInventoryEntry(
                    $"preset_{i}",
                    "vstpreset",
                    null,
                    preset.Name,
                    preset.Path,
                    preset.VendorFolder ?? preset.Category,
                    "failed",
                    null, null, null, null, null,
                    0, 0, 0, 0, 0, 0, 0,
                    null, false, ex.Message, DateTime.UtcNow));
            }
        }

        var instStatus = presetFileOnly ? "presetFileOnly" : "ok";
        var resultPayload = new PresetInventoryInstrument(
            req.ClassId,
            req.PluginName,
            req.Vendor,
            req.PluginPath,
            File.Exists(req.PluginPath) ? File.GetLastWriteTimeUtc(req.PluginPath) : DateTime.MinValue,
            string.Empty,
            instStatus,
            programChangeEffective,
            presetFileOnly,
            ErrorMessage: null,
            LastProbedUtc: DateTime.UtcNow,
            Entries: entries);

        return new VstJobResult { Success = true, ResultJson = JsonSerializer.Serialize(resultPayload) };
    }
}