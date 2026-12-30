using System;
using System.Collections.Generic;
using System.Linq;

namespace WaveBenchPro;

/// <summary>
/// Intelligent preset matching engine per Section 5 of the SampleFactory specification.
/// </summary>
public static class SampleFactoryMatcher
{
    public const int TopAlternativesCount = 10;

    public static readonly (int Midi, string Label)[] RegisterChoices =
    [
        (24, "C1 (MIDI 24)"),
        (36, "C2 (MIDI 36)"),
        (48, "C3 (MIDI 48)"),
        (60, "C4 (MIDI 60)")
    ];

    public static StyleRenderProfile ResolveEffectiveProfile(StyleRenderProfile blueprintProfile, int? baseMidiOverride)
    {
        ArgumentNullException.ThrowIfNull(blueprintProfile);
        if (!baseMidiOverride.HasValue) return blueprintProfile;
        int clamped = Math.Clamp(baseMidiOverride.Value, 24, 84);
        if (clamped == blueprintProfile.BaseMidi) return blueprintProfile;
        return new StyleRenderProfile
        {
            Mode = blueprintProfile.Mode,
            BaseMidi = clamped,
            Octaves = blueprintProfile.Octaves,
            HoldSec = blueprintProfile.HoldSec,
            TotalSec = blueprintProfile.TotalSec,
            ChordTypes = blueprintProfile.ChordTypes
        };
    }

    public static string FormatRegisterLabel(int baseMidi) => baseMidi switch
    {
        24 => "C1",
        36 => "C2",
        48 => "C3",
        60 => "C4",
        _ => SampleFactoryWorkspace.MidiToNoteSlug(baseMidi)
    };

    public static List<SlotCandidate> RankCandidates(
        StyleSlotBlueprint slot,
        IReadOnlyList<CatalogPresetRecord> catalog)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentNullException.ThrowIfNull(catalog);

        var rules = slot.MatchRules ?? new StyleMatchRules();
        var profileMode = (slot.RenderProfile?.Mode ?? "unique_chords").Trim().ToLowerInvariant();
        var allowedTypes = new HashSet<string>(
            rules.Types.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim()),
            StringComparer.OrdinalIgnoreCase);
        var preferredSynths = rules.PreferredSynths
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .ToList();
        var boostKeywords = rules.BoostKeywords
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => k.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var blockKeywords = rules.BlockKeywords
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => k.Trim())
            .ToList();

        var scored = new List<SlotCandidate>();
        foreach (var preset in catalog)
        {
            if (!preset.ReadyToRender) continue;
            var recMode = (preset.RecommendedMode ?? string.Empty).Trim().ToLowerInvariant();
            if (recMode == "skip") continue;

            // Disqualification 1: chord slot must never receive mono/single_notes presets.
            if (profileMode == "unique_chords" && recMode == "single_notes") continue;

            var haystack = string.Join(" ",
                preset.PresetName,
                preset.Subtype,
                preset.Styles,
                preset.Genres,
                preset.Characteristics,
                preset.Comment);

            // Disqualification 2: block keywords in any metadata text field.
            bool blocked = false;
            foreach (var bk in blockKeywords)
            {
                if (haystack.Contains(bk, StringComparison.OrdinalIgnoreCase))
                {
                    blocked = true;
                    break;
                }
            }
            if (blocked) continue;

            int score = 0;

            // +40 if type matches one of match_rules.types
            if (allowedTypes.Count > 0 && allowedTypes.Contains(preset.Type.Trim()))
                score += 40;

            // +30 if instrument is in preferred_synths (+5 extra for #1)
            for (int i = 0; i < preferredSynths.Count; i++)
            {
                if (string.Equals(preferredSynths[i], preset.Instrument.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    score += 30;
                    if (i == 0) score += 5;
                    break;
                }
            }

            // +10 per boost_keyword hit in metadata text fields
            foreach (var kw in boostKeywords)
            {
                if (haystack.Contains(kw, StringComparison.OrdinalIgnoreCase))
                    score += 10;
            }

            // Avoid pure zero-relevance candidates when rules exist.
            if (score <= 0 && (allowedTypes.Count > 0 || preferredSynths.Count > 0 || boostKeywords.Count > 0))
                continue;

            scored.Add(new SlotCandidate
            {
                PresetId = preset.Id,
                Instrument = preset.Instrument,
                PresetName = preset.PresetName,
                Type = preset.Type,
                Subtype = preset.Subtype,
                Bank = preset.Bank,
                Comment = preset.Comment,
                RecommendedMode = preset.RecommendedMode ?? "unique_chords",
                Vst3Path = preset.Vst3Path,
                LocalPresetPath = preset.LocalPresetPath,
                Source = preset.Source ?? "generic",
                Score = score
            });
        }

        // Deduplicate by (Instrument, PresetName) keeping highest score, then take top 10.
        return scored
            .OrderByDescending(c => c.Score)
            .ThenBy(c => c.Instrument, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.PresetName, StringComparer.OrdinalIgnoreCase)
            .GroupBy(c => $"{c.Instrument.ToLowerInvariant()}|{c.PresetName.ToLowerInvariant()}")
            .Select(g => g.First())
            .Take(TopAlternativesCount)
            .ToList();
    }

    /// <summary>
    /// Builds or refreshes the style manifest without overwriting existing user-locked assignments.
    /// Flags has_better_suggestion when a newly installed VSTi outscores the active slot.
    /// </summary>
    public static StyleManifest BuildOrUpdateManifest(
        StyleBlueprint blueprint,
        IReadOnlyList<CatalogPresetRecord> catalog,
        StyleManifest? existing = null)
    {
        ArgumentNullException.ThrowIfNull(blueprint);
        ArgumentNullException.ThrowIfNull(catalog);

        var existingByRole = (existing?.Slots ?? new List<StyleManifestSlot>())
            .ToDictionary(s => s.Role, StringComparer.OrdinalIgnoreCase);

        var newSlots = new List<StyleManifestSlot>(blueprint.Slots.Count);
        foreach (var slotBp in blueprint.Slots)
        {
            var alternatives = RankCandidates(slotBp, catalog);
            var best = alternatives.FirstOrDefault();

            existingByRole.TryGetValue(slotBp.Role, out var prev);
            var manifestSlot = new StyleManifestSlot
            {
                Role = slotBp.Role,
                Label = slotBp.Label,
                Mode = slotBp.RenderProfile.Mode,
                BaseMidiOverride = prev?.BaseMidiOverride,
                Disabled = prev?.Disabled ?? false,
                UserLocked = prev?.UserLocked ?? false,
                Alternatives = alternatives
            };

            var effectiveProfile = ResolveEffectiveProfile(slotBp.RenderProfile, manifestSlot.BaseMidiOverride);
            if (prev?.Selected is not null && (prev.UserLocked || SampleFactoryWorkspace.IsPoolSlotReady(prev.PoolRelativeDir, effectiveProfile)))
            {
                // Keep existing selection intact; never silently overwrite!
                manifestSlot.Selected = prev.Selected;
                manifestSlot.PoolRelativeDir = prev.PoolRelativeDir
                    ?? SampleFactoryWorkspace.BuildPoolRelativeDir(prev.Selected.Instrument, prev.Selected.PresetName, effectiveProfile);

                if (best is not null &&
                    !string.Equals(best.PresetId, prev.Selected.PresetId, StringComparison.OrdinalIgnoreCase) &&
                    best.Score > prev.Selected.Score)
                {
                    manifestSlot.HasBetterSuggestion = true;
                    manifestSlot.Suggested = best;
                }
            }
            else if (best is not null)
            {
                manifestSlot.Selected = best;
                manifestSlot.PoolRelativeDir = SampleFactoryWorkspace.BuildPoolRelativeDir(best.Instrument, best.PresetName, effectiveProfile);
                manifestSlot.HasBetterSuggestion = false;
                manifestSlot.Suggested = null;
            }

            newSlots.Add(manifestSlot);
        }

        return new StyleManifest
        {
            StyleId = blueprint.StyleId,
            DisplayName = blueprint.DisplayName,
            DefaultBpm = blueprint.DefaultBpm,
            UpdatedUtc = DateTime.UtcNow,
            Slots = newSlots
        };
    }

    public static void ApplySlotAlternative(
        StyleBlueprint blueprint,
        StyleManifest manifest,
        string role,
        SlotCandidate chosen)
    {
        var slotBp = blueprint.Slots.FirstOrDefault(s => string.Equals(s.Role, role, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"Rolle '{role}' nicht im Stil '{blueprint.StyleId}' gefunden.");
        var slot = manifest.Slots.FirstOrDefault(s => string.Equals(s.Role, role, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"Slot '{role}' nicht im Manifest '{manifest.StyleId}' gefunden.");

        var effectiveProfile = ResolveEffectiveProfile(slotBp.RenderProfile, slot.BaseMidiOverride);
        slot.Selected = chosen;
        slot.PoolRelativeDir = SampleFactoryWorkspace.BuildPoolRelativeDir(chosen.Instrument, chosen.PresetName, effectiveProfile);
        slot.UserLocked = true;
        slot.HasBetterSuggestion = false;
        slot.Suggested = null;
        manifest.UpdatedUtc = DateTime.UtcNow;
    }

    public static void ApplySlotRegisterOverride(
        StyleBlueprint blueprint,
        StyleManifest manifest,
        string role,
        int? baseMidi)
    {
        ArgumentNullException.ThrowIfNull(blueprint);
        ArgumentNullException.ThrowIfNull(manifest);
        var slotBp = blueprint.Slots.FirstOrDefault(s => string.Equals(s.Role, role, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"Rolle '{role}' nicht im Stil '{blueprint.StyleId}' gefunden.");
        var slot = manifest.Slots.FirstOrDefault(s => string.Equals(s.Role, role, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"Slot '{role}' nicht im Manifest '{manifest.StyleId}' gefunden.");

        slot.BaseMidiOverride = baseMidi.HasValue ? Math.Clamp(baseMidi.Value, 24, 84) : null;
        if (slot.Selected is not null)
        {
            var effectiveProfile = ResolveEffectiveProfile(slotBp.RenderProfile, slot.BaseMidiOverride);
            slot.PoolRelativeDir = SampleFactoryWorkspace.BuildPoolRelativeDir(slot.Selected.Instrument, slot.Selected.PresetName, effectiveProfile);
        }
        slot.UserLocked = true;
        manifest.UpdatedUtc = DateTime.UtcNow;
    }

    public static SlotCandidate CreateExternalPresetCandidate(
        Vst3InstrumentDescriptor instrument,
        string presetPath,
        string role)
    {
        ArgumentNullException.ThrowIfNull(instrument);
        if (string.IsNullOrWhiteSpace(presetPath))
            throw new ArgumentException("Preset file path is required.", nameof(presetPath));
        var fullPath = System.IO.Path.GetFullPath(presetPath);
        if (!System.IO.File.Exists(fullPath))
            throw new System.IO.FileNotFoundException($"Preset file not found: {fullPath}", fullPath);
        if (!fullPath.EndsWith(".vstpreset", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Only .vstpreset files are supported.", nameof(presetPath));

        var hashBytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(fullPath.ToLowerInvariant()));
        var idSuffix = Convert.ToHexString(hashBytes)[..12].ToLowerInvariant();
        return new SlotCandidate
        {
            PresetId = $"ext:{idSuffix}",
            Instrument = instrument.Name,
            PresetName = System.IO.Path.GetFileNameWithoutExtension(fullPath),
            Type = role,
            Subtype = "external",
            Bank = "External",
            Comment = "External .vstpreset file (user-selected)",
            RecommendedMode = "single_notes",
            Vst3Path = instrument.Path,
            LocalPresetPath = fullPath,
            Source = "external_file",
            Score = 100
        };
    }

    public static (int Ready, int Missing, bool HasSuggestions) ComputeStyleStatus(
        StyleBlueprint blueprint,
        StyleManifest manifest)
    {
        int ready = 0, missing = 0;
        bool hasSuggestions = false;
        var slotBpMap = blueprint.Slots.ToDictionary(s => s.Role, StringComparer.OrdinalIgnoreCase);

        foreach (var slot in manifest.Slots)
        {
            if (slot.Disabled) continue;
            if (slot.HasBetterSuggestion) hasSuggestions = true;
            if (!slotBpMap.TryGetValue(slot.Role, out var bp)) continue;
            var effectiveProfile = ResolveEffectiveProfile(bp.RenderProfile, slot.BaseMidiOverride);
            if (SampleFactoryWorkspace.IsPoolSlotReady(slot.PoolRelativeDir, effectiveProfile))
                ready++;
            else
                missing++;
        }
        return (ready, missing, hasSuggestions);
    }
}