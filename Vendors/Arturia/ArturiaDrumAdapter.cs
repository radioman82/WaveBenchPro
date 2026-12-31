using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WaveBenchPro;

/// <summary>
/// Arturia-specific scanner adapter (isolated from the vendor-blind renderer orchestrator).
/// Converts Arturia catalog entries (explicit Type=Drums + unmapped Type=8/Subtype=44)
/// into the neutral JSONL v1 extraction plan, including all known root-key and key-map exceptions.
/// </summary>
public static class ArturiaDrumAdapter
{
    private static readonly string[] CmiDrumBanks = ["DRUMS1", "DRUMS2", "CYMBALS1", "CYMBALS2", "PERCUSN1", "PERCUSN2"];
    private static readonly Regex LoopPattern = new(@"\b(loop|beat|groove|pattern|seq|sequence|arp|breakbeat|rhythm|tempo)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex KitPattern = new(@"\b(kit|drumkit|drums|606|707|808|909|linn|dmx|tr-?\d{3}|cr-?\d{2}|machine)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex StyleTagPattern = new(@"\b(80s|90s|disco|pop|synthwave|euro|techno|house|acid|industrial|analog|vintage|fm|digital|lofi|electro|funk)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string PlanFilePath => Path.Combine(SampleFactoryWorkspace.RootDir, "plans", "arturia_drums_plan.jsonl");

    public static List<NeutralDrumPresetJob> BuildPlan(
        IReadOnlyList<CatalogPresetRecord> catalog,
        IReadOnlyList<Vst3InstrumentDescriptor> vstCatalog,
        int sampleRate = 44100,
        double maxDurationSec = 6.0)
    {
        var vstByPath = vstCatalog.ToDictionary(v => v.Path, StringComparer.OrdinalIgnoreCase);
        var vstByName = vstCatalog
            .GroupBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var jobs = new List<NeutralDrumPresetJob>();
        foreach (var rec in catalog)
        {
            if (!string.Equals(rec.Source, "arturia", StringComparison.OrdinalIgnoreCase))
                continue;

            bool isExplicitDrum = string.Equals(rec.Type, "Drums", StringComparison.OrdinalIgnoreCase);
            bool isType8 = string.Equals(rec.Type, "8", StringComparison.OrdinalIgnoreCase);
            bool isCmiDrumBank = string.Equals(rec.Instrument, "CMI V", StringComparison.OrdinalIgnoreCase)
                && CmiDrumBanks.Any(b => rec.LocalPresetPath.Contains($"\\{b}\\", StringComparison.OrdinalIgnoreCase)
                                      || string.Equals(rec.Bank, b, StringComparison.OrdinalIgnoreCase));

            if (!isExplicitDrum && !isType8 && !isCmiDrumBank)
                continue;

            vstByPath.TryGetValue(rec.Vst3Path, out var desc);
            if (desc is null) vstByName.TryGetValue(rec.Instrument, out desc);

            var classId = desc?.ClassInfo.ClassId ?? "unknown";
            var version = desc?.ClassInfo.Version ?? "0";
            var pluginId = $"arturia::{classId}::{version}";

            var job = new NeutralDrumPresetJob
            {
                SchemaVersion = 1,
                PluginId = pluginId,
                Vendor = "Arturia",
                PluginName = rec.Instrument,
                Vst3Path = rec.Vst3Path,
                ClassId = classId,
                PresetName = rec.PresetName,
                PresetRefType = "file",
                PresetRef = rec.LocalPresetPath,
                TriggerNote = 60, // C3 default
                MidiStart = 24,   // C1
                MidiEnd = 96,     // C7
                SlotSec = 2.5,
                SuggestedCategory = ClassifyCategory(rec),
                Tags = ExtractTags(rec)
            };

            ApplyStrategyAndExceptions(job, rec, isCmiDrumBank);
            job.BatchGroup = AssignBatchGroup(rec, job, isCmiDrumBank);
            job.ConfigHash = job.ComputeConfigHash(sampleRate, maxDurationSec);
            jobs.Add(job);
        }

        return jobs
            .OrderBy(j => j.BatchGroup, StringComparer.OrdinalIgnoreCase)
            .ThenBy(j => j.PluginName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(j => j.PresetName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static void SavePlanJsonl(IReadOnlyList<NeutralDrumPresetJob> jobs, string? path = null)
    {
        var target = path ?? PlanFilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(target))!);
        var opts = new JsonSerializerOptions { WriteIndented = false };
        var sb = new StringBuilder();
        foreach (var j in jobs)
            sb.AppendLine(JsonSerializer.Serialize(j, opts));
        SampleFactoryWorkspace.AtomicWriteText(target, sb.ToString());
    }

    public static List<NeutralDrumPresetJob> LoadPlanJsonl(string? path = null)
    {
        var target = path ?? PlanFilePath;
        var list = new List<NeutralDrumPresetJob>();
        if (!File.Exists(target)) return list;
        foreach (var line in File.ReadLines(target, Encoding.UTF8))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            try
            {
                var job = JsonSerializer.Deserialize<NeutralDrumPresetJob>(line, SampleFactoryWorkspace.JsonOptions);
                if (job is not null) list.Add(job);
            }
            catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "ArturiaDrumAdapter.LoadPlanJsonl"); }
        }
        return list;
    }

    private static void ApplyStrategyAndExceptions(NeutralDrumPresetJob job, CatalogPresetRecord rec, bool isCmiDrumBank)
    {
        var inst = rec.Instrument.Trim();
        var name = rec.PresetName.Trim();
        var nameLower = name.ToLowerInvariant();
        var text = $"{rec.PresetName} {rec.Subtype} {rec.Comment} {rec.Characteristics}";

        // --- Section 4: Explicit manual_review exceptions ---
        if (inst.Equals("CZ V", StringComparison.OrdinalIgnoreCase) && nameLower.Contains("cheesy cz101 drumkit"))
        {
            job.Strategy = "manual_review";
            job.Notes = "Requires CC#1 (Mod Wheel) switching for kick/snare/hihat.";
            return;
        }
        if (inst.Equals("CMI V", StringComparison.OrdinalIgnoreCase) && nameLower.Equals("syndrum1", StringComparison.Ordinal))
        {
            job.Strategy = "manual_review";
            job.Notes = "Verify whether kit or pitched single sound before full key scan.";
            return;
        }
        if (inst.Equals("Jup-8 V3", StringComparison.OrdinalIgnoreCase) && nameLower.Equals("syn drums", StringComparison.Ordinal))
        {
            job.Strategy = "manual_review";
            job.Notes = "Verify whether kit or pitched single sound before full key scan.";
            return;
        }

        // --- Section 4: Special root-keys for single_one_shot kicks ---
        if (inst.Equals("Acid V", StringComparison.OrdinalIgnoreCase) && nameLower.Contains("uptempo killer"))
        {
            job.Strategy = "single_one_shot";
            job.TriggerNote = 24; // C1
            job.SuggestedCategory = "kick";
            job.Notes = "Custom root key C1.";
            return;
        }
        if (inst.Equals("Jup-8 V4", StringComparison.OrdinalIgnoreCase) && nameLower.Contains("909ish kick"))
        {
            job.Strategy = "single_one_shot";
            job.TriggerNote = 30; // F#1
            job.SuggestedCategory = "kick";
            job.Notes = "Custom root key F#1.";
            return;
        }
        if (inst.Equals("Synclavier V", StringComparison.OrdinalIgnoreCase) && nameLower.Contains("kick digi"))
        {
            job.Strategy = "single_one_shot";
            job.TriggerNote = 36; // C2
            job.SuggestedCategory = "kick";
            job.Notes = "Custom root key C2.";
            return;
        }
        if (inst.Equals("CZ V", StringComparison.OrdinalIgnoreCase) &&
            (nameLower.Contains("hard pump kick") || nameLower.Contains("noisy bit kick")))
        {
            job.Strategy = "single_one_shot";
            job.TriggerNote = 43; // G2
            job.SuggestedCategory = "kick";
            job.Notes = "Custom root key G2.";
            return;
        }

        // --- Section 4: Special key_scan_kit mappings ---
        if (inst.Equals("CMI V", StringComparison.OrdinalIgnoreCase) && nameLower.Equals("basic kit", StringComparison.Ordinal))
        {
            job.Strategy = "key_scan_kit";
            job.MidiStart = 48; // C3
            job.MidiEnd = 62;   // D4 (10 samples)
            job.SuggestedCategory = "drum_kit";
            job.Notes = "10 samples on C3–D4.";
            return;
        }
        if (inst.Equals("Vocoder V", StringComparison.OrdinalIgnoreCase) && nameLower.Contains("create your own"))
        {
            job.Strategy = "key_scan_kit";
            job.MidiStart = 24; // C1
            job.MidiEnd = 30;   // F#1 (7 keys)
            job.SuggestedCategory = "drum_kit";
            job.Notes = "7 sounds on C1–F#1.";
            return;
        }
        if (inst.Equals("Emulator II V", StringComparison.OrdinalIgnoreCase) && nameLower.Contains("fm drums & matrix bass"))
        {
            job.Strategy = "key_scan_kit";
            job.MidiStart = 24;
            job.MidiEnd = 60;
            job.ExcludeAboveMidi = 60;
            job.SuggestedCategory = "drum_kit";
            job.Notes = "Upper Matrixbrute bass keys excluded above C3.";
            return;
        }
        if (inst.Equals("Jun-6 V", StringComparison.OrdinalIgnoreCase) && nameLower.Contains("la simone"))
        {
            job.Strategy = "key_scan_kit";
            job.SuggestedCategory = "drum_kit";
            job.Tags.Add("snare_at_C2_rest_toms");
            job.Notes = "C2 = Snare, remaining keys = Toms.";
            return;
        }

        // --- General Arturia classification ---
        if (LoopPattern.IsMatch(rec.PresetName) || LoopPattern.IsMatch(rec.Subtype))
        {
            job.Strategy = "loop_tempo_sync";
            job.SuggestedCategory = "loop";
            return;
        }

        if (isCmiDrumBank)
        {
            job.Strategy = nameLower.Contains("kit") ? "key_scan_kit" : "single_one_shot";
            if (job.Strategy == "key_scan_kit") job.SuggestedCategory = "drum_kit";
            return;
        }

        if (inst.Equals("Emulator II V", StringComparison.OrdinalIgnoreCase) &&
            (KitPattern.IsMatch(name) || rec.Subtype.Contains("Kit", StringComparison.OrdinalIgnoreCase)))
        {
            job.Strategy = "key_scan_kit";
            job.SuggestedCategory = "drum_kit";
            return;
        }

        if (KitPattern.IsMatch(name) || rec.Subtype.Contains("Drum Kit", StringComparison.OrdinalIgnoreCase))
        {
            job.Strategy = "key_scan_kit";
            job.SuggestedCategory = "drum_kit";
            return;
        }

        if (string.Equals(rec.Type, "Drums", StringComparison.OrdinalIgnoreCase))
        {
            job.Strategy = "single_one_shot";
            return;
        }

        // Unmapped Type=8 without clear classification defaults safely to manual_review (never blind-rendered!).
        if (text.Contains("kick", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("snare", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("clap", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("hat", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("cymbal", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("tom", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("perc", StringComparison.OrdinalIgnoreCase))
        {
            job.Strategy = "single_one_shot";
        }
        else
        {
            job.Strategy = "manual_review";
        }
    }

    private static string AssignBatchGroup(CatalogPresetRecord rec, NeutralDrumPresetJob job, bool isCmiDrumBank)
    {
        if (rec.Instrument.Equals("CMI V", StringComparison.OrdinalIgnoreCase) &&
            (isCmiDrumBank || job.Strategy == "key_scan_kit" || job.Strategy == "single_one_shot"))
            return "batch1_cmi_v";
        if (rec.Instrument.Equals("Emulator II V", StringComparison.OrdinalIgnoreCase) &&
            (job.Strategy == "key_scan_kit" || job.Strategy == "single_one_shot"))
            return "batch2_emulator_ii_v";
        if (job.Strategy == "single_one_shot" && string.Equals(rec.Type, "Drums", StringComparison.OrdinalIgnoreCase))
            return "batch3_explicit_oneshots";
        return "other";
    }

    private static string ClassifyCategory(CatalogPresetRecord rec)
    {
        var s = $"{rec.PresetName} {rec.Bank} {rec.Subtype}".ToLowerInvariant();
        if (s.Contains("kick") || s.Contains("bd") || s.Contains("bassdrum") || s.Contains("bass drum")) return "kick";
        if (s.Contains("snare") || s.Contains("sd")) return "snare";
        if (s.Contains("clap")) return "clap";
        if (s.Contains("hhopen") || s.Contains("open hat") || s.Contains("open hh") || s.Contains("oh ")) return "hihat_open";
        if (s.Contains("hhclose") || s.Contains("hihat") || s.Contains("hi-hat") || s.Contains("hat") || s.Contains("hh")) return "hihat_closed";
        if (s.Contains("crash") || s.Contains("cymbal") || s.Contains("cymb")) return "crash";
        if (s.Contains("ride")) return "ride";
        if (s.Contains("tom")) return "tom";
        if (s.Contains("kit")) return "drum_kit";
        if (s.Contains("hit") || s.Contains("orch") || s.Contains("gong")) return "sfx_hit";
        return "perc";
    }

    private static List<string> ExtractTags(CatalogPresetRecord rec)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var blob = $"{rec.Styles} {rec.Genres} {rec.Characteristics} {rec.Comment} {rec.PresetName}";
        foreach (Match m in StyleTagPattern.Matches(blob))
            set.Add(m.Value.ToLowerInvariant());
        if (!string.IsNullOrWhiteSpace(rec.Bank))
            set.Add(rec.Bank.ToLowerInvariant().Replace(' ', '_'));
        return set.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
    }
}