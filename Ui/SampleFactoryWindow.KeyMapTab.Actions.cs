using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;
using WaveBenchPro.Mcp;

namespace WaveBenchPro;

internal sealed partial class SampleFactoryWindow
{
    private void RefreshSavedKeyMapKits(string? selectIndexPath = null)
    {
        if (kmSavedKitsBox is null) return;
        kmUpdatingSavedKits = true;
        try
        {
            var prev = selectIndexPath ?? (kmSavedKitsBox.SelectedItem as SavedKeyMapKit)?.IndexPath;
            kmSavedKitsBox.Items.Clear();
            var keyMapRoot = SampleFactoryKeyMap.KeyMapPoolDir;
            if (Directory.Exists(keyMapRoot))
            {
                foreach (var idxFile in Directory.EnumerateFiles(keyMapRoot, "preset_index.json", SearchOption.AllDirectories)
                             .OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                {
                    var rawDir = Path.GetDirectoryName(idxFile);
                    if (string.IsNullOrWhiteSpace(rawDir)) continue;
                    var kitDir = Path.GetDirectoryName(rawDir);
                    var instDir = kitDir is null ? null : Path.GetDirectoryName(kitDir);
                    var kitName = kitDir is null ? "kit" : Path.GetFileName(kitDir);
                    var instName = instDir is null ? "VST3" : Path.GetFileName(instDir);
                    var item = new SavedKeyMapKit($"{instName} / {kitName}", instName, kitName, rawDir, idxFile);
                    kmSavedKitsBox.Items.Add(item);
                    if (prev is not null && string.Equals(prev, idxFile, StringComparison.OrdinalIgnoreCase))
                        kmSavedKitsBox.SelectedItem = item;
                }
            }
            // Do NOT auto-select an unrelated extracted kit on initial tab open (avoids mismatch with the VST3 dropdown).
            if (selectIndexPath is null)
                kmSavedKitsBox.SelectedIndex = -1;
        }
        catch (Exception ex) { AppDialog.TraceCatch(ex, "SampleFactoryWindow.RefreshSavedKeyMapKits"); }
        finally
        {
            kmUpdatingSavedKits = false;
        }
    }

    private (Vst3InstrumentDescriptor? Desc, string KitName, int MidiStart, int MidiEnd, double SlotSec) ReadKeyMapInputs()
    {
        var desc = (kmInstrumentBox?.SelectedItem as KeyMapInstChoice)?.Descriptor;
        var rawKit = (kmKitNameBox?.Text ?? string.Empty).Trim();
        var kit = string.IsNullOrWhiteSpace(rawKit) ? string.Empty : SampleFactoryWorkspace.SafeSegment(rawKit);
        int mStart = int.TryParse(kmMidiStartBox?.Text.Trim(), out var s) ? Math.Clamp(s, 0, 127) : 24;
        int mEnd = int.TryParse(kmMidiEndBox?.Text.Trim(), out var e) ? Math.Clamp(e, mStart, 127) : 96;
        double slotSec = double.TryParse((kmSlotSecBox?.Text ?? "3.0").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var sl)
            ? Math.Clamp(sl, 0.3, 15.0)
            : 3.0;
        return (desc, kit, mStart, mEnd, slotSec);
    }

    private string EnsureKitName(string kit)
    {
        if (!string.IsNullOrWhiteSpace(kit)) return kit;
        var auto = $"kit_{DateTime.Now:yyyyMMdd_HHmmss}";
        if (kmKitNameBox is not null) kmKitNameBox.Text = auto;
        return auto;
    }

    private void SetKeyMapBusy(bool busy)
    {
        if (kmCaptureBtn is not null) kmCaptureBtn.IsEnabled = !busy;
        if (kmExtractBtn is not null) kmExtractBtn.IsEnabled = !busy;
        if (kmSliceWavBtn is not null) kmSliceWavBtn.IsEnabled = !busy;
        if (kmBuildDrumsBtn is not null) kmBuildDrumsBtn.IsEnabled = !busy;
        if (kmCancelBtn is not null) kmCancelBtn.IsEnabled = busy;
    }

    private async Task RunKeyMapCaptureAsync()
    {
        var (desc, rawKit, _, _, _) = ReadKeyMapInputs();
        if (desc is null) return;
        var kit = EnsureKitName(rawKit);
        var statePath = SampleFactoryKeyMap.BuildStatePath(desc.Name, kit);
        kmCts?.Cancel();
        kmCts = new CancellationTokenSource();
        SetKeyMapBusy(true);
        try
        {
            var res = await VstKeyMapRunner.CaptureStateAsync(new KeyMapCaptureJob
            {
                Experimental = true,
                Vst3Path = desc.Path,
                ClassId = desc.ClassInfo.ClassId,
                Instrument = desc.Name,
                KitName = kit,
                StateOutPath = statePath
            }, msg => Dispatcher.BeginInvoke(() => { if (kmStatusText is not null) kmStatusText.Text = msg; }), kmCts.Token);
            if (kmStatusText is not null) kmStatusText.Text = res.Message;
            if (!res.Success) AppDialog.ShowWarning(this, res.Message, Title);
        }
        catch (OperationCanceledException)
        {
            if (kmStatusText is not null) kmStatusText.Text = UiLocalization.GetResource("SampleFactory_Canceled");
        }
        finally
        {
            SetKeyMapBusy(false);
        }
    }

    private async Task RunKeyMapExtractAsync()
    {
        var (desc, rawKit, mStart, mEnd, slotSec) = ReadKeyMapInputs();
        if (desc is null) return;
        var kit = EnsureKitName(rawKit);
        var statePath = SampleFactoryKeyMap.BuildStatePath(desc.Name, kit);
        var outDir = SampleFactoryKeyMap.BuildRawOutDir(desc.Name, kit);
        kmCts?.Cancel();
        kmCts = new CancellationTokenSource();
        SetKeyMapBusy(true);
        try
        {
            var res = await VstKeyMapRunner.ExtractKeysAsync(new KeyMapExtractJob
            {
                Experimental = true,
                SourceType = File.Exists(statePath) ? "state_file" : "default",
                Vst3Path = desc.Path,
                ClassId = desc.ClassInfo.ClassId,
                Instrument = desc.Name,
                KitName = kit,
                StatePath = File.Exists(statePath) ? statePath : null,
                OutDir = outDir,
                MidiStart = mStart,
                MidiEnd = mEnd,
                SlotSec = slotSec
            }, msg => Dispatcher.BeginInvoke(() => { if (kmStatusText is not null) kmStatusText.Text = msg; }), kmCts.Token);
            if (kmStatusText is not null) kmStatusText.Text = res.Message;
            if (res.Success && res.OutputPath is not null)
            {
                LoadKeyMapReviewFromIndex(res.OutputPath, outDir, desc.Name);
                RefreshSavedKeyMapKits(res.OutputPath);
                // Clear so the next Choose Kit in Editor / Extract Keys cycle creates a brand-new kit subfolder instead of overwriting.
                if (kmKitNameBox is not null) kmKitNameBox.Text = string.Empty;
            }
            else if (!res.Success)
                AppDialog.ShowWarning(this, res.Message, Title);
        }
        catch (OperationCanceledException)
        {
            if (kmStatusText is not null) kmStatusText.Text = UiLocalization.GetResource("SampleFactory_Canceled_2");
        }
        finally
        {
            SetKeyMapBusy(false);
        }
    }

    private async Task RunKeyMapSliceRecordedWavAsync()
    {
        var (desc, rawKit, mStart, mEnd, slotSec) = ReadKeyMapInputs();
        var kit = EnsureKitName(rawKit);
        var dlg = new OpenFileDialog
        {
            Title = UiLocalization.GetResource("SampleFactory_SelectRecordedKeyMap"),
            Filter = "WAV (*.wav)|*.wav"
        };
        if (dlg.ShowDialog(this) != true) return;

        var instName = desc?.Name ?? Path.GetFileNameWithoutExtension(dlg.FileName);
        var outDir = SampleFactoryKeyMap.BuildRawOutDir(instName, kit);
        kmCts?.Cancel();
        kmCts = new CancellationTokenSource();
        SetKeyMapBusy(true);
        try
        {
            var res = await VstKeyMapRunner.ExtractKeysAsync(new KeyMapExtractJob
            {
                Experimental = true,
                SourceType = "recorded_wav",
                Instrument = instName,
                KitName = kit,
                SourceWavPath = dlg.FileName,
                OutDir = outDir,
                MidiStart = mStart,
                MidiEnd = mEnd,
                SlotSec = slotSec
            }, msg => Dispatcher.BeginInvoke(() => { if (kmStatusText is not null) kmStatusText.Text = msg; }), kmCts.Token);
            if (kmStatusText is not null) kmStatusText.Text = res.Message;
            if (res.Success && res.OutputPath is not null)
            {
                LoadKeyMapReviewFromIndex(res.OutputPath, outDir, instName);
                RefreshSavedKeyMapKits(res.OutputPath);
            }
            else if (!res.Success)
                AppDialog.ShowWarning(this, res.Message, Title);
        }
        finally
        {
            SetKeyMapBusy(false);
        }
    }

    private void LoadKeyMapReviewFromIndex(string indexPath, string rawDir, string instrumentName)
    {
        kmCurrentRawDir = rawDir;
        kmCurrentInstrument = instrumentName;
        keyMapRows.Clear();
        try
        {
            var idx = JsonSerializer.Deserialize<KeyMapRawIndex>(File.ReadAllText(indexPath), SampleFactoryWorkspace.JsonOptions);
            if (idx is null) return;

            // Load persisted manual role map if available.
            Dictionary<string, string>? savedRoles = null;
            var roleMapPath = Path.Combine(rawDir, "role_map.json");
            if (File.Exists(roleMapPath))
            {
                try { savedRoles = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(roleMapPath), SampleFactoryWorkspace.JsonOptions); }
                catch (Exception ex) { AppDialog.TraceCatch(ex, "SampleFactoryWindow.LoadRoleMap"); }
            }

            var autoRoles = savedRoles is null
                ? SampleFactoryKeyMap.BuildAutoRoleAssignments(idx.Samples.Values)
                : null;
            foreach (var entry in idx.Samples.Values.OrderBy(e => e.MidiNote).ThenBy(e => e.Velocity))
            {
                string assigned = "";
                if (savedRoles is not null)
                {
                    savedRoles.TryGetValue(entry.File, out assigned!);
                    assigned ??= "";
                }
                else if (autoRoles is not null && autoRoles.TryGetValue(entry.File, out var autoRole))
                {
                    assigned = autoRole;
                }

                var gmHint = SampleFactoryKeyMap.GetGmDrumRoleHint(entry.MidiNote);
                var guessDisplay = gmHint is "sidestick" or "latin_perc"
                    ? $"{entry.Analysis.Guess} (GM: {gmHint})"
                    : gmHint is not null
                        ? $"{gmHint}"
                        : entry.Analysis.Guess;

                var row = new KeyMapReviewRow
                {
                    File = entry.File,
                    FullPath = Path.Combine(rawDir, entry.File),
                    DurationDisplay = $"{entry.DurationMs} ms",
                    Guess = guessDisplay,
                    AssignedRole = assigned
                };
                row.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(KeyMapReviewRow.AssignedRole))
                    {
                        SaveCurrentRoleMap();
                        UpdateKeyMapRoleSummary();
                    }
                };
                keyMapRows.Add(row);
            }
            UpdateKeyMapRoleSummary();
        }
        catch (Exception ex) { AppDialog.TraceCatch(ex, "SampleFactoryWindow.LoadKeyMapReview"); }
    }

    private void SaveCurrentRoleMap()
    {
        if (string.IsNullOrWhiteSpace(kmCurrentRawDir)) return;
        try
        {
            var map = keyMapRows
                .Where(r => !string.IsNullOrWhiteSpace(r.AssignedRole))
                .ToDictionary(r => r.File, r => r.AssignedRole, StringComparer.OrdinalIgnoreCase);
            SampleFactoryWorkspace.AtomicWriteText(
                Path.Combine(kmCurrentRawDir, "role_map.json"),
                JsonSerializer.Serialize(map, SampleFactoryWorkspace.JsonOptions));
        }
        catch (Exception ex) { AppDialog.TraceCatch(ex, "SampleFactoryWindow.SaveCurrentRoleMap"); }
    }

    private void UpdateKeyMapRoleSummary()
    {
        if (kmRoleSummaryText is null) return;
        var assigned = keyMapRows
            .Select(r => r.AssignedRole)
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(r => r, StringComparer.OrdinalIgnoreCase)
            .ToList();

        kmRoleSummaryText.Foreground = UiTheme.Brush("Muted");
        kmRoleSummaryText.Text = assigned.Count == 0
            ? UiLocalization.GetResource("SampleFactory_NoRolesAssignedYet")
            : UiLocalization.Format("SampleFactory_AssignedRolesSummary", assigned.Count, string.Join(", ", assigned));
    }

    private async Task BuildDrumKitsForStylesAsync()
    {
        if (string.IsNullOrWhiteSpace(kmCurrentRawDir) || keyMapRows.Count == 0)
        {
            if (kmStatusText is not null) kmStatusText.Text = UiLocalization.GetResource("SampleFactory_ExtractKeysSliceWAV");
            return;
        }
        var targetStyles = keyMapStyleChecks.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList();
        if (targetStyles.Count == 0) return;

        // First assigned file wins per role.
        var roleMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in keyMapRows)
        {
            if (!string.IsNullOrWhiteSpace(row.AssignedRole) && !roleMap.ContainsKey(row.AssignedRole))
                roleMap[row.AssignedRole] = row.File;
        }
        if (roleMap.Count == 0) return;

        SetKeyMapBusy(true);
        try
        {
            var inst = kmCurrentInstrument ?? "KeyMap";
            var rawDir = kmCurrentRawDir;
            var kitDirParent = Path.GetDirectoryName(rawDir);
            var kitName = !string.IsNullOrWhiteSpace(kitDirParent)
                ? Path.GetFileName(kitDirParent)
                : (!string.IsNullOrWhiteSpace(kmKitNameBox?.Text) ? kmKitNameBox!.Text.Trim() : $"kit_{DateTime.Now:yyyyMMdd_HHmm}");

            var summaryParts = new List<string>();
            await Task.Run(() =>
            {
                foreach (var styleId in targetStyles)
                {
                    var built = SampleFactoryKeyMap.ShapeDrumKitForStyle(styleId, inst, rawDir, roleMap, kitName, setAsDefault: false);
                    var totalKits = SampleFactoryKeyMap.ListStyleDrumKits(styleId).Count;
                    summaryParts.Add($"{styleId}: {built.KitId} ({built.Samples.Count} sounds, {totalKits} kit(s) total)");

                    var manifest = SampleFactoryWorkspace.LoadManifest(styleId);
                    if (manifest is not null)
                    {
                        var defKit = SampleFactoryKeyMap.ListStyleDrumKits(styleId).FirstOrDefault(k => k.IsDefault);
                        var relIdx = defKit is not null && !string.IsNullOrWhiteSpace(defKit.IndexPath)
                            ? Path.GetRelativePath(SampleFactoryWorkspace.SamplePoolDir, defKit.IndexPath).Replace('\\', '/')
                            : $"SamplePool/Drums/{styleId}/{built.KitId}/preset_index.json";
                        manifest.Drums = new ManifestDrumRef
                        {
                            Source = "drum_kit",
                            Experimental = true,
                            IndexPath = relIdx.StartsWith("SamplePool/", StringComparison.OrdinalIgnoreCase) ? relIdx : $"SamplePool/{relIdx}"
                        };
                        SampleFactoryWorkspace.SaveManifest(manifest);
                    }
                }
            });
            if (kmStatusText is not null)
                kmStatusText.Text = UiLocalization.GetResource("SampleFactory_Done") + string.Join(" · ", summaryParts);
        }
        catch (Exception ex)
        {
            if (kmStatusText is not null) kmStatusText.Text = ex.Message;
            AppDialog.ShowWarning(this, ex.Message, Title);
        }
        finally
        {
            SetKeyMapBusy(false);
        }
    }

    private sealed record KeyMapInstChoice(string Label, Vst3InstrumentDescriptor Descriptor)
    {
        public override string ToString() => Label;
    }

    private sealed record SavedKeyMapKit(string Label, string Instrument, string KitName, string RawDir, string IndexPath)
    {
        public override string ToString() => Label;
    }

    private sealed class KeyMapReviewRow : INotifyPropertyChanged
    {
        private string assignedRole = "";
        public string File { get; init; } = "";
        public string FullPath { get; init; } = "";
        public string DurationDisplay { get; init; } = "";
        public string Guess { get; init; } = "";
        public string AssignedRole
        {
            get => assignedRole;
            set
            {
                if (assignedRole == value) return;
                assignedRole = value ?? "";
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AssignedRole)));
            }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
}