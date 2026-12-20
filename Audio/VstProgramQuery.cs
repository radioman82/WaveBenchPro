using System;
using System.Collections.Generic;
using System.Linq;
using NAudio.Vst3;
using WellenEditor.Mcp;

namespace WellenEditor;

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
            bool hasNamed = programs.Any(p =>
                !string.IsNullOrWhiteSpace(p.Name) &&
                !p.Name.StartsWith("ProgramChange", StringComparison.OrdinalIgnoreCase) &&
                !p.Name.StartsWith("MIDI Channel", StringComparison.OrdinalIgnoreCase));

            string? info = programs.Count == 0
                ? UiLocalization.T(
                    "Dieses Plugin stellt keine VST3-ProgramLists bereit; es wird das aktuelle Preset (oder .vstpreset-Dateien) verwendet.",
                    "This plugin exposes no VST3 ProgramLists; the current preset (or .vstpreset files) will be used.")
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
                UiLocalization.T(
                    $"Programmliste konnte nicht abgefragt werden: {ex.Message}",
                    $"Could not query program list: {ex.Message}"));
        }
    }
}
