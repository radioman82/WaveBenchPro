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
            Text = UiLocalization.GetResource("SampleFactory_1CaptureKeyMap"),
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
            Content = UiLocalization.GetResource("SampleFactory_ChooseKitEditor"),
            Padding = new Thickness(12, 5, 12, 5),
            Margin = new Thickness(0, 0, 8, 0),
            ToolTip = UiLocalization.GetResource("SampleFactory_OpensPluginIsolatedProcess")
        };
        kmCaptureBtn.Click += async (_, _) => await RunKeyMapCaptureAsync();

        kmExtractBtn = new Button
        {
            Content = UiLocalization.GetResource("SampleFactory_ExtractKeys"),
            Padding = new Thickness(12, 5, 12, 5),
            Margin = new Thickness(0, 0, 8, 0),
            FontWeight = FontWeights.SemiBold,
            ToolTip = UiLocalization.GetResource("SampleFactory_SinglePassContinuousRender")
        };
        kmExtractBtn.Click += async (_, _) => await RunKeyMapExtractAsync();

        kmCancelBtn = new Button
        {
            Content = UiLocalization.GetResource("SampleFactory_Cancel_5"),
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
        advRow1.Children.Add(new TextBlock { Text = UiLocalization.GetResource("SampleFactory_MIDIRange"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        kmMidiStartBox = new TextBox { Text = "24", Width = 42, Margin = new Thickness(0, 0, 4, 0), TextAlignment = TextAlignment.Center };
        kmMidiEndBox = new TextBox { Text = "96", Width = 42, Margin = new Thickness(0, 0, 14, 0), TextAlignment = TextAlignment.Center };
        advRow1.Children.Add(kmMidiStartBox);
        advRow1.Children.Add(new TextBlock { Text = "–", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
        advRow1.Children.Add(kmMidiEndBox);
        advRow1.Children.Add(new TextBlock { Text = UiLocalization.GetResource("SampleFactory_SlotSec40"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        kmSlotSecBox = new TextBox { Text = "3.0", Width = 46, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        advRow1.Children.Add(kmSlotSecBox);

        kmSliceWavBtn = new Button
        {
            Content = UiLocalization.GetResource("SampleFactory_SliceRecordedWAV"),
            Padding = new Thickness(10, 3, 10, 3),
            ToolTip = UiLocalization.GetResource("SampleFactory_SafeFallbackWithoutLoading")
        };
        kmSliceWavBtn.Click += async (_, _) => await RunKeyMapSliceRecordedWavAsync();
        advRow1.Children.Add(kmSliceWavBtn);
        advStack.Children.Add(advRow1);

        var advRow2 = new WrapPanel();
        advRow2.Children.Add(new TextBlock { Text = UiLocalization.GetResource("SampleFactory_KitNameOptional"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        kmKitNameBox = new TextBox
        {
            Text = string.Empty,
            Width = 150,
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 14, 0),
            ToolTip = UiLocalization.GetResource("SampleFactory_LeaveBlankAutomaticName")
        };
        advRow2.Children.Add(kmKitNameBox);

        advRow2.Children.Add(new TextBlock { Text = UiLocalization.GetResource("SampleFactory_LoadExtractedKit"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        kmSavedKitsBox = new ComboBox
        {
            Width = 220,
            ToolTip = UiLocalization.GetResource("SampleFactory_ReOpenPreviouslyExtracted")
        };
        kmSavedKitsBox.SelectionChanged += (_, _) =>
        {
            if (kmUpdatingSavedKits || kmSavedKitsBox.SelectedItem is not SavedKeyMapKit saved) return;
            if (kmKitNameBox is not null) kmKitNameBox.Text = saved.KitName;
            LoadKeyMapReviewFromIndex(saved.IndexPath, saved.RawDir, saved.Instrument);
            if (kmStatusText is not null)
                kmStatusText.Text = UiLocalization.Format("SampleFactory_LoadedKitSamples", saved.Instrument, saved.KitName, keyMapRows.Count);
        };
        advRow2.Children.Add(kmSavedKitsBox);
        advStack.Children.Add(advRow2);

        top.Children.Add(new Expander
        {
            Header = UiLocalization.GetResource("SampleFactory_AdvancedMIDIRangeSlot"),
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
            Text = UiLocalization.GetResource("SampleFactory_3BuildDrumKits"),
            FontWeight = FontWeights.SemiBold,
            Foreground = UiTheme.Brush("AccentLight"),
            Margin = new Thickness(0, 0, 0, 4)
        });

        var styleRow = new DockPanel();
        var checks = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var (id, label) in new[]
        {
            ("schlager_80er", UiLocalization.GetResource("SampleFactory_Schlager80s")),
            ("italo_disco", "Italo-Disco"),
            ("eurodance", UiLocalization.GetResource("SampleFactory_Eurodance90s")),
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
            Content = UiLocalization.GetResource("SampleFactory_OpenDrumsFolder"),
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
            Content = UiLocalization.GetResource("SampleFactory_BuildDrumKitsStyles"),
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
            Text = UiLocalization.GetResource("SampleFactory_ExperimentalFeatureIsolatedChild"),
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
            Text = UiLocalization.GetResource("SampleFactory_2ReviewRolesAdjust"),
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
        grid.Columns.Add(new DataGridTextColumn { Header = UiLocalization.GetResource("SampleFactory_File"), Binding = new Binding(nameof(KeyMapReviewRow.File)), Width = 140, IsReadOnly = true });
        grid.Columns.Add(new DataGridTextColumn { Header = UiLocalization.GetResource("SampleFactory_Duration"), Binding = new Binding(nameof(KeyMapReviewRow.DurationDisplay)), Width = 80, IsReadOnly = true });
        grid.Columns.Add(new DataGridTextColumn { Header = UiLocalization.GetResource("SampleFactory_Guess"), Binding = new Binding(nameof(KeyMapReviewRow.Guess)), Width = 100, IsReadOnly = true });
        grid.Columns.Add(new DataGridComboBoxColumn
        {
            Header = UiLocalization.GetResource("SampleFactory_Role_2"),
            ItemsSource = SampleFactoryKeyMap.CanonicalDrumRoles,
            SelectedItemBinding = new Binding(nameof(KeyMapReviewRow.AssignedRole)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
            Width = 130
        });

        var playTemplate = new DataTemplate();
        var playFactory = new FrameworkElementFactory(typeof(Button));
        playFactory.SetValue(ContentControl.ContentProperty, UiLocalization.GetResource("SampleFactory_Preview_2"));
        playFactory.SetValue(Control.PaddingProperty, new Thickness(8, 1, 8, 1));
        playFactory.AddHandler(Button.ClickEvent, new RoutedEventHandler((s, _) =>
        {
            if (s is Button { DataContext: KeyMapReviewRow r } && File.Exists(r.FullPath))
                SampleFactoryPoolRenderer.PlayPreviewFile(r.FullPath);
        }));
        playTemplate.VisualTree = playFactory;
        grid.Columns.Add(new DataGridTemplateColumn { Header = UiLocalization.GetResource("SampleFactory_Preview_3"), CellTemplate = playTemplate, Width = 95 });

        center.Children.Add(grid);
        dock.Children.Add(center);
        RefreshSavedKeyMapKits();
        return dock;
    }

}