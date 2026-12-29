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

/// <summary>
/// Zero-Config SampleFactory UI (Section 7 of specification):
/// - Left column: Style blueprints (Schlager (80er), Italo-Disco, Eurodance (90er), Techno, ...) with status badges
/// - Right column: Compact 4-6 row slot assignment table (Rolle | Synth | Preset | Modus | Status)
/// - Context menu: Vorhören, Alternative wählen (Top-10), Slot neu rendern, Slot deaktivieren
/// - Bottom bar: "Fehlende Samples bauen", "Neuen Stil anlegen", subtle progress + delta-scan status.
/// </summary>
internal sealed partial class SampleFactoryWindow : Window
{

    private readonly ListBox styleListBox = new()
    {
        Background = UiTheme.Brush("WaveSurface"),
        Foreground = UiTheme.Brush("Text"),
        BorderBrush = UiTheme.Brush("Line"),
        HorizontalContentAlignment = HorizontalAlignment.Stretch
    };

    private readonly TextBlock styleTitleText = new()
    {
        FontSize = 15,
        FontWeight = FontWeights.SemiBold,
        Foreground = UiTheme.Brush("AccentLight")
    };

    private readonly TextBlock styleHintText = new()
    {
        Foreground = UiTheme.Brush("Muted"),
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 2, 0, 8)
    };

    private readonly ListView slotListView = new()
    {
        Background = UiTheme.Brush("WaveSurface"),
        Foreground = UiTheme.Brush("Text"),
        BorderBrush = UiTheme.Brush("Line")
    };

    private readonly ProgressBar progressBar = new()
    {
        Height = 14,
        Minimum = 0,
        Maximum = 100,
        Value = 0,
        Visibility = Visibility.Collapsed,
        Margin = new Thickness(0, 0, 0, 4)
    };

    private readonly TextBlock statusText = new()
    {
        Foreground = UiTheme.Brush("Muted"),
        TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center
    };

    private readonly Button buildBtn;
    private readonly Button newStyleBtn;
    private readonly Button scanBtn;
    private readonly Button closeBtn;

    private List<StyleBlueprint> styles = new();
    private List<CatalogPresetRecord> catalogPresets = new();
    private readonly Dictionary<string, StyleManifest> manifests = new(StringComparer.OrdinalIgnoreCase);

    private CancellationTokenSource? workCts;
    private bool isBusy;

    public string? LastOutputDirectory { get; private set; }
    public string? LastSummaryMessage { get; private set; }

    public SampleFactoryWindow(
        Window? owner,
        AppSettings appSettings,
        IReadOnlyList<Vst3InstrumentDescriptor> catalog,
        int sampleRate,
        double defaultBpm)
    {
        _ = appSettings;
        _ = catalog;
        _ = sampleRate;
        _ = defaultBpm;

        Owner = owner;
        Title = AppDialog.FormatTitle("SampleFactory");
        Width = 980;
        Height = 580;
        MinWidth = 760;
        MinHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = UiTheme.Brush("Surface");
        Foreground = UiTheme.Brush("Text");
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12;

        var root = new DockPanel { Margin = new Thickness(16) };

        // Header
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(header, Dock.Top);
        header.Children.Add(new TextBlock
        {
            Text = "SampleFactory",
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = UiTheme.Brush("AccentLight")
        });
        header.Children.Add(new TextBlock
        {
            Text = UiLocalization.GetResource("SampleFactory_PickStyleReviewAssigned"),
            Foreground = UiTheme.Brush("Muted"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 0)
        });
        root.Children.Add(header);

        var styleTabPanel = new DockPanel { Margin = new Thickness(10) };

        // Bottom bar for Style Libraries tab (actions + progress)
        var bottom = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        DockPanel.SetDock(bottom, Dock.Bottom);
        bottom.Children.Add(progressBar);

        var actionDock = new DockPanel();
        var rightBtns = new StackPanel { Orientation = Orientation.Horizontal };

        buildBtn = new Button
        {
            Content = UiLocalization.GetResource("SampleFactory_BuildMissingSamples"),
            Padding = new Thickness(16, 6, 16, 6),
            Margin = new Thickness(0, 0, 8, 0),
            FontWeight = FontWeights.SemiBold,
            IsDefault = true
        };
        buildBtn.Click += async (_, _) =>
        {
            if (isBusy)
            {
                buildBtn.IsEnabled = false;
                statusText.Text = UiLocalization.GetResource("SampleFactory_CancelRequestedStoppingActive");
                workCts?.Cancel();
            }
            else
            {
                await BuildMissingForSelectedStyleAsync();
            }
        };

        newStyleBtn = new Button
        {
            Content = UiLocalization.GetResource("SampleFactory_NewStyle"),
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(0, 0, 8, 0)
        };
        newStyleBtn.Click += (_, _) => CreateNewStyleDialog();

        scanBtn = new Button
        {
            Content = UiLocalization.GetResource("SampleFactory_ScanCatalog"),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 0, 8, 0),
            ToolTip = UiLocalization.GetResource("SampleFactory_DeltaScanNewlyInstalled")
        };
        scanBtn.Click += async (_, _) => await RunCatalogScanAsync(force: false);

        closeBtn = new Button
        {
            Content = UiLocalization.GetResource("SampleFactory_Close_2"),
            Width = 90,
            Padding = new Thickness(10, 6, 10, 6),
            IsCancel = true
        };
        closeBtn.Click += (_, _) =>
        {
            workCts?.Cancel();
            Close();
        };

        rightBtns.Children.Add(buildBtn);
        rightBtns.Children.Add(newStyleBtn);
        rightBtns.Children.Add(scanBtn);
        DockPanel.SetDock(rightBtns, Dock.Right);
        actionDock.Children.Add(rightBtns);
        actionDock.Children.Add(statusText);
        bottom.Children.Add(actionDock);
        styleTabPanel.Children.Add(bottom);

        var sharedFooter = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0)
        };
        DockPanel.SetDock(sharedFooter, Dock.Bottom);
        sharedFooter.Children.Add(closeBtn);
        root.Children.Add(sharedFooter);

        // Main 2-column layout
        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Left: Styles list
        var leftPanel = new DockPanel();
        var leftHeader = new TextBlock
        {
            Text = UiLocalization.GetResource("SampleFactory_Styles"),
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 6)
        };
        DockPanel.SetDock(leftHeader, Dock.Top);
        leftPanel.Children.Add(leftHeader);
        styleListBox.SelectionChanged += (_, _) => RefreshSlotTable();
        leftPanel.Children.Add(styleListBox);
        Grid.SetColumn(leftPanel, 0);
        body.Children.Add(leftPanel);

        // Right: Slot assignment table
        var rightPanel = new DockPanel();
        var rightTop = new StackPanel();
        DockPanel.SetDock(rightTop, Dock.Top);
        rightTop.Children.Add(styleTitleText);
        rightTop.Children.Add(styleHintText);
        rightPanel.Children.Add(rightTop);

        var rightActions = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var slotBtns = new StackPanel { Orientation = Orientation.Horizontal };
        var previewBtn = new Button { Content = UiLocalization.GetResource("SampleFactory_Preview"), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 0) };
        previewBtn.Click += async (_, _) => await PreviewSelectedSlotAsync();
        var altBtn = new Button { Content = UiLocalization.GetResource("SampleFactory_ChooseAlternative"), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 0) };
        altBtn.Click += (_, _) => ShowAlternativePickerDialog();
        var openPoolBtn = new Button { Content = UiLocalization.GetResource("SampleFactory_OpenSamplePool"), Padding = new Thickness(10, 4, 10, 4) };
        openPoolBtn.Click += (_, _) =>
        {
            var dir = SampleFactoryWorkspace.SamplePoolDir;
            System.IO.Directory.CreateDirectory(dir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        };
        slotBtns.Children.Add(previewBtn);
        slotBtns.Children.Add(altBtn);
        slotBtns.Children.Add(openPoolBtn);
        DockPanel.SetDock(slotBtns, Dock.Left);
        rightActions.Children.Add(slotBtns);
        rightActions.Children.Add(new TextBlock
        {
            Text = $"Pool: {SampleFactoryWorkspace.SamplePoolDir}",
            Foreground = UiTheme.Brush("Muted"),
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            TextTrimming = TextTrimming.CharacterEllipsis,
            ToolTip = SampleFactoryWorkspace.SamplePoolDir
        });
        DockPanel.SetDock(rightActions, Dock.Bottom);
        rightPanel.Children.Add(rightActions);

        var gv = new GridView();
        gv.Columns.Add(new GridViewColumn { Header = UiLocalization.GetResource("SampleFactory_Role"), Width = 175, DisplayMemberBinding = new Binding(nameof(SlotRowView.RoleLabel)) });
        gv.Columns.Add(new GridViewColumn { Header = "Synth", Width = 110, DisplayMemberBinding = new Binding(nameof(SlotRowView.Synth)) });
        gv.Columns.Add(new GridViewColumn { Header = "Preset", Width = 170, DisplayMemberBinding = new Binding(nameof(SlotRowView.Preset)) });
        gv.Columns.Add(new GridViewColumn { Header = UiLocalization.GetResource("SampleFactory_Mode"), Width = 92, DisplayMemberBinding = new Binding(nameof(SlotRowView.ModeLabel)) });
        gv.Columns.Add(new GridViewColumn { Header = "Status", Width = 128, DisplayMemberBinding = new Binding(nameof(SlotRowView.StatusLabel)) });
        slotListView.View = gv;
        slotListView.ContextMenu = BuildSlotContextMenu();
        slotListView.MouseDoubleClick += async (_, _) => await PreviewSelectedSlotAsync();
        rightPanel.Children.Add(slotListView);

        Grid.SetColumn(rightPanel, 2);
        body.Children.Add(rightPanel);

        styleTabPanel.Children.Add(body);
        var tabs = new TabControl
        {
            Background = UiTheme.Brush("Surface"),
            BorderBrush = UiTheme.Brush("Line")
        };
        tabs.Items.Add(new TabItem
        {
            Header = UiLocalization.GetResource("SampleFactory_StyleLibraries"),
            Content = styleTabPanel
        });
        tabs.Items.Add(new TabItem
        {
            Header = UiLocalization.GetResource("SampleFactory_KeyMapKitsExperimental"),
            Content = BuildKeyMapExperimentalTab(catalog)
        });
        root.Children.Add(tabs);
        Content = root;

        Closing += (_, _) =>
        {
            workCts?.Cancel();
            kmCts?.Cancel();
            _ = Task.Run(SampleFactoryPoolRenderer.StopPreview);
        };
        Loaded += async (_, _) => await InitializeAsync();
    }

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
            bool ready = slotBp is not null && !slot.Disabled && SampleFactoryWorkspace.IsPoolSlotReady(slot.PoolRelativeDir, slotBp.RenderProfile);
            if (!slot.Disabled && !ready && slot.Selected is not null) missing++;

            string status = slot.Disabled
                ? UiLocalization.GetResource("SampleFactory_Disabled")
                : slot.Selected is null
                    ? UiLocalization.GetResource("SampleFactory_NoMatch")
                    : ready
                        ? (slot.HasBetterSuggestion ? UiLocalization.GetResource("SampleFactory_ReadyTip") : UiLocalization.GetResource("SampleFactory_Ready_2"))
                        : UiLocalization.GetResource("SampleFactory_Missing");

            rows.Add(new SlotRowView(
                slot,
                slotBp,
                LocalizeRoleLabel(bp.StyleId, slot.Role, slot.Label),
                slot.Selected?.Instrument ?? "—",
                slot.Selected?.PresetName ?? "—",
                slot.Mode == "single_notes" ? UiLocalization.GetResource("SampleFactory_SingleNotes") : UiLocalization.GetResource("SampleFactory_Chords"),
                status));
        }

        slotListView.ItemsSource = rows;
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
            var wav = await SampleFactoryPoolRenderer.RenderPreviewAsync(row.Slot.Selected, row.Blueprint.RenderProfile);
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
        if (row.Slot.Alternatives.Count == 0)
        {
            AppDialog.ShowInfo(this, UiLocalization.GetResource("SampleFactory_NoAlternativePresetsAvailable"), Title);
            return;
        }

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
        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(btns, Dock.Bottom);
        var okBtn = new Button { Content = UiLocalization.GetResource("SampleFactory_Apply"), Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancelBtn = new Button { Content = UiLocalization.GetResource("SampleFactory_Cancel_2"), Padding = new Thickness(12, 5, 12, 5), IsCancel = true };
        btns.Children.Add(okBtn);
        btns.Children.Add(cancelBtn);
        dock.Children.Add(btns);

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
        list.SelectedIndex = 0;
        dock.Children.Add(list);
        dlg.Content = dock;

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

    private static string LocalizeStyleName(StyleBlueprint bp)
    {
        if (!UiLocalization.IsEnglish) return bp.DisplayName;
        return bp.StyleId.ToLowerInvariant() switch
        {
            "schlager_80er" => "Schlager (80s)",
            "eurodance" => "Eurodance (90s)",
            "italo_disco" => "Italo-Disco",
            "techno" => "Techno",
            _ => bp.DisplayName
        };
    }

    private static string LocalizeStyleHint(StyleBlueprint bp)
    {
        if (!UiLocalization.IsEnglish) return bp.ArrangementHint;
        return bp.StyleId.ToLowerInvariant() switch
        {
            "schlager_80er" => "Catchy major or parallel minor harmonies, clear 4-on-the-floor structure, warm background pads, and bright synth-brass accents in the chorus.",
            "italo_disco" => "Driving octave synth bass, sparkling arpeggio/pluck keys, dramatic 80s strings, and crisp synth-brass hooks.",
            "eurodance" => "High tempo, punchy piano/organ stabs, tight offbeat bass, 4-on-the-floor kick (every beat!), and wide unison/rave leads.",
            "techno" => "Hypnotic and stripped back: minor chord stabs, deep sub/acid basses, and dark atmospheric pads.",
            _ => bp.ArrangementHint
        };
    }

    private static string LocalizeRoleLabel(string styleId, string role, string fallback)
    {
        if (!UiLocalization.IsEnglish) return fallback;
        return (styleId.ToLowerInvariant(), role.ToLowerInvariant()) switch
        {
            ("schlager_80er", "pad") => "Warm Pad",
            ("schlager_80er", "strings") => "80s Strings",
            ("schlager_80er", "brass") => "Synth-Brass Stabs",
            ("schlager_80er", "epiano_bell") => "E-Piano / Bells",
            ("schlager_80er", "bass") => "Schlager Bass",
            ("schlager_80er", "lead") => "Hook Melody Lead",
            ("italo_disco", "pad") => "Synthwave / Italo Pad",
            ("italo_disco", "brass") => "Italo Brass / Stab",
            ("italo_disco", "pluck") => "Sparkling Pluck / Keys",
            ("italo_disco", "bass") => "Octave Bass",
            ("italo_disco", "lead") => "Italo Hook Lead",
            ("eurodance", "piano_organ") => "90s Dance Piano / Organ",
            ("eurodance", "pad") => "Wide Dance Pad",
            ("eurodance", "bass") => "Offbeat Dance Bass",
            ("eurodance", "lead") => "90s Hook Lead",
            ("techno", "stab") => "Techno Chord Stab",
            ("techno", "acid_bass") => "Acid / Techno Bass",
            ("techno", "dark_pad") => "Dark Atmosphere",
            ("techno", "lead_arp") => "Hypnotic Lead",
            (_, "pad") when fallback == "Fläche / Pad" => "Pad",
            _ => fallback
        };
    }

    private void SetBusy(bool busy, bool indeterminate = false)
    {
        isBusy = busy;
        styleListBox.IsEnabled = !busy;
        slotListView.IsEnabled = !busy;
        newStyleBtn.IsEnabled = !busy;
        scanBtn.IsEnabled = !busy;
        progressBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        progressBar.IsIndeterminate = busy && indeterminate;
        buildBtn.Content = busy ? UiLocalization.GetResource("SampleFactory_Cancel_4") : UiLocalization.GetResource("SampleFactory_BuildMissingSamples_4");
        buildBtn.IsEnabled = true;
        if (!busy) RefreshSlotTable();
    }

    private sealed record StyleListItem(StyleBlueprint Blueprint, string Badge, bool IsReady, bool HasSuggestions);

    private sealed record SlotRowView(
        StyleManifestSlot Slot,
        StyleSlotBlueprint? Blueprint,
        string RoleLabel,
        string Synth,
        string Preset,
        string ModeLabel,
        string StatusLabel);
}
