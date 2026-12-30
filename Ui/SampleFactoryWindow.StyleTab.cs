using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace WaveBenchPro;

internal sealed partial class SampleFactoryWindow
{
    private ContextMenu BuildSlotContextMenu()
    {
        var menu = new ContextMenu();

        var previewItem = new MenuItem { Header = UiLocalization.GetResource("SampleFactory_Preview1ChordNote") };
        previewItem.Click += async (_, _) => await PreviewSelectedSlotAsync();

        var altItem = new MenuItem { Header = UiLocalization.GetResource("SampleFactory_ChooseAlternative_2") };
        altItem.Click += (_, _) => ShowAlternativePickerDialog();

        var rerenderItem = new MenuItem { Header = UiLocalization.GetResource("SampleFactory_ReRenderSlot") };
        rerenderItem.Click += async (_, _) => await RerenderSelectedSlotAsync();

        var toggleItem = new MenuItem { Header = UiLocalization.GetResource("SampleFactory_DisableEnableSlot") };
        toggleItem.Click += (_, _) => ToggleSelectedSlotDisabled();

        menu.Items.Add(previewItem);
        menu.Items.Add(altItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(rerenderItem);
        menu.Items.Add(toggleItem);
        return menu;
    }

    private async Task InitializeAsync()
    {
        SampleFactoryWorkspace.EnsureInitialized();
        catalogPresets = SampleFactoryWorkspace.LoadCatalogSnapshot().ToList();
        if (catalogPresets.Count == 0)
        {
            await RunCatalogScanAsync(force: false);
        }
        else
        {
            ReloadStylesAndManifests(preserveSelectionId: null);
            statusText.Text = UiLocalization.Format("SampleFactory_PresetsReadyCatalog", catalogPresets.Count);
            // Non-blocking delta scan in the background (<2s when unchanged).
            _ = Task.Run(async () =>
            {
                var scan = await SampleFactoryWorkspace.RunDeltaScanAsync(force: false).ConfigureAwait(false);
                if (scan.Changed)
                {
                    await Dispatcher.InvokeAsync(() =>
                    {
                        catalogPresets = SampleFactoryWorkspace.LoadCatalogSnapshot().ToList();
                        ReloadStylesAndManifests(preserveSelectionId: SelectedStyle?.StyleId);
                        statusText.Text = scan.Message;
                    });
                }
            });
        }
    }

    private async Task RunCatalogScanAsync(bool force)
    {
        if (isBusy) return;
        SetBusy(true, indeterminate: true);
        statusText.Text = UiLocalization.GetResource("SampleFactory_ScanningInstalledVST3Plugins");
        try
        {
            var result = await SampleFactoryWorkspace.RunDeltaScanAsync(force: force);
            catalogPresets = SampleFactoryWorkspace.LoadCatalogSnapshot().ToList();
            ReloadStylesAndManifests(preserveSelectionId: SelectedStyle?.StyleId);
            statusText.Text = $"{result.Message} ({result.ElapsedSeconds:0.0}s)";
        }
        catch (Exception ex)
        {
            statusText.Text = UiLocalization.Format("SampleFactory_CatalogScanFailed", ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void ReloadStylesAndManifests(string? preserveSelectionId)
    {
        styles = SampleFactoryWorkspace.LoadStyles().ToList();
        manifests.Clear();

        foreach (var bp in styles)
        {
            var existing = SampleFactoryWorkspace.LoadManifest(bp.StyleId);
            var updated = catalogPresets.Count > 0
                ? SampleFactoryMatcher.BuildOrUpdateManifest(bp, catalogPresets, existing)
                : (existing ?? new StyleManifest
                {
                    StyleId = bp.StyleId,
                    DisplayName = bp.DisplayName,
                    DefaultBpm = bp.DefaultBpm,
                    Slots = bp.Slots.Select(s => new StyleManifestSlot { Role = s.Role, Label = s.Label, Mode = s.RenderProfile.Mode }).ToList()
                });
            manifests[bp.StyleId] = updated;
            SampleFactoryWorkspace.SaveManifest(updated);
        }

        RefreshStyleList(preserveSelectionId);
    }

    private void RefreshStyleList(string? preserveSelectionId)
    {
        var listItems = styles.Select(bp =>
        {
            var manifest = manifests[bp.StyleId];
            var (ready, missing, hasSuggestions) = SampleFactoryMatcher.ComputeStyleStatus(bp, manifest);
            var total = ready + missing;
            string badge = missing == 0 && total > 0
                ? (hasSuggestions ? UiLocalization.GetResource("SampleFactory_ReadyNewSuggestions") : UiLocalization.GetResource("SampleFactory_Ready"))
                : hasSuggestions
                    ? UiLocalization.Format("SampleFactory_MissingNewSuggestions", missing, total)
                    : UiLocalization.Format("SampleFactory_SlotsMissing", missing, total);
            return new StyleListItem(bp, badge, missing == 0 && total > 0, hasSuggestions);
        }).ToList();

        styleListBox.Items.Clear();
        int selIdx = 0;
        for (int i = 0; i < listItems.Count; i++)
        {
            var item = listItems[i];
            if (preserveSelectionId is not null && string.Equals(item.Blueprint.StyleId, preserveSelectionId, StringComparison.OrdinalIgnoreCase))
                selIdx = i;

            var card = new StackPanel { Margin = new Thickness(4, 4, 4, 4) };
            card.Children.Add(new TextBlock
            {
                Text = LocalizeStyleName(item.Blueprint),
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTheme.Brush("Text")
            });
            card.Children.Add(new TextBlock
            {
                Text = $"{item.Blueprint.DefaultBpm:0} BPM · {item.Badge}",
                FontSize = 11,
                Foreground = item.IsReady
                    ? (Brush)new SolidColorBrush(Color.FromRgb(46, 139, 87))
                    : item.HasSuggestions
                        ? Brushes.DarkOrange
                        : UiTheme.Brush("Muted")
            });
            styleListBox.Items.Add(new ListBoxItem { Content = card, Tag = item.Blueprint });
        }

        if (styleListBox.Items.Count > 0)
            styleListBox.SelectedIndex = selIdx;
    }

    private StyleBlueprint? SelectedStyle =>
        (styleListBox.SelectedItem as ListBoxItem)?.Tag as StyleBlueprint;

    private SlotRowView? SelectedSlotRow =>
        slotListView.SelectedItem as SlotRowView;

    private void RefreshSlotTable()
    {
        var bp = SelectedStyle;
        if (bp is null || !manifests.TryGetValue(bp.StyleId, out var manifest))
        {
            styleTitleText.Text = string.Empty;
            styleHintText.Text = string.Empty;
            slotListView.ItemsSource = null;
            buildBtn.IsEnabled = false;
            return;
        }

        styleTitleText.Text = $"{LocalizeStyleName(bp)}  ({bp.DefaultBpm:0} BPM)";
        styleHintText.Text = LocalizeStyleHint(bp);

        var bpMap = bp.Slots.ToDictionary(s => s.Role, StringComparer.OrdinalIgnoreCase);
        var rows = new List<SlotRowView>();
        int missing = 0;

        foreach (var slot in manifest.Slots)
        {
            bpMap.TryGetValue(slot.Role, out var slotBp);
            var effectiveProfile = slotBp is not null
                ? SampleFactoryMatcher.ResolveEffectiveProfile(slotBp.RenderProfile, slot.BaseMidiOverride)
                : null;
            bool ready = effectiveProfile is not null && !slot.Disabled && SampleFactoryWorkspace.IsPoolSlotReady(slot.PoolRelativeDir, effectiveProfile);
            if (!slot.Disabled && !ready && slot.Selected is not null) missing++;

            string status = slot.Disabled
                ? UiLocalization.GetResource("SampleFactory_Disabled")
                : slot.Selected is null
                    ? UiLocalization.GetResource("SampleFactory_NoMatch")
                    : ready
                        ? (slot.HasBetterSuggestion ? UiLocalization.GetResource("SampleFactory_ReadyTip") : UiLocalization.GetResource("SampleFactory_Ready_2"))
                        : UiLocalization.GetResource("SampleFactory_Missing");

            int effMidi = effectiveProfile?.BaseMidi ?? 48;
            rows.Add(new SlotRowView(
                slot,
                slotBp,
                LocalizeRoleLabel(bp.StyleId, slot.Role, slot.Label),
                slot.Selected?.Instrument ?? "—",
                slot.Selected?.PresetName ?? "—",
                effMidi,
                SampleFactoryMatcher.FormatRegisterLabel(effMidi),
                slot.Mode == "single_notes" ? UiLocalization.GetResource("SampleFactory_SingleNotes") : UiLocalization.GetResource("SampleFactory_Chords"),
                status));
        }

        slotListView.ItemsSource = rows;
        SyncRegisterBox();
        if (!isBusy)
        {
            buildBtn.Content = missing > 0
                ? UiLocalization.Format("SampleFactory_BuildMissingSamples_2", missing)
                : UiLocalization.GetResource("SampleFactory_BuildMissingSamples_3");
            buildBtn.IsEnabled = missing > 0;
        }
    }

    private async Task BuildMissingForSelectedStyleAsync(IReadOnlyCollection<string>? forceRoles = null)
    {
        var bp = SelectedStyle;
        if (bp is null || !manifests.TryGetValue(bp.StyleId, out var manifest)) return;

        workCts?.Cancel();
        workCts = new CancellationTokenSource();
        SetBusy(true, indeterminate: false);
        progressBar.Value = 0;

        try
        {
            var progress = new Progress<StyleRenderProgress>(p =>
            {
                if (p.Total > 0)
                {
                    progressBar.IsIndeterminate = false;
                    progressBar.Maximum = p.Total;
                    progressBar.Value = Math.Clamp(p.Completed, 0, p.Total);
                }
                statusText.Text = p.Total > 0
                    ? $"({p.Completed}/{p.Total}) {p.Message}"
                    : p.Message;
            });

            var (rendered, reused, failed, errors) = await SampleFactoryPoolRenderer.BuildMissingSlotsAsync(
                bp, manifest, forceRoles: forceRoles, progress: progress, cancellationToken: workCts.Token);

            LastOutputDirectory = SampleFactoryWorkspace.SamplePoolDir;
            LastSummaryMessage = UiLocalization.Format("SampleFactory_RenderedReusedFailed", bp.DisplayName, rendered, reused, failed);
            statusText.Text = errors.Count > 0 ? $"{LastSummaryMessage} — {errors[0]}" : LastSummaryMessage;

            RefreshStyleList(bp.StyleId);
            RefreshSlotTable();

            if (failed > 0 && errors.Count > 0)
                AppDialog.ShowWarning(this, string.Join("\n", errors.Take(6)), Title);
        }
        catch (OperationCanceledException)
        {
            statusText.Text = UiLocalization.GetResource("SampleFactory_CanceledAlreadyRenderedSamples");
            RefreshStyleList(bp.StyleId);
            RefreshSlotTable();
        }
        catch (Exception ex)
        {
            statusText.Text = ex.Message;
            AppDialog.ShowWarning(this, ex.Message, Title);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task PreviewSelectedSlotAsync()
    {
        var row = SelectedSlotRow;
        if (row?.Slot.Selected is null || row.Blueprint is null || isBusy) return;
        statusText.Text = UiLocalization.Format("SampleFactory_Previewing", row.Synth, row.Preset);
        try
        {
            var effProfile = SampleFactoryMatcher.ResolveEffectiveProfile(row.Blueprint.RenderProfile, row.Slot.BaseMidiOverride);
            var wav = await SampleFactoryPoolRenderer.RenderPreviewAsync(row.Slot.Selected, effProfile);
            statusText.Text = wav is null
                ? UiLocalization.Format("SampleFactory_PreviewSilentNoAudible", row.Preset)
                : UiLocalization.Format("SampleFactory_PlayingPreview", row.Synth, row.Preset);
        }
        catch (Exception ex)
        {
            statusText.Text = UiLocalization.Format("SampleFactory_PreviewFailed", ex.Message);
        }
    }

    private void ShowAlternativePickerDialog()
    {
        var bp = SelectedStyle;
        var row = SelectedSlotRow;
        if (bp is null || row is null || !manifests.TryGetValue(bp.StyleId, out var manifest)) return;

        var dlg = new Window
        {
            Owner = this,
            Title = UiLocalization.Format("SampleFactory_ChooseAlternative_3", row.RoleLabel),
            Width = 680,
            Height = 420,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text")
        };

        var dock = new DockPanel { Margin = new Thickness(14) };
        var btnBar = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(btnBar, Dock.Bottom);
        var loadFileBtn = new Button { Content = UiLocalization.GetResource("SampleFactory_LoadVstPreset"), Padding = new Thickness(12, 5, 12, 5) };
        DockPanel.SetDock(loadFileBtn, Dock.Left);
        btnBar.Children.Add(loadFileBtn);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var okBtn = new Button { Content = UiLocalization.GetResource("SampleFactory_Apply"), Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(0, 0, 8, 0), IsDefault = true, IsEnabled = row.Slot.Alternatives.Count > 0 };
        var cancelBtn = new Button { Content = UiLocalization.GetResource("SampleFactory_Cancel_2"), Padding = new Thickness(12, 5, 12, 5), IsCancel = true };
        btns.Children.Add(okBtn);
        btns.Children.Add(cancelBtn);
        btnBar.Children.Add(btns);
        dock.Children.Add(btnBar);

        var list = new ListView
        {
            Background = UiTheme.Brush("WaveSurface"),
            Foreground = UiTheme.Brush("Text"),
            BorderBrush = UiTheme.Brush("Line")
        };
        var gv = new GridView();
        gv.Columns.Add(new GridViewColumn { Header = "Score", Width = 54, DisplayMemberBinding = new Binding(nameof(SlotCandidate.Score)) });
        gv.Columns.Add(new GridViewColumn { Header = "Synth", Width = 115, DisplayMemberBinding = new Binding(nameof(SlotCandidate.Instrument)) });
        gv.Columns.Add(new GridViewColumn { Header = "Preset", Width = 165, DisplayMemberBinding = new Binding(nameof(SlotCandidate.PresetName)) });
        gv.Columns.Add(new GridViewColumn { Header = UiLocalization.GetResource("SampleFactory_Comment"), Width = 290, DisplayMemberBinding = new Binding(nameof(SlotCandidate.Comment)) });
        list.View = gv;
        list.ItemsSource = row.Slot.Alternatives;
        if (row.Slot.Alternatives.Count > 0) list.SelectedIndex = 0;
        dock.Children.Add(list);
        dlg.Content = dock;

        loadFileBtn.Click += (_, _) =>
        {
            var external = PickExternalVstPresetCandidate(dlg, row.Slot.Role, row.Synth);
            if (external is null) return;
            SampleFactoryMatcher.ApplySlotAlternative(bp, manifest, row.Slot.Role, external);
            SampleFactoryWorkspace.SaveManifest(manifest);
            RefreshStyleList(bp.StyleId);
            RefreshSlotTable();
            statusText.Text = UiLocalization.Format("SampleFactory_Switched", row.RoleLabel, external.Instrument, external.PresetName);
            dlg.DialogResult = true;
        };

        okBtn.Click += (_, _) =>
        {
            if (list.SelectedItem is SlotCandidate chosen)
            {
                SampleFactoryMatcher.ApplySlotAlternative(bp, manifest, row.Slot.Role, chosen);
                SampleFactoryWorkspace.SaveManifest(manifest);
                RefreshStyleList(bp.StyleId);
                RefreshSlotTable();
                statusText.Text = UiLocalization.Format("SampleFactory_Switched", row.RoleLabel, chosen.Instrument, chosen.PresetName);
            }
            dlg.DialogResult = true;
        };
        dlg.ShowDialog();
    }

    private async Task RerenderSelectedSlotAsync()
    {
        var row = SelectedSlotRow;
        if (row?.Slot.Selected is null || isBusy) return;
        await BuildMissingForSelectedStyleAsync(forceRoles: [row.Slot.Role]);
    }

    private void ToggleSelectedSlotDisabled()
    {
        var bp = SelectedStyle;
        var row = SelectedSlotRow;
        if (bp is null || row is null || !manifests.TryGetValue(bp.StyleId, out var manifest)) return;
        row.Slot.Disabled = !row.Slot.Disabled;
        SampleFactoryWorkspace.SaveManifest(manifest);
        RefreshStyleList(bp.StyleId);
        RefreshSlotTable();
    }

    private void CreateNewStyleDialog()
    {
        var dlg = new Window
        {
            Owner = this,
            Title = UiLocalization.GetResource("SampleFactory_NewStyle_2"),
            Width = 420,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text")
        };

        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock { Text = UiLocalization.GetResource("SampleFactory_StyleNameEG"), Margin = new Thickness(0, 0, 0, 4) });
        var nameBox = new TextBox { Margin = new Thickness(0, 0, 0, 10) };
        panel.Children.Add(nameBox);

        panel.Children.Add(new TextBlock { Text = UiLocalization.GetResource("SampleFactory_DefaultBPM"), Margin = new Thickness(0, 0, 0, 4) });
        var bpmBox = new TextBox { Text = "120", Width = 80, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) };
        panel.Children.Add(bpmBox);

        panel.Children.Add(new TextBlock { Text = UiLocalization.GetResource("SampleFactory_DescriptionArrangementHint"), Margin = new Thickness(0, 0, 0, 4) });
        var hintBox = new TextBox { Text = UiLocalization.GetResource("SampleFactory_WarmPadsPunchyBass"), AcceptsReturn = false, Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(hintBox);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var saveBtn = new Button { Content = UiLocalization.GetResource("SampleFactory_Create"), Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancelBtn = new Button { Content = UiLocalization.GetResource("SampleFactory_Cancel_3"), Padding = new Thickness(12, 5, 12, 5), IsCancel = true };
        btns.Children.Add(saveBtn);
        btns.Children.Add(cancelBtn);
        panel.Children.Add(btns);
        dlg.Content = panel;

        saveBtn.Click += (_, _) =>
        {
            var name = nameBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(name)) return;
            var id = SampleFactoryWorkspace.SafeSegment(name.ToLowerInvariant().Replace(' ', '_'));
            double bpm = double.TryParse(bpmBox.Text.Trim(), out var b) ? Math.Clamp(b, 60, 200) : 120;

            var newBp = new StyleBlueprint
            {
                StyleId = id,
                DisplayName = name,
                DefaultBpm = bpm,
                TimeSignature = "4/4",
                ArrangementHint = hintBox.Text.Trim(),
                Slots =
                [
                    new StyleSlotBlueprint
                    {
                        Role = "pad",
                        Label = "Fläche / Pad",
                        RenderProfile = new StyleRenderProfile { Mode = "unique_chords", BaseMidi = 48, HoldSec = 2.2, TotalSec = 3.8, ChordTypes = ["maj", "min", "dim"] },
                        MatchRules = new StyleMatchRules { Types = ["Pad", "Strings"], PreferredSynths = ["Jun-6 V", "Jup-8 V4", "OP-Xa V"], BoostKeywords = ["warm", "classic", "80s", "pop"], BlockKeywords = ["glitch", "chord mode", "acid"] }
                    },
                    new StyleSlotBlueprint
                    {
                        Role = "bass",
                        Label = "Bass",
                        RenderProfile = new StyleRenderProfile { Mode = "single_notes", BaseMidi = 36, Octaves = 2, HoldSec = 0.6, TotalSec = 1.2 },
                        MatchRules = new StyleMatchRules { Types = ["Bass"], PreferredSynths = ["DX7 V", "Mini V4", "Jun-6 V"], BoostKeywords = ["punchy", "classic", "analog", "pop"], BlockKeywords = ["riser", "sfx", "bizarre"] }
                    },
                    new StyleSlotBlueprint
                    {
                        Role = "lead",
                        Label = "Hook-Lead",
                        RenderProfile = new StyleRenderProfile { Mode = "single_notes", BaseMidi = 60, Octaves = 2, HoldSec = 1.0, TotalSec = 2.0 },
                        MatchRules = new StyleMatchRules { Types = ["Synth Lead", "Lead", "Keys"], PreferredSynths = ["Prophet-5 V", "Jup-8 V4", "OP-Xa V"], BoostKeywords = ["melodic", "bright", "classic"], BlockKeywords = ["chord mode", "glitch", "noise"] }
                    }
                ]
            };

            SampleFactoryWorkspace.SaveStyle(newBp);
            ReloadStylesAndManifests(preserveSelectionId: newBp.StyleId);
            statusText.Text = UiLocalization.Format("SampleFactory_CreatedNewStyleJson", name, id);
            dlg.DialogResult = true;
        };

        dlg.ShowDialog();
    }

}