using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace WaveBenchPro;

/// <summary>Was der Ordnerbaum-Scandialog suchen soll.</summary>
public enum ScanTarget
{
    /// <summary>Nur VST3-Effekte (Effekte-Katalog).</summary>
    Effects,

    /// <summary>Nur VST3-Instrumente (VSTi, Instrumenten-Katalog).</summary>
    Instruments,

    /// <summary>Beides – Ergebnisse werden auf beide Kataloge verteilt.</summary>
    Both
}

/// <summary>Ein Ordner-Knoten im Scan-Baum. Kinder werden erst beim Aufklappen geladen.</summary>
internal sealed class ScanFolderNode : INotifyPropertyChanged
{
    public string Name { get; }
    public string FullPath { get; }
    public ObservableCollection<ScanFolderNode> Children { get; } = new();
    public ScanFolderNode? Parent { get; private set; }
    public bool ChildrenLoaded { get; private set; }

    private bool isChecked;
    public bool IsChecked
    {
        get => isChecked;
        set
        {
            if (isChecked == value) return;
            SetCheckedSilent(value);
            if (value)
            {
                // Hierarchisch exklusiv: Anhaken entfernt Haken bei allen Oberordnern
                // (sonst würde z. B. angehaktes "C:\" rekursiv ALLES scannen) und bei
                // allen geladenen Unterordnern (redundant, Parent inkludiert sie bereits).
                var p = Parent;
                while (p != null) { p.SetCheckedSilent(false); p = p.Parent; }
                ClearDescendants(this);
            }
        }
    }

    private void SetCheckedSilent(bool value)
    {
        if (isChecked == value) return;
        isChecked = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
    }

    private static void ClearDescendants(ScanFolderNode node)
    {
        foreach (var child in node.Children)
        {
            child.SetCheckedSilent(false);
            ClearDescendants(child);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ScanFolderNode(string name, string fullPath)
    {
        Name = name;
        FullPath = fullPath;
    }

    public void EnsureChildrenLoaded()
    {
        if (ChildrenLoaded) return;
        ChildrenLoaded = true;
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(FullPath))
            {
                try
                {
                    var dirName = Path.GetFileName(dir);
                    if (string.IsNullOrWhiteSpace(dirName)) continue;
                    Children.Add(new ScanFolderNode(dirName, dir) { Parent = this });
                }
                catch (UnauthorizedAccessException) { }
                catch (IOException) { }
            }
        }
        catch (UnauthorizedAccessException) { }
        catch (IOException) { }
    }
}

/// <summary>Ein gefundenes Plugin in der Ergebnisliste mit Anhaken-Status.</summary>
internal sealed class VstResultEntry : INotifyPropertyChanged
{
    public Vst3PluginDescriptorBase Descriptor { get; }
    public string DisplayName => Descriptor.DisplayName;

    private bool isTaken;
    public bool IsTaken
    {
        get => isTaken;
        set
        {
            if (isTaken == value) return;
            isTaken = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsTaken)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public VstResultEntry(Vst3PluginDescriptorBase descriptor) => Descriptor = descriptor;
}

/// <summary>
/// Dialog: Ordnerbaum (Unterordner werden erst beim Aufklappen geladen), nur angehakte Ordner
/// werden gescannt, gefundene Plugins werden einzeln angehakt und übernommen.
/// Über <see cref="ScanTarget"/> wird zwischen Effekten, Instrumenten oder beidem unterschieden.
/// </summary>
internal sealed class VstScanDialog : Window
{
    private readonly TreeView tree;
    private readonly TextBlock statusText;
    private readonly ProgressBar progressBar;
    private readonly Button scanButton;
    private readonly Button takeButton;
    private readonly Button removeButton;
    private readonly ListView resultList;
    private readonly ObservableCollection<ScanFolderNode> roots = new();
    private readonly ObservableCollection<VstResultEntry> resultEntries = new();
    private readonly ScanTarget target;
    private CancellationTokenSource? cts;
    private bool showingScanResults;

    public bool CatalogChanged { get; private set; }

    private string PluginNoun => target switch
    {
        ScanTarget.Instruments => UiLocalization.GetResource("VstScanDialog_VST3Instruments"),
        ScanTarget.Both => UiLocalization.GetResource("VstScanDialog_VST3Plugins"),
        _ => UiLocalization.GetResource("VstScanDialog_VST3Effects")
    };

    public IReadOnlyList<Vst3PluginDescriptorBase>? Result { get; private set; }

    public VstScanDialog(Window owner, ScanTarget target = ScanTarget.Effects)
    {
        this.target = target;
        Owner = owner;
        Title = target switch
        {
            ScanTarget.Instruments => UiLocalization.GetResource("VstScanDialog_ScanVST3InstrumentsSelect"),
            ScanTarget.Both => UiLocalization.GetResource("VstScanDialog_ScanVST3PluginsSelect"),
            _ => UiLocalization.GetResource("VstScanDialog_ScanVST3EffectsSelect")
        };
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Width = 780;
        Height = 580;
        MinWidth = 560;
        MinHeight = 420;
        ShowInTaskbar = false;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;
        Background = (Brush)(Application.Current.TryFindResource("Surface") ?? Brushes.Black);
        Foreground = (Brush)(Application.Current.TryFindResource("Text") ?? Brushes.White);

        var rootPanel = new DockPanel { Margin = new Thickness(10) };

        var header = new TextBlock
        {
            Text = UiLocalization.Format("VstScanDialog_ExpandCheckFoldersScan", PluginNoun),
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)(Application.Current.TryFindResource("Muted") ?? Brushes.Gray),
            Margin = new Thickness(0, 0, 0, 8)
        };
        DockPanel.SetDock(header, Dock.Top);
        rootPanel.Children.Add(header);

        // Unten: Fortschritt + Buttons
        var bottom = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        statusText = new TextBlock { Foreground = (Brush)(Application.Current.TryFindResource("Muted") ?? Brushes.Gray), TextWrapping = TextWrapping.Wrap };
        progressBar = new ProgressBar { Height = 8, Minimum = 0, Maximum = 100, Value = 0, Margin = new Thickness(0, 4, 0, 6) };
        bottom.Children.Add(statusText);
        bottom.Children.Add(progressBar);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        scanButton = new Button { Content = UiLocalization.GetResource("VstScanDialog_ScanSelectedFolders"), IsDefault = true, MinWidth = 175, Margin = new Thickness(0, 0, 8, 0) };
        scanButton.Click += async (_, _) => await RunScanAsync();
        takeButton = new Button { Content = UiLocalization.GetResource("VstScanDialog_ApplyChecked"), MinWidth = 140, Margin = new Thickness(0, 0, 8, 0), IsEnabled = false };
        takeButton.Click += (_, _) => TakeSelected();
        removeButton = new Button { Content = UiLocalization.GetResource("VstScanDialog_RemoveChecked"), MinWidth = 140, Margin = new Thickness(0, 0, 8, 0), IsEnabled = false };
        removeButton.Click += (_, _) => RemoveSelected();
        var closeButton = new Button { Content = UiLocalization.GetResource("VstScanDialog_Close"), IsCancel = true, MinWidth = 85 };
        closeButton.Click += (_, _) => { CancelScan(); Close(); };
        buttons.Children.Add(scanButton);
        buttons.Children.Add(takeButton);
        buttons.Children.Add(removeButton);
        buttons.Children.Add(closeButton);
        bottom.Children.Add(buttons);
        DockPanel.SetDock(bottom, Dock.Bottom);
        rootPanel.Children.Add(bottom);

        // Mitte: zwei Spalten
        var mainGrid = new Grid();
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(370) });
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        DockPanel.SetDock(mainGrid, Dock.Top);
        rootPanel.Children.Add(mainGrid);

        // Links: Ordnerbaum
        var leftPanel = new DockPanel();
        var leftHeader = new TextBlock { Text = UiLocalization.GetResource("VstScanDialog_Folders"), FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(leftHeader, Dock.Top);
        leftPanel.Children.Add(leftHeader);
        tree = new TreeView
        {
            Background = (Brush)(Application.Current.TryFindResource("Panel") ?? Brushes.Transparent),
            BorderBrush = (Brush)(Application.Current.TryFindResource("Line") ?? Brushes.Gray),
            Foreground = (Brush)(Application.Current.TryFindResource("Text") ?? Brushes.White), // EXPLIZIT WEISS FÜR TREEVIEW
            ItemsSource = roots,
            ItemTemplate = CreateNodeTemplate(),
            ItemContainerStyle = CreateItemContainerStyle()
        };
        leftPanel.Children.Add(tree);
        var leftCell = new Border { Child = leftPanel, Margin = new Thickness(0, 0, 8, 0) };
        Grid.SetColumn(leftCell, 0);
        mainGrid.Children.Add(leftCell);

        // Rechts: Ergebnisse
        var rightPanel = new DockPanel();
        var rightHeaderPanel = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var rightHeader = new TextBlock { Text = UiLocalization.Format("VstScanDialog_Found", PluginNoun), FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
        rightHeaderPanel.Children.Add(rightHeader);
        var selectBtnStack = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var selectAllBtn = new Button { Content = UiLocalization.GetResource("VstScanDialog_All"), MinWidth = 50, Margin = new Thickness(0, 0, 4, 0), FontSize = 11 };
        selectAllBtn.Click += (_, _) => { foreach (var r in resultEntries) r.IsTaken = true; };
        var selectNoneBtn = new Button { Content = UiLocalization.GetResource("VstScanDialog_None"), MinWidth = 50, FontSize = 11 };
        selectNoneBtn.Click += (_, _) => { foreach (var r in resultEntries) r.IsTaken = false; };
        selectBtnStack.Children.Add(selectAllBtn);
        selectBtnStack.Children.Add(selectNoneBtn);
        rightHeaderPanel.Children.Add(selectBtnStack);
        DockPanel.SetDock(rightHeaderPanel, Dock.Top);
        rightPanel.Children.Add(rightHeaderPanel);
        resultList = new ListView
        {
            Background = (Brush)(Application.Current.TryFindResource("Panel") ?? Brushes.Transparent),
            BorderBrush = (Brush)(Application.Current.TryFindResource("Line") ?? Brushes.Gray),
            Foreground = Foreground,
            ItemsSource = resultEntries
        };
        var itemStyle = new Style(typeof(ListViewItem));
        itemStyle.Setters.Add(new Setter(ListViewItem.ForegroundProperty,
            Application.Current.TryFindResource("Text") as Brush ?? Brushes.White));
        resultList.ItemContainerStyle = itemStyle;
        var gv = new GridView();
        var checkCol = new GridViewColumn { Header = "", Width = 32 };
        var checkFactory = new FrameworkElementFactory(typeof(CheckBox));
        checkFactory.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(VstResultEntry.IsTaken)) { Mode = BindingMode.TwoWay });
        checkFactory.SetValue(CheckBox.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        checkCol.CellTemplate = new DataTemplate { VisualTree = checkFactory };
        var nameCol = new GridViewColumn { Header = "Plugin", Width = 260, DisplayMemberBinding = new Binding(nameof(VstResultEntry.DisplayName)) };
        gv.Columns.Add(checkCol);
        gv.Columns.Add(nameCol);
        resultList.View = gv;
        rightPanel.Children.Add(resultList);
        Grid.SetColumn(rightPanel, 1);
        mainGrid.Children.Add(rightPanel);

        Content = rootPanel;

        LoadDriveRoots();
        LoadSavedCatalogEntries();
    }

    private void LoadSavedCatalogEntries()
    {
        showingScanResults = false;
        resultEntries.Clear();
        if (target is ScanTarget.Effects or ScanTarget.Both)
            foreach (var fx in Vst3EffectCatalog.LoadCache())
                resultEntries.Add(new VstResultEntry(fx) { IsTaken = false });
        if (target is ScanTarget.Instruments or ScanTarget.Both)
            foreach (var inst in Vst3InstrumentCatalog.LoadCache())
                resultEntries.Add(new VstResultEntry(inst) { IsTaken = false });

        removeButton.IsEnabled = resultEntries.Count > 0;
        statusText.Text = resultEntries.Count > 0
            ? UiLocalization.Format("VstScanDialog_SavedCount", resultEntries.Count, PluginNoun)
            : UiLocalization.GetResource("VstScanDialog_ExpandDrivesFoldersCheck");
    }

    private DataTemplate CreateNodeTemplate()
    {
        var panel = new FrameworkElementFactory(typeof(StackPanel));
        panel.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);

        var check = new FrameworkElementFactory(typeof(CheckBox));
        check.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(ScanFolderNode.IsChecked)) { Mode = BindingMode.TwoWay });
        check.SetValue(CheckBox.VerticalAlignmentProperty, VerticalAlignment.Center);

        var label = new FrameworkElementFactory(typeof(TextBlock));
        label.SetBinding(TextBlock.TextProperty, new Binding(nameof(ScanFolderNode.Name)));
        label.SetValue(TextBlock.MarginProperty, new Thickness(6, 0, 0, 0));
        label.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);

        panel.AppendChild(check);
        panel.AppendChild(label);

        return new HierarchicalDataTemplate
        {
            ItemsSource = new Binding(nameof(ScanFolderNode.Children)),
            VisualTree = panel
        };
    }

    private Style CreateItemContainerStyle()
    {
        var style = new Style(typeof(TreeViewItem));
        // Der Standard-TreeViewItem-Template erbt sonst schwarzen Text (SystemColors.WindowTextBrushKey).
        style.Setters.Add(new Setter(TreeViewItem.ForegroundProperty,
            (Brush)(Application.Current.TryFindResource("Text") ?? Brushes.White)));
        style.Setters.Add(new EventSetter(TreeViewItem.ExpandedEvent, new RoutedEventHandler(OnItemExpanded)));
        return style;
    }

    private void OnItemExpanded(object sender, RoutedEventArgs e)
    {
        if (sender is TreeViewItem item && item.DataContext is ScanFolderNode node)
            node.EnsureChildrenLoaded();
    }

    private void LoadDriveRoots()
    {
        roots.Clear();
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady).OrderBy(d => d.Name))
        {
            var label = drive.Name;
            if (!string.IsNullOrWhiteSpace(drive.VolumeLabel)) label = $"{drive.VolumeLabel} ({drive.Name.TrimEnd('\\')})";
            roots.Add(new ScanFolderNode(label, drive.RootDirectory.FullName));
        }
    }

    private void CollectChecked(ScanFolderNode node, List<string> acc)
    {
        if (node.IsChecked) { acc.Add(node.FullPath); return; } // angehakter Ordner = inkl. aller Unterordner, keine Doppelung
        foreach (var child in node.Children) CollectChecked(child, acc);
    }

    private List<string> GetSelectedPaths()
    {
        var acc = new List<string>();
        foreach (var root in roots) CollectChecked(root, acc);
        return acc.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private async Task RunScanAsync()
    {
        var selected = GetSelectedPaths();
        if (selected.Count == 0)
        {
            statusText.Text = UiLocalization.GetResource("VstScanDialog_PleaseCheckAtLeast");
            return;
        }
        CancelScan();
        cts = new CancellationTokenSource();
        scanButton.IsEnabled = false;
        takeButton.IsEnabled = false;
        removeButton.IsEnabled = false;
        resultEntries.Clear();
        progressBar.IsIndeterminate = false;
        progressBar.Minimum = 0;
        progressBar.Maximum = 100;
        progressBar.Value = 0;
        statusText.Text = UiLocalization.Format("VstScanDialog_ScanningFolderS", selected.Count, string.Join(", ", selected.Select(s => Truncate(s, 40))));
        var progress = new Progress<Vst3ScanProgress>(p =>
        {
            if (p.Total > 0)
            {
                // Prüfphase: echter Fortschritt 0–100 % über alle gefundenen Dateien
                var pct = (int)Math.Clamp(p.Examined * 100.0 / p.Total, 0, 100);
                progressBar.Value = pct;
                statusText.Text = UiLocalization.Format("VstScanDialog_FilesCheckedFound", p.Phase, p.Examined, p.Total, pct, p.Found, Truncate(p.CurrentPath, 80));
            }
            else
            {
                // Durchsuchphase: examenbasierter Balken + aktueller Ordner
                progressBar.IsIndeterminate = true;
                statusText.Text = UiLocalization.Format("VstScanDialog_CheckedFolderSFound", p.Phase, p.Examined, p.Found, Truncate(p.CurrentPath, 90));
            }
        });
        try
        {
            var found = new List<Vst3PluginDescriptorBase>();
            if (target == ScanTarget.Instruments)
            {
                var instruments = await Task.Run(() => Vst3InstrumentCatalog.Scan(selected, progress, cts.Token), cts.Token);
                found.AddRange(instruments);
            }
            else if (target == ScanTarget.Effects)
            {
                var effects = await Task.Run(() => Vst3EffectCatalog.Scan(selected, progress, cts.Token), cts.Token);
                found.AddRange(effects);
            }
            else // Both
            {
                var effects = await Task.Run(() => Vst3EffectCatalog.Scan(selected, progress, cts.Token), cts.Token);
                found.AddRange(effects);
                var instruments = await Task.Run(() => Vst3InstrumentCatalog.Scan(selected, progress, cts.Token), cts.Token);
                found.AddRange(instruments);
            }

            foreach (var e in found) resultEntries.Add(new VstResultEntry(e) { IsTaken = true });
            // Sichtbares Ende: Balken voll und nicht mehr indeterminate
            progressBar.IsIndeterminate = false;
            progressBar.Value = 100;
            statusText.Text = found.Count == 0
                ? UiLocalization.Format("VstScanDialog_DoneNoFoundFolder", PluginNoun, selected.Count)
                : UiLocalization.Format("VstScanDialog_DoneFoundFolderS", found.Count, selected.Count);
            showingScanResults = true;
            takeButton.IsEnabled = found.Count > 0;
            removeButton.IsEnabled = found.Count > 0;
        }
        catch (OperationCanceledException)
        {
            progressBar.IsIndeterminate = false;
            progressBar.Value = 0;
            statusText.Text = UiLocalization.GetResource("VstScanDialog_ScanCancelled");
        }
        catch (Exception ex)
        {
            progressBar.IsIndeterminate = false;
            progressBar.Value = 0;
            statusText.Text = UiLocalization.Format("VstScanDialog_Error", ex.Message);
        }
        finally
        {
            scanButton.IsEnabled = true;
            cts?.Dispose();
            cts = null;
        }
    }

    private void TakeSelected()
    {
        var taken = resultEntries.Where(e => e.IsTaken).Select(e => e.Descriptor).ToList();
        if (taken.Count == 0)
        {
            statusText.Text = UiLocalization.GetResource("VstScanDialog_PleaseCheckAtLeast_2");
            return;
        }

        var takenEffects = taken.OfType<Vst3EffectDescriptor>().ToList();
        var takenInstruments = taken.OfType<Vst3InstrumentDescriptor>().ToList();

        if (target is ScanTarget.Effects or ScanTarget.Both && takenEffects.Count > 0)
        {
            var merged = Vst3EffectCatalog.LoadCache()
                .Concat(takenEffects)
                .GroupBy(d => d.Path + "|" + d.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderBy(d => d.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ToList();
            Vst3EffectCatalog.SaveCache(merged);
        }

        if (target is ScanTarget.Instruments or ScanTarget.Both && takenInstruments.Count > 0)
        {
            var merged = Vst3InstrumentCatalog.LoadCache()
                .Concat(takenInstruments)
                .GroupBy(d => d.Path + "|" + d.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderBy(d => d.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ToList();
            Vst3InstrumentCatalog.SaveCache(merged);
        }

        Result = taken;
        DialogResult = true;
        Close();
    }

    private void RemoveSelected()
    {
        var toRemove = resultEntries.Where(e => e.IsTaken).ToList();
        if (toRemove.Count == 0)
        {
            statusText.Text = UiLocalization.GetResource("VstScanDialog_PleaseCheckAtLeast_2");
            return;
        }

        var removeEffectKeys = toRemove.Select(e => e.Descriptor).OfType<Vst3EffectDescriptor>()
            .Select(d => d.Path + "|" + d.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var removeInstrumentKeys = toRemove.Select(e => e.Descriptor).OfType<Vst3InstrumentDescriptor>()
            .Select(d => d.Path + "|" + d.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (target is ScanTarget.Effects or ScanTarget.Both && removeEffectKeys.Count > 0)
        {
            var remaining = Vst3EffectCatalog.LoadCache()
                .Where(d => !removeEffectKeys.Contains(d.Path + "|" + d.Name))
                .ToList();
            Vst3EffectCatalog.SaveCache(remaining);
            CatalogChanged = true;
        }

        if (target is ScanTarget.Instruments or ScanTarget.Both && removeInstrumentKeys.Count > 0)
        {
            var remaining = Vst3InstrumentCatalog.LoadCache()
                .Where(d => !removeInstrumentKeys.Contains(d.Path + "|" + d.Name))
                .ToList();
            Vst3InstrumentCatalog.SaveCache(remaining);
            CatalogChanged = true;
        }

        foreach (var entry in toRemove)
            resultEntries.Remove(entry);

        removeButton.IsEnabled = resultEntries.Count > 0;
        takeButton.IsEnabled = showingScanResults && resultEntries.Count > 0;
        statusText.Text = UiLocalization.Format("VstScanDialog_RemovedCount", toRemove.Count, PluginNoun);
    }

    private void CancelScan() => cts?.Cancel();

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}