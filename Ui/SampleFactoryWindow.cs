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
    private readonly ComboBox registerBox;
    private bool updatingRegisterBox;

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
            Text = "SampleFactory (Experimental)",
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
        registerBox = new ComboBox
        {
            Width = 112,
            Margin = new Thickness(0, 0, 6, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
            ToolTip = UiLocalization.GetResource("SampleFactory_RegisterTooltip"),
            IsEnabled = false
        };
        foreach (var (midi, label) in SampleFactoryMatcher.RegisterChoices)
            registerBox.Items.Add(new RegisterChoice(midi, label));
        registerBox.SelectionChanged += (_, _) =>
        {
            if (updatingRegisterBox || registerBox.SelectedItem is not RegisterChoice choice) return;
            ApplySelectedSlotRegister(choice.Midi);
        };
        var openPoolBtn = new Button { Content = UiLocalization.GetResource("SampleFactory_OpenSamplePool"), Padding = new Thickness(10, 4, 10, 4) };
        openPoolBtn.Click += (_, _) =>
        {
            var dir = SampleFactoryWorkspace.SamplePoolDir;
            System.IO.Directory.CreateDirectory(dir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        };
        slotBtns.Children.Add(previewBtn);
        slotBtns.Children.Add(altBtn);
        slotBtns.Children.Add(new TextBlock { Text = UiLocalization.GetResource("SampleFactory_Register"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) });
        slotBtns.Children.Add(registerBox);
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
        gv.Columns.Add(new GridViewColumn { Header = UiLocalization.GetResource("SampleFactory_Role"), Width = 160, DisplayMemberBinding = new Binding(nameof(SlotRowView.RoleLabel)) });
        gv.Columns.Add(new GridViewColumn { Header = "Synth", Width = 105, DisplayMemberBinding = new Binding(nameof(SlotRowView.Synth)) });
        gv.Columns.Add(new GridViewColumn { Header = "Preset", Width = 155, DisplayMemberBinding = new Binding(nameof(SlotRowView.Preset)) });
        gv.Columns.Add(new GridViewColumn { Header = UiLocalization.GetResource("SampleFactory_RegisterColumn"), Width = 58, DisplayMemberBinding = new Binding(nameof(SlotRowView.RegisterLabel)) });
        gv.Columns.Add(new GridViewColumn { Header = UiLocalization.GetResource("SampleFactory_Mode"), Width = 86, DisplayMemberBinding = new Binding(nameof(SlotRowView.ModeLabel)) });
        gv.Columns.Add(new GridViewColumn { Header = "Status", Width = 116, DisplayMemberBinding = new Binding(nameof(SlotRowView.StatusLabel)) });
        slotListView.View = gv;
        slotListView.ContextMenu = BuildSlotContextMenu();
        slotListView.SelectionChanged += (_, _) => SyncRegisterBox();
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


    private static string LocalizeStyleName(StyleBlueprint bp)
    {
        var key = $"SampleFactory_Style_{bp.StyleId.ToLowerInvariant()}_Name";
        var res = UiLocalization.GetResource(key, string.Empty);
        return string.IsNullOrEmpty(res) ? bp.DisplayName : res;
    }

    private static string LocalizeStyleHint(StyleBlueprint bp)
    {
        var key = $"SampleFactory_Style_{bp.StyleId.ToLowerInvariant()}_Hint";
        var res = UiLocalization.GetResource(key, string.Empty);
        return string.IsNullOrEmpty(res) ? bp.ArrangementHint : res;
    }

    private static string LocalizeRoleLabel(string styleId, string role, string fallback)
    {
        var key = $"SampleFactory_Role_{styleId.ToLowerInvariant()}_{role.ToLowerInvariant()}";
        var res = UiLocalization.GetResource(key, string.Empty);
        return string.IsNullOrEmpty(res) ? fallback : res;
    }

    private void SetBusy(bool busy, bool indeterminate = false)
    {
        isBusy = busy;
        styleListBox.IsEnabled = !busy;
        slotListView.IsEnabled = !busy;
        newStyleBtn.IsEnabled = !busy;
        scanBtn.IsEnabled = !busy;
        registerBox.IsEnabled = !busy && SelectedSlotRow?.Blueprint is not null;
        progressBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        progressBar.IsIndeterminate = busy && indeterminate;
        buildBtn.Content = busy ? UiLocalization.GetResource("SampleFactory_Cancel_4") : UiLocalization.GetResource("SampleFactory_BuildMissingSamples_4");
        buildBtn.IsEnabled = true;
        if (!busy) RefreshSlotTable();
    }

    private SlotCandidate? PickExternalVstPresetCandidate(Window owner, string role, string? preferredSynth)
    {
        var openDlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = UiLocalization.GetResource("SampleFactory_LoadVstPreset"),
            Filter = UiLocalization.GetResource("SampleFactory_ExternalPresetFilter"),
            CheckFileExists = true
        };
        if (openDlg.ShowDialog(owner) != true) return null;

        var instruments = Vst3InstrumentCatalog.LoadCache();
        if (instruments.Count == 0)
        {
            AppDialog.ShowInfo(owner, UiLocalization.GetResource("MainWindowVst_PleaseSelectInstrumentFrom"), Title);
            return null;
        }

        var chosen = instruments.FirstOrDefault(i => string.Equals(i.Name, preferredSynth, StringComparison.OrdinalIgnoreCase)) ?? instruments[0];
        var picker = new Window
        {
            Owner = owner,
            Title = UiLocalization.GetResource("SampleFactory_SelectInstrumentForPreset"),
            Width = 420,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text")
        };
        var panel = new StackPanel { Margin = new Thickness(14) };
        panel.Children.Add(new TextBlock { Text = System.IO.Path.GetFileName(openDlg.FileName), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        var combo = new ComboBox { ItemsSource = instruments, DisplayMemberPath = nameof(Vst3InstrumentDescriptor.DisplayName), SelectedItem = chosen, Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(combo);
        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = UiLocalization.GetResource("SampleFactory_Apply"), Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new Button { Content = UiLocalization.GetResource("SampleFactory_Cancel_2"), Padding = new Thickness(12, 4, 12, 4), IsCancel = true };
        ok.Click += (_, _) => picker.DialogResult = true;
        btns.Children.Add(ok);
        btns.Children.Add(cancel);
        panel.Children.Add(btns);
        picker.Content = panel;
        if (picker.ShowDialog() != true || combo.SelectedItem is not Vst3InstrumentDescriptor selectedInstrument)
            return null;

        return SampleFactoryMatcher.CreateExternalPresetCandidate(selectedInstrument, openDlg.FileName, role);
    }

    private void SyncRegisterBox()
    {
        updatingRegisterBox = true;
        try
        {
            var row = SelectedSlotRow;
            registerBox.IsEnabled = !isBusy && row?.Blueprint is not null;
            if (row?.Blueprint is null)
            {
                registerBox.SelectedIndex = -1;
                return;
            }
            var target = registerBox.Items.OfType<RegisterChoice>().FirstOrDefault(c => c.Midi == row.EffectiveBaseMidi);
            registerBox.SelectedItem = target;
        }
        finally
        {
            updatingRegisterBox = false;
        }
    }

    private void ApplySelectedSlotRegister(int baseMidi)
    {
        var bp = SelectedStyle;
        var row = SelectedSlotRow;
        if (bp is null || row is null || !manifests.TryGetValue(bp.StyleId, out var manifest)) return;
        var role = row.Slot.Role;
        SampleFactoryMatcher.ApplySlotRegisterOverride(bp, manifest, role, baseMidi);
        SampleFactoryWorkspace.SaveManifest(manifest);
        RefreshStyleList(bp.StyleId);
        RefreshSlotTable();
        slotListView.SelectedItem = slotListView.Items.OfType<SlotRowView>().FirstOrDefault(r => string.Equals(r.Slot.Role, role, StringComparison.OrdinalIgnoreCase));
        statusText.Text = UiLocalization.Format("SampleFactory_RegisterChanged", row.RoleLabel, SampleFactoryMatcher.FormatRegisterLabel(baseMidi));
    }

    private sealed record RegisterChoice(int Midi, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record StyleListItem(StyleBlueprint Blueprint, string Badge, bool IsReady, bool HasSuggestions);

    private sealed record SlotRowView(
        StyleManifestSlot Slot,
        StyleSlotBlueprint? Blueprint,
        string RoleLabel,
        string Synth,
        string Preset,
        int EffectiveBaseMidi,
        string RegisterLabel,
        string ModeLabel,
        string StatusLabel);
}