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
    private readonly ObservableCollection<KeyMapReviewRow> keyMapRows = new();
    private readonly Dictionary<string, CheckBox> keyMapStyleChecks = new(StringComparer.OrdinalIgnoreCase);
    private ComboBox? kmInstrumentBox;
    private ComboBox? kmSavedKitsBox;
    private TextBox? kmKitNameBox;
    private bool kmUpdatingSavedKits;
    private TextBox? kmMidiStartBox;
    private TextBox? kmMidiEndBox;
    private TextBox? kmSlotSecBox;
    private TextBlock? kmStatusText;
    private TextBlock? kmRoleSummaryText;
    private Button? kmCaptureBtn;
    private Button? kmExtractBtn;
    private Button? kmSliceWavBtn;
    private Button? kmBuildDrumsBtn;
    private Button? kmCancelBtn;
    private CancellationTokenSource? kmCts;
    private string? kmCurrentRawDir;
    private string? kmCurrentInstrument;

    private UIElement BuildKeyMapExperimentalTab(IReadOnlyList<Vst3InstrumentDescriptor> vstCatalog)
    {
        var dock = new DockPanel { Margin = new Thickness(12) };

        // Top: Step 1 — Capture / Extract / Fallback
        var top = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(top, Dock.Top);

        top.Children.Add(new TextBlock
        {
            Text = T("1. Key-Map- / Drum-Kit erfassen (Experimentell)",
                     "1. Capture Key-Map / Drum Kit (Experimental)"),
            FontWeight = FontWeights.SemiBold,
            Foreground = UiTheme.Brush("AccentLight"),
            Margin = new Thickness(0, 0, 0, 4)
        });

        var row1 = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        row1.Children.Add(new TextBlock { Text = "VST3:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });

        // Put likely Key-Map / Drum VST3s first with a clear ★ marker, followed by all other installed VST3s.
        kmInstrumentBox = new ComboBox { Width = 280, Margin = new Thickness(0, 0, 10, 0) };
        var sorted = vstCatalog
            .OrderByDescending(SampleFactoryKeyMap.IsLikelyKeyMapInstrument)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var d in sorted)
        {
            bool likely = SampleFactoryKeyMap.IsLikelyKeyMapInstrument(d);
            kmInstrumentBox.Items.Add(new KeyMapInstChoice(
                likely ? $"★ {d.Name} (Key-Map / Drum)" : d.Name, d));
        }
        if (kmInstrumentBox.Items.Count > 0) kmInstrumentBox.SelectedIndex = 0;
        kmInstrumentBox.SelectionChanged += (_, _) =>
        {
            // Avoid accidentally reusing a previous plugin's kit name when switching VST3s.
            if (kmKitNameBox is not null) kmKitNameBox.Text = string.Empty;
        };
        row1.Children.Add(kmInstrumentBox);

        kmCaptureBtn = new Button
        {
            Content = T("Kit im Editor wählen", "Choose Kit in Editor"),
            Padding = new Thickness(12, 5, 12, 5),
            Margin = new Thickness(0, 0, 8, 0),
            ToolTip = T("Öffnet das Plugin in einem eigenen Prozess und speichert den gewählten Zustand (.state).",
                        "Opens the plugin in an isolated process and saves the chosen kit state (.state).")
        };
        kmCaptureBtn.Click += async (_, _) => await RunKeyMapCaptureAsync();

        kmExtractBtn = new Button
        {
            Content = T("Tasten extrahieren", "Extract Keys"),
            Padding = new Thickness(12, 5, 12, 5),
            Margin = new Thickness(0, 0, 8, 0),
            FontWeight = FontWeights.SemiBold,
            ToolTip = T("Single-Pass-Render (reset=False, buffer=512) in einem isolierten Prozess.",
                        "Single-pass continuous render (reset=False, buffer=512) in an isolated process.")
        };
        kmExtractBtn.Click += async (_, _) => await RunKeyMapExtractAsync();

        kmCancelBtn = new Button
        {
            Content = T("Abbrechen", "Cancel"),
            Padding = new Thickness(10, 5, 10, 5),
            IsEnabled = false
        };
        kmCancelBtn.Click += (_, _) => kmCts?.Cancel();

        row1.Children.Add(kmCaptureBtn);
        row1.Children.Add(kmExtractBtn);
        row1.Children.Add(kmCancelBtn);
        top.Children.Add(row1);

        // Collapsed Advanced settings: optional naming, reopening earlier kits, MIDI range, slot length, WAV fallback
        var advStack = new StackPanel { Margin = new Thickness(4, 6, 4, 2) };
        var advRow1 = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        advRow1.Children.Add(new TextBlock { Text = T("MIDI-Bereich:", "MIDI Range:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        kmMidiStartBox = new TextBox { Text = "24", Width = 42, Margin = new Thickness(0, 0, 4, 0), TextAlignment = TextAlignment.Center };
        kmMidiEndBox = new TextBox { Text = "96", Width = 42, Margin = new Thickness(0, 0, 14, 0), TextAlignment = TextAlignment.Center };
        advRow1.Children.Add(kmMidiStartBox);
        advRow1.Children.Add(new TextBlock { Text = "–", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
        advRow1.Children.Add(kmMidiEndBox);
        advRow1.Children.Add(new TextBlock { Text = T("Slot-Sekunden (4.0 für lange Becken):", "Slot sec (4.0 for long crashes):"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        kmSlotSecBox = new TextBox { Text = "3.0", Width = 46, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        advRow1.Children.Add(kmSlotSecBox);

        kmSliceWavBtn = new Button
        {
            Content = T("Aufgenommene WAV zerschneiden", "Slice Recorded WAV"),
            Padding = new Thickness(10, 3, 10, 3),
            ToolTip = T("Sicherer Fallback ohne VST3-Laden: zerschneidet eine aufgenommene Einzel-WAV im Slot-Raster.",
                        "Safe fallback without loading any VST3: slices a pre-recorded WAV by slot length.")
        };
        kmSliceWavBtn.Click += async (_, _) => await RunKeyMapSliceRecordedWavAsync();
        advRow1.Children.Add(kmSliceWavBtn);
        advStack.Children.Add(advRow1);

        var advRow2 = new WrapPanel();
        advRow2.Children.Add(new TextBlock { Text = T("Kit-Name (optional):", "Kit Name (optional):"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        kmKitNameBox = new TextBox
        {
            Text = string.Empty,
            Width = 150,
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 14, 0),
            ToolTip = T("Leer lassen für automatischen Namen — nur nötig, wenn du mehrere Kits desselben Plugins trennen willst.",
                        "Leave blank for an automatic name — only needed if you want multiple kits from the same plugin.")
        };
        advRow2.Children.Add(kmKitNameBox);

        advRow2.Children.Add(new TextBlock { Text = T("Extrahiertes Kit laden:", "Load Extracted Kit:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        kmSavedKitsBox = new ComboBox
        {
            Width = 220,
            ToolTip = T("Bereits aus SamplePool\\KeyMap\\ extrahiertes Kit wieder öffnen, ohne neu zu rendern.",
                        "Re-open a previously extracted kit from SamplePool\\KeyMap\\ without re-rendering.")
        };
        kmSavedKitsBox.SelectionChanged += (_, _) =>
        {
            if (kmUpdatingSavedKits || kmSavedKitsBox.SelectedItem is not SavedKeyMapKit saved) return;
            if (kmKitNameBox is not null) kmKitNameBox.Text = saved.KitName;
            LoadKeyMapReviewFromIndex(saved.IndexPath, saved.RawDir, saved.Instrument);
            if (kmStatusText is not null)
                kmStatusText.Text = T($"Kit geladen: {saved.Instrument} / {saved.KitName} ({keyMapRows.Count} Samples)",
                                      $"Loaded kit: {saved.Instrument} / {saved.KitName} ({keyMapRows.Count} samples)");
        };
        advRow2.Children.Add(kmSavedKitsBox);
        advStack.Children.Add(advRow2);

        top.Children.Add(new Expander
        {
            Header = T("Erweitert (MIDI-Bereich, Slot-Länge, gespeicherte Kits)", "Advanced (MIDI Range, Slot Length, Saved Kits)"),
            IsExpanded = false,
            Foreground = UiTheme.Brush("Text"),
            Content = advStack
        });

        dock.Children.Add(top);

        // Bottom: Step 3 — Build Style Drum Kits + status
        var bottom = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(bottom, Dock.Bottom);

        bottom.Children.Add(new TextBlock
        {
            Text = T("3. Drum-Kits für Stile erzeugen", "3. Build Drum Kits for Styles"),
            FontWeight = FontWeights.SemiBold,
            Foreground = UiTheme.Brush("AccentLight"),
            Margin = new Thickness(0, 0, 0, 4)
        });

        var styleRow = new DockPanel();
        var checks = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var (id, label) in new[]
        {
            ("schlager_80er", T("Schlager (80er)", "Schlager (80s)")),
            ("italo_disco", "Italo-Disco"),
            ("eurodance", T("Eurodance (90er)", "Eurodance (90s)")),
            ("techno", "Techno")
        })
        {
            var cb = new CheckBox
            {
                Content = label,
                IsChecked = true,
                Margin = new Thickness(0, 0, 14, 0),
                Foreground = UiTheme.Brush("Text")
            };
            keyMapStyleChecks[id] = cb;
            checks.Children.Add(cb);
        }
        var rightBtns = new StackPanel { Orientation = Orientation.Horizontal };
        var openDrumsBtn = new Button
        {
            Content = T("Drums-Ordner öffnen", "Open Drums Folder"),
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 8, 0)
        };
        openDrumsBtn.Click += (_, _) =>
        {
            var dir = SampleFactoryWorkspace.DrumsPoolDir;
            Directory.CreateDirectory(dir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        };
        kmBuildDrumsBtn = new Button
        {
            Content = T("Drum-Kits für Stile erzeugen", "Build Drum Kits for Styles"),
            Padding = new Thickness(14, 5, 14, 5),
            FontWeight = FontWeights.SemiBold
        };
        kmBuildDrumsBtn.Click += async (_, _) => await BuildDrumKitsForStylesAsync();
        rightBtns.Children.Add(openDrumsBtn);
        rightBtns.Children.Add(kmBuildDrumsBtn);
        DockPanel.SetDock(rightBtns, Dock.Right);
        styleRow.Children.Add(rightBtns);
        styleRow.Children.Add(checks);
        bottom.Children.Add(styleRow);

        kmStatusText = new TextBlock
        {
            Text = T("Hinweis: Experimentelles Feature — isolierte Prozesse schützen WaveBenchPro vor Plugin-Abstürzen.",
                     "Experimental feature — isolated child processes protect WaveBenchPro from plugin crashes."),
            Foreground = UiTheme.Brush("Muted"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0)
        };
        kmRoleSummaryText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 6)
        };
        bottom.Children.Insert(0, kmRoleSummaryText);

        bottom.Children.Add(kmStatusText);
        dock.Children.Add(bottom);

        // Center: Step 2 — Review Roles Table
        var center = new DockPanel();
        var revHeader = new TextBlock
        {
            Text = T("2. Rollen prüfen (Snare / Clap / Perc bei Bedarf korrigieren)", "2. Review Roles (adjust snare / clap / perc as needed)"),
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 4)
        };
        DockPanel.SetDock(revHeader, Dock.Top);
        center.Children.Add(revHeader);

        var grid = new DataGrid
        {
            ItemsSource = keyMapRows,
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            Background = UiTheme.Brush("WaveSurface"),
            Foreground = UiTheme.Brush("Text"),
            BorderBrush = UiTheme.Brush("Line"),
            RowBackground = UiTheme.Brush("WaveSurface"),
            AlternatingRowBackground = UiTheme.Brush("Surface"),
            HeadersVisibility = DataGridHeadersVisibility.Column
        };
        grid.Columns.Add(new DataGridTextColumn { Header = T("Datei", "File"), Binding = new Binding(nameof(KeyMapReviewRow.File)), Width = 140, IsReadOnly = true });
        grid.Columns.Add(new DataGridTextColumn { Header = T("Dauer", "Duration"), Binding = new Binding(nameof(KeyMapReviewRow.DurationDisplay)), Width = 80, IsReadOnly = true });
        grid.Columns.Add(new DataGridTextColumn { Header = T("Vorschlag", "Guess"), Binding = new Binding(nameof(KeyMapReviewRow.Guess)), Width = 100, IsReadOnly = true });
        grid.Columns.Add(new DataGridComboBoxColumn
        {
            Header = T("Rolle", "Role"),
            ItemsSource = SampleFactoryKeyMap.CanonicalDrumRoles,
            SelectedItemBinding = new Binding(nameof(KeyMapReviewRow.AssignedRole)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
            Width = 130
        });

        var playTemplate = new DataTemplate();
        var playFactory = new FrameworkElementFactory(typeof(Button));
        playFactory.SetValue(ContentControl.ContentProperty, T("Vorhören", "Preview"));
        playFactory.SetValue(Control.PaddingProperty, new Thickness(8, 1, 8, 1));
        playFactory.AddHandler(Button.ClickEvent, new RoutedEventHandler((s, _) =>
        {
            if (s is Button { DataContext: KeyMapReviewRow r } && File.Exists(r.FullPath))
                SampleFactoryPoolRenderer.PlayPreviewFile(r.FullPath);
        }));
        playTemplate.VisualTree = playFactory;
        grid.Columns.Add(new DataGridTemplateColumn { Header = T("Vorhören", "Preview"), CellTemplate = playTemplate, Width = 95 });

        center.Children.Add(grid);
        dock.Children.Add(center);
        RefreshSavedKeyMapKits();
        return dock;
    }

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
            if (kmStatusText is not null) kmStatusText.Text = T("Abgebrochen.", "Canceled.");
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
            if (kmStatusText is not null) kmStatusText.Text = T("Abgebrochen.", "Canceled.");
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
            Title = T("Aufgenommene Key-Map-WAV wählen", "Select recorded key-map WAV"),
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
            ? T("Noch keine Rollen zugewiesen.", "No roles assigned yet.")
            : T($"Zugewiesene Rollen ({assigned.Count}): {string.Join(", ", assigned)}",
                $"Assigned roles ({assigned.Count}): {string.Join(", ", assigned)}");
    }

    private async Task BuildDrumKitsForStylesAsync()
    {
        if (string.IsNullOrWhiteSpace(kmCurrentRawDir) || keyMapRows.Count == 0)
        {
            if (kmStatusText is not null) kmStatusText.Text = T("Erst Tasten extrahieren oder eine WAV zerschneiden.", "Extract keys or slice a WAV first.");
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
                kmStatusText.Text = T("Fertig — ", "Done — ") + string.Join(" · ", summaryParts);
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
