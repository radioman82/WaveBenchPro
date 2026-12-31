using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NAudio.Vst3;
using WaveBenchPro.Mcp;

namespace WaveBenchPro;

public sealed record VstProgramInfo(
    int GlobalIndex,
    int ListIndex,
    int ProgramIndexInList,
    string Name,
    string ListName);

public sealed record VstProgramQueryResult(
    string InstrumentName,
    IReadOnlyList<VstProgramInfo> Programs,
    IReadOnlyList<DiscoveredVstPreset> DiscoveredPresets,
    bool HasNamedPrograms,
    string? InfoMessage);

/// <summary>
/// Queries all VST3 ProgramLists and .vstpreset files for an instrument descriptor.
/// </summary>
public static class VstProgramQuery
{
    private static readonly Regex XmlAttrNameRegex = new(
        @"\b(?:presetName|programName|patchName|currentName|currentPreset|activePreset|preset_name|program_name)\s*=\s*""([^""\r\n]{1,64})""",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex XmlElemNameRegex = new(
        @"<(?:presetName|programName|patchName|currentName|currentPreset|preset_name|program_name)>\s*([^<\r\n]{1,64})\s*</",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex JsonNameRegex = new(
        @"""(?:preset_name|presetName|program_name|programName|patchName|currentPreset|activePreset)""\s*:\s*""([^""\r\n]{1,64})""",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool IsGenericProgramName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return true;
        var trimmed = name.Trim();
        return trimmed.StartsWith("ProgramChange", StringComparison.OrdinalIgnoreCase)
               || trimmed.StartsWith("MIDI Channel", StringComparison.OrdinalIgnoreCase)
               || trimmed.Equals("Init", StringComparison.OrdinalIgnoreCase)
               || trimmed.Equals("Default", StringComparison.OrdinalIgnoreCase)
               || trimmed.Equals("Preset", StringComparison.OrdinalIgnoreCase)
               || Regex.IsMatch(trimmed, @"^(?:Program|Preset|Patch)\s*\d+$", RegexOptions.IgnoreCase);
    }

    /// <summary>
    /// Best-effort vendor-neutral lookup of an active patch name inside a serialized VST3 state chunk
    /// (supports embedded XML attributes/elements and JSON fields commonly emitted by synth plugins).
    /// </summary>
    public static string? ExtractPatchNameFromState(byte[]? state)
    {
        if (state is null || state.Length == 0) return null;
        // Scan up to 256 KiB of state bytes to avoid excessive allocations on huge sampler blobs.
        int scanLen = Math.Min(state.Length, 256 * 1024);
        var text = Encoding.UTF8.GetString(state, 0, scanLen);

        foreach (var regex in new[] { XmlAttrNameRegex, XmlElemNameRegex, JsonNameRegex })
        {
            foreach (Match match in regex.Matches(text))
            {
                var candidate = SanitizeCandidateName(match.Groups[1].Value);
                if (candidate is not null) return candidate;
            }
        }
        return null;
    }

    private static string? SanitizeCandidateName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var cleaned = raw.Trim();
        if (cleaned.Length is 0 or > 64) return null;
        if (cleaned.Contains('/') || cleaned.Contains('\\')) return null;
        if (cleaned.Any(c => char.IsControl(c))) return null;
        if (IsGenericProgramName(cleaned)) return null;
        return cleaned;
    }

    /// <summary>
    /// Resolves the active program/preset name for plugins that may not update CurrentProgram.
    /// Prefers an explicitly requested program index, checks serialized state chunks when CurrentProgram
    /// is missing/zero/generic, and otherwise falls back to ProgramLists[currentProgram].
    /// </summary>
    public static string? ResolveActiveProgramName(
        IReadOnlyList<string>? firstProgramList,
        int currentProgram,
        Func<byte[]?>? saveStateFallback = null,
        int? lastRequestedProgramIndex = null)
    {
        if (lastRequestedProgramIndex.HasValue &&
            firstProgramList is not null &&
            lastRequestedProgramIndex.Value >= 0 &&
            lastRequestedProgramIndex.Value < firstProgramList.Count)
        {
            var requested = firstProgramList[lastRequestedProgramIndex.Value]?.Trim();
            if (!IsGenericProgramName(requested))
                return requested;
        }

        string? listedName = firstProgramList is not null && currentProgram >= 0 && currentProgram < firstProgramList.Count
            ? firstProgramList[currentProgram]?.Trim()
            : null;

        bool shouldProbeState = string.IsNullOrWhiteSpace(listedName)
                                || IsGenericProgramName(listedName)
                                || currentProgram <= 0;

        if (shouldProbeState && saveStateFallback is not null)
        {
            try
            {
                var fromState = ExtractPatchNameFromState(saveStateFallback());
                if (!string.IsNullOrWhiteSpace(fromState))
                    return fromState;
            }
            catch (Exception ex)
            {
                DiagnosticsLog.TraceCatch(ex, "VstProgramQuery.ResolveActiveProgramName.SaveState");
            }
        }

        return string.IsNullOrWhiteSpace(listedName) ? null : listedName;
    }

    public static IReadOnlyList<VstProgramInfo> EnumerateProgramLists(
        IReadOnlyList<(string ListName, IReadOnlyList<string> Programs)> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        var result = new List<VstProgramInfo>();
        int globalIndex = 0;
        for (int listIdx = 0; listIdx < lists.Count; listIdx++)
        {
            var (listName, programs) = lists[listIdx];
            if (programs is null) continue;
            for (int progIdx = 0; progIdx < programs.Count; progIdx++)
            {
                var name = string.IsNullOrWhiteSpace(programs[progIdx])
                    ? $"Program {globalIndex}"
                    : programs[progIdx].Trim();
                result.Add(new VstProgramInfo(
                    globalIndex,
                    listIdx,
                    progIdx,
                    name,
                    string.IsNullOrWhiteSpace(listName) ? $"List {listIdx}" : listName));
                globalIndex++;
            }
        }
        return result;
    }

    public static VstProgramQueryResult List(Vst3InstrumentDescriptor descriptor, int sampleRate = 44100)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        var presets = VstAudioProbe.DiscoverPresets(descriptor.Name, descriptor.Vendor, maxResults: int.MaxValue);
        try
        {
            var module = Vst3ModulePool.GetOrLoad(descriptor.Path);
            var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, descriptor.ClassInfo.ClassId);
            using var plugin = module.CreatePlugin(classInfo, sampleRate, 512);
            var lists = plugin.ProgramLists
                .Select(pl => (pl.Name ?? string.Empty, (IReadOnlyList<string>)pl.Programs))
                .ToList();
            var programs = EnumerateProgramLists(lists);
            bool hasNamed = programs.Any(p => !IsGenericProgramName(p.Name));

            string? info = programs.Count == 0
                ? CoreLocalization.GetResource("VstProgramQu_ThisPluginExposesNo")
                : null;

            return new VstProgramQueryResult(descriptor.Name, programs, presets, hasNamed, info);
        }
        catch (Exception ex)
        {
            return new VstProgramQueryResult(
                descriptor.Name,
                Array.Empty<VstProgramInfo>(),
                presets,
                false,
                CoreLocalization.Format("VstProgramQu_CouldNotQueryProgram", ex.Message));
        }
    }
}