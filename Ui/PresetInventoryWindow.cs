using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace WellenEditor;

/// <summary>
/// Displays the persisted VST3 Preset Inventory with instrument selection, live progress bar,
/// cancellation, incremental refresh, full re-probe, and JSON export.
/// </summary>
internal sealed class PresetInventoryWindow : Window
{
    private sealed record InstrumentRow(
        string Instrument,
        string Status,
        int Programs,
        string Buckets,
        int Duplicates,
        int Failed,
        string Note);

    private readonly TextBlock summaryText = new() { Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock progressText = new() { Margin = new Thickness(0, 4, 0, 2), Foreground = UiTheme.Brush("Muted"), TextWrapping = TextWrapping.Wrap };
    private readonly ProgressBar progressBar = new() { Height = 16, Minimum = 0, Maximum = 100, Value = 0, Visibility = Visibility.Collapsed };
    private readonly List<(Vst3InstrumentDescriptor Descriptor, CheckBox Check)> instrumentChecks = new();
    private readonly TextBox maxPresetsBox = new() { Text = "24", Width = 54, Margin = new Thickness(6, 0, 12, 0) };
    private readonly DataGrid grid = new()
    {
        AutoGenerateColumns = true,
        IsReadOnly = true,
        HeadersVisibility = DataGridHeadersVisibility.Column,
        GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
        Background = UiTheme.Brush("WaveSurface"),
        Foreground = UiTheme.Brush("Text"),
        BorderBrush = UiTheme.Brush("Line"),
        RowBackground = UiTheme.Brush("WaveSurface"),
        AlternatingRowBackground = UiTheme.Brush("Surface"),
        MinHeight = 260
    };
    private readonly Button refreshBtn;
    private readonly Button reprobeBtn;
    private readonly Button cancelScanBtn;
    private readonly Button exportBtn;
    private readonly Button closeBtn;
    private readonly int sampleRate;
    private CancellationTokenSource? scanCts;
    private PresetInventory currentInventory;

    public PresetInventoryWindow(Window? owner, int sampleRate = 44100)
    {
        Owner = owner;
        this.sampleRate = sampleRate;
        Title = AppDialog.FormatTitle(UiLocalization.T("Preset-Inventar", "Preset Inventory"));
        Width = 960;
        Height = 580;
        MinWidth = 720;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = UiTheme.Brush("Surface");
        Foreground = UiTheme.Brush("Text");
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12;

        currentInventory = PresetInventoryStore.Load();

        var root = new DockPanel { Margin = new Thickness(16) };

        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(header, Dock.Top);
        header.Children.Add(new TextBlock
        {
            Text = UiLocalization.T("VST3-Preset-Inventar", "VST3 Preset Inventory"),
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Foreground = UiTheme.Brush("AccentLight")
        });
        header.Children.Add(summaryText);
        header.Children.Add(progressBar);
        header.Children.Add(progressText);
        root.Children.Add(header);

        var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom);

        var limitRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        limitRow.Children.Add(new TextBlock
        {
            Text = UiLocalization.T("Max. Presets/Instrument (0 = alle):", "Max presets/instrument (0 = all):"),
            VerticalAlignment = VerticalAlignment.Center
        });
        limitRow.Children.Add(maxPresetsBox);
        DockPanel.SetDock(limitRow, Dock.Left);
        footer.Children.Add(limitRow);

        var btnPanel = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        refreshBtn = new Button { Content = UiLocalization.T("Auswahl aktualisieren", "Refresh Selected"), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 0) };
        reprobeBtn = new Button { Content = UiLocalization.T("Auswahl neu proben", "Re-probe Selected"), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 0) };
        cancelScanBtn = new Button { Content = UiLocalization.T("Abbrechen", "Cancel"), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 0), IsEnabled = false };
        exportBtn = new Button { Content = UiLocalization.T("Als JSON exportieren…", "Export JSON…"), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 0) };
        closeBtn = new Button { Content = UiLocalization.T("Schließen", "Close"), Width = 90, Padding = new Thickness(10, 5, 10, 5), IsCancel = true };

        refreshBtn.Click += async (_, _) => await RunScanAsync(forceReprobe: false);
        reprobeBtn.Click += async (_, _) => await RunScanAsync(forceReprobe: true);
        cancelScanBtn.Click += (_, _) =>
        {
            cancelScanBtn.IsEnabled = false;
            progressText.Text = UiLocalization.T("Abbruch angefordert — beende Worker…", "Cancelling — stopping worker…");
            scanCts?.Cancel();
        };
        exportBtn.Click += Export_Click;
        closeBtn.Click += (_, _) => { scanCts?.Cancel(); Close(); };

        btnPanel.Children.Add(refreshBtn);
        btnPanel.Children.Add(reprobeBtn);
        btnPanel.Children.Add(cancelScanBtn);
        btnPanel.Children.Add(exportBtn);
        btnPanel.Children.Add(closeBtn);
        footer.Children.Add(btnPanel);
        root.Children.Add(footer);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var leftPanel = new DockPanel();
        var leftHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(leftHeader, Dock.Top);
        leftHeader.Children.Add(new TextBlock
        {
            Text = UiLocalization.T("Instrumente für Lauf:", "Instruments to scan:"),
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        });
        var selectBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var allBtn = new Button { Content = UiLocalization.T("Alle", "All"), Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 4, 0) };
        var noneBtn = new Button { Content = UiLocalization.T("Keine", "None"), Padding = new Thickness(6, 2, 6, 2) };
        allBtn.Click += (_, _) => { foreach (var (_, cb) in instrumentChecks) cb.IsChecked = true; };
        noneBtn.Click += (_, _) => { foreach (var (_, cb) in instrumentChecks) cb.IsChecked = false; };
        selectBtns.Children.Add(allBtn);
        selectBtns.Children.Add(noneBtn);
        leftHeader.Children.Add(selectBtns);
        leftPanel.Children.Add(leftHeader);

        var listScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = UiTheme.Brush("WaveSurface"),
            BorderBrush = UiTheme.Brush("Line"),
            BorderThickness = new Thickness(1)
        };
        var listStack = new StackPanel { Margin = new Thickness(6) };
        var catalog = Vst3InstrumentCatalog.LoadCache();
        if (catalog.Count == 0)
        {
            listStack.Children.Add(new TextBlock
            {
                Text = UiLocalization.T(
                    "Noch keine VST3-Instrumente gescannt. Bitte zuerst unter Werkzeuge → VST3-Instrumente scannen.",
                    "No VST3 instruments scanned yet. Please scan under Tools first."),
                TextWrapping = TextWrapping.Wrap,
                Foreground = UiTheme.Brush("Muted")
            });
        }
        else
        {
            foreach (var inst in catalog.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
            {
                var cb = new CheckBox
                {
                    Content = inst.Name,
                    IsChecked = false,
                    Margin = new Thickness(0, 2, 0, 2),
                    Foreground = UiTheme.Brush("Text")
                };
                instrumentChecks.Add((inst, cb));
                listStack.Children.Add(cb);
            }
        }
        listScroll.Content = listStack;
        leftPanel.Children.Add(listScroll);
        Grid.SetColumn(leftPanel, 0);
        body.Children.Add(leftPanel);

        Grid.SetColumn(grid, 2);
        body.Children.Add(grid);

        root.Children.Add(body);
        Content = root;

        BindInventory(currentInventory);
    }

    private void BindInventory(PresetInventory inv)
    {
        currentInventory = inv;
        var rows = new List<InstrumentRow>();
        int totalEntries = 0, totalDupes = 0, totalFailed = 0, unsupportedCount = 0;

        foreach (var inst in inv.Instruments)
        {
            if (string.Equals(inst.Status, "unsupported", StringComparison.OrdinalIgnoreCase))
                unsupportedCount++;
            int progCount = inst.Entries.Count;
            int dupes = inst.Entries.Count(e => string.Equals(e.Status, "duplicate-of-first", StringComparison.OrdinalIgnoreCase));
            int failed = inst.Entries.Count(e => string.Equals(e.Status, "failed", StringComparison.OrdinalIgnoreCase)) +
                         (string.Equals(inst.Status, "failed", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
            var buckets = string.Join(", ", inst.Entries
                .Select(e => e.Bucket)
                .Where(b => !string.IsNullOrWhiteSpace(b))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(b => b));

            totalEntries += progCount;
            totalDupes += dupes;
            totalFailed += failed;

            rows.Add(new InstrumentRow(
                inst.InstrumentName,
                inst.Status,
                progCount,
                string.IsNullOrWhiteSpace(buckets) ? "—" : buckets,
                dupes,
                failed,
                inst.ErrorMessage ?? (inst.PresetFileOnly ? "Preset-file only" : "")));
        }

        grid.ItemsSource = rows;
        summaryText.Text = UiLocalization.T(
            $"Instrumente: {inv.Instruments.Count} · Einträge: {totalEntries} · Duplikate: {totalDupes} · Unsupported: {unsupportedCount} · Fehler: {totalFailed} · Stand: {inv.GeneratedUtc:yyyy-MM-dd HH:mm} UTC",
            $"Instruments: {inv.Instruments.Count} · Entries: {totalEntries} · Duplicates: {totalDupes} · Unsupported: {unsupportedCount} · Failed: {totalFailed} · Updated: {inv.GeneratedUtc:yyyy-MM-dd HH:mm} UTC");
    }

    private async Task RunScanAsync(bool forceReprobe)
    {
        var selected = instrumentChecks.Where(x => x.Check.IsChecked == true).Select(x => x.Descriptor).ToList();
        if (selected.Count == 0)
        {
            AppDialog.ShowInfo(
                this,
                UiLocalization.T(
                    "Bitte links mindestens ein VST3-Instrument auswählen (oder „Alle“ klicken).",
                    "Please select at least one VST3 instrument on the left (or click 'All')."),
                Title);
            return;
        }

        int maxPresets = int.TryParse(maxPresetsBox.Text.Trim(), out var mp) && mp >= 0 ? mp : 24;
        scanCts?.Cancel();
        scanCts = new CancellationTokenSource();
        refreshBtn.IsEnabled = false;
        reprobeBtn.IsEnabled = false;
        cancelScanBtn.IsEnabled = true;
        progressBar.Visibility = Visibility.Visible;
        progressBar.Minimum = 0;
        progressBar.Maximum = selected.Count;
        progressBar.Value = 0;

        string activeInstrumentName = string.Empty;
        try
        {
            var progress = new Progress<(int Completed, int Total, string InstrumentName)>(p =>
            {
                activeInstrumentName = p.InstrumentName;
                progressBar.Maximum = Math.Max(1, p.Total);
                progressBar.Value = Math.Clamp(p.Completed, 0, p.Total);
                progressText.Text = UiLocalization.T(
                    $"Instrument {p.Completed + 1}/{p.Total}: {p.InstrumentName} — lade Plugin…",
                    $"Instrument {p.Completed + 1}/{p.Total}: {p.InstrumentName} — loading plugin…");
            });

            var inv = await PresetInventoryScanner.ScanAsync(
                catalog: selected,
                forceReprobe: forceReprobe,
                sampleRate: sampleRate,
                progress: progress,
                cancellationToken: scanCts.Token,
                maxProgramsPerInstrument: maxPresets,
                onPresetProgress: (cur, tot, name) =>
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        if (scanCts?.IsCancellationRequested == true) return;
                        progressBar.Maximum = Math.Max(1, tot);
                        progressBar.Value = Math.Clamp(cur, 0, tot);
                        progressText.Text = UiLocalization.T(
                            $"{activeInstrumentName}: Preset {cur}/{tot} — {name}",
                            $"{activeInstrumentName}: preset {cur}/{tot} — {name}");
                    });
                },
                onInstrumentCompleted: partial =>
                {
                    Dispatcher.BeginInvoke(() => BindInventory(partial));
                });

            BindInventory(inv);
            progressBar.Value = progressBar.Maximum;
            progressText.Text = UiLocalization.T("Inventar-Lauf abgeschlossen.", "Inventory scan finished.");
        }
        catch (OperationCanceledException)
        {
            BindInventory(PresetInventoryStore.Load());
            progressText.Text = UiLocalization.T("Inventar-Lauf abgebrochen (bisherige Ergebnisse gespeichert).", "Inventory scan cancelled (completed results saved).");
        }
        catch (Exception ex)
        {
            progressText.Text = ex.Message;
            AppDialog.ShowWarning(this, ex.Message, Title);
        }
        finally
        {
            refreshBtn.IsEnabled = true;
            reprobeBtn.IsEnabled = true;
            cancelScanBtn.IsEnabled = false;
        }
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = UiLocalization.T("Preset-Inventar als JSON exportieren", "Export Preset Inventory as JSON"),
            Filter = "JSON (*.json)|*.json",
            FileName = "preset_inventory.json"
        };
        if (dlg.ShowDialog(this) != true) return;
        PresetInventoryStore.Save(currentInventory, dlg.FileName);
        progressText.Text = UiLocalization.T($"Exportiert: {dlg.FileName}", $"Exported: {dlg.FileName}");
    }
}
