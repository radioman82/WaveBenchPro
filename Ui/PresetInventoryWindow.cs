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
/// Displays the persisted VST3 Preset Inventory with counts, incremental refresh, full re-probe, and JSON export.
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

    private readonly TextBlock summaryText = new() { Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap };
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
        Width = 820;
        Height = 520;
        MinWidth = 640;
        MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = UiTheme.Brush("Surface");
        Foreground = UiTheme.Brush("Text");
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12;

        currentInventory = PresetInventoryStore.Load();

        var root = new DockPanel { Margin = new Thickness(16) };

        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(header, Dock.Top);
        header.Children.Add(new TextBlock
        {
            Text = UiLocalization.T("VST3-Preset-Inventar", "VST3 Preset Inventory"),
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Foreground = UiTheme.Brush("AccentLight")
        });
        header.Children.Add(summaryText);
        root.Children.Add(header);

        var footer = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom);

        refreshBtn = new Button { Content = UiLocalization.T("Aktualisieren", "Refresh"), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 0) };
        reprobeBtn = new Button { Content = UiLocalization.T("Alles neu proben", "Re-probe All"), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 0) };
        exportBtn = new Button { Content = UiLocalization.T("Als JSON exportieren…", "Export JSON…"), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 0) };
        closeBtn = new Button { Content = UiLocalization.T("Schließen", "Close"), Width = 95, Padding = new Thickness(10, 5, 10, 5), IsCancel = true };

        refreshBtn.Click += async (_, _) => await RunScanAsync(forceReprobe: false);
        reprobeBtn.Click += async (_, _) => await RunScanAsync(forceReprobe: true);
        exportBtn.Click += Export_Click;
        closeBtn.Click += (_, _) => { scanCts?.Cancel(); Close(); };

        footer.Children.Add(refreshBtn);
        footer.Children.Add(reprobeBtn);
        footer.Children.Add(exportBtn);
        footer.Children.Add(closeBtn);
        root.Children.Add(footer);

        root.Children.Add(grid);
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
        scanCts?.Cancel();
        scanCts = new CancellationTokenSource();
        refreshBtn.IsEnabled = false;
        reprobeBtn.IsEnabled = false;
        try
        {
            var progress = new Progress<(int Completed, int Total, string InstrumentName)>(p =>
            {
                summaryText.Text = UiLocalization.T(
                    $"Probe läuft ({p.Completed}/{p.Total}): {p.InstrumentName}…",
                    $"Probing ({p.Completed}/{p.Total}): {p.InstrumentName}…");
            });
            var inv = await PresetInventoryScanner.ScanAsync(
                forceReprobe: forceReprobe,
                sampleRate: sampleRate,
                progress: progress,
                cancellationToken: scanCts.Token);
            BindInventory(inv);
        }
        catch (OperationCanceledException)
        {
            BindInventory(currentInventory);
        }
        catch (Exception ex)
        {
            AppDialog.ShowWarning(this, ex.Message, Title);
        }
        finally
        {
            refreshBtn.IsEnabled = true;
            reprobeBtn.IsEnabled = true;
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
        summaryText.Text = UiLocalization.T($"Exportiert: {dlg.FileName}", $"Exported: {dlg.FileName}");
    }
}
