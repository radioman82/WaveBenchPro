using Microsoft.Win32;
using NAudio.CoreAudioApi;
using NAudio.Midi;
using NAudio.Vst3;
using NAudio.Wave;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace WellenEditor;

public partial class MainWindow
{
    private void AudioAnalysis_Click(object sender, RoutedEventArgs e)
    {
        AudioAnalysisResult result;
        string title;
        try
        {
            if (MultitrackPanel.Visibility == Visibility.Visible)
            {
                var mix = multitrack.RenderMixdown();
                result = AudioAnalysis.Analyze(mix, 2, multitrack.SampleRate);
                title = $"Audioanalyse – {multitrack.Name} (Mixdown)";
            }
            else if (document is not null)
            {
                var sel = Waveform.GetSelection();
                if (sel is { Length: > 0 } s)
                {
                    var ex = document.Extract(s);
                    result = AudioAnalysis.Analyze(ex.Samples, ex.Channels, ex.SampleRate);
                    title = $"Audioanalyse – {document.DisplayName} (Auswahl)";
                }
                else
                {
                    result = AudioAnalysis.Analyze(document);
                    title = $"Audioanalyse – {document.DisplayName}";
                }
            }
            else
            {
                AppDialog.ShowInfo(this, UiLocalization.T("Bitte zuerst eine Audiodatei oder ein Projekt öffnen.", "Please open an audio file or project first."), UiLocalization.T("Audioanalyse", "Audio Analysis"));
                return;
            }
        }
        catch (Exception ex)
        {
            AppDialog.ShowError(this, UiLocalization.T($"Audioanalyse fehlgeschlagen: {ex.Message}", $"Audio analysis failed: {ex.Message}"), UiLocalization.T("Audioanalyse", "Audio Analysis"));
            return;
        }

        var report =
            $"Samplerate / Kanäle:   {result.SampleRate} Hz · {ChannelText(result.Channels)} · {result.DurationSeconds:0.###} s\n" +
            $"Peak / True Peak:      {result.PeakDbfs:0.00} dBFS · {result.TruePeakDbtp:0.00} dBTP\n" +
            $"RMS / Int. Loudness:   {result.RmsDbfs:0.00} dBFS · {result.LufsIntegrated:0.00} LUFS\n" +
            $"Crest-Faktor / Clip:   {result.CrestFactorDb:0.00} dB · {result.ClippingSamples} geclippte Samples\n" +
            $"DC-Offset:             {result.DcOffset:0.000000}\n" +
            (result.StereoCorrelation.HasValue
                ? $"Stereo (Bal/M-S/Korr): {result.StereoBalance:0.000} · {result.MidSideRatio:0.000} · {result.StereoCorrelation:0.000}\n"
                : "") +
            $"Spektrum (L / M / H):  {result.LowEnergyRatio:P1} / {result.MidEnergyRatio:P1} / {result.HighEnergyRatio:P1} · Centroid {result.SpectralCentroidHz:0} Hz\n" +
            $"Tempo / Tonart:        {(result.EstimatedBpm.HasValue ? $"{result.EstimatedBpm:0.0} BPM ({result.BpmConfidence:P0})" : "—")} · {result.EstimatedKey ?? "—"} ({result.KeyConfidence:P0})";

        var win = new Window
        {
            Title = title,
            Width = 540,
            Height = 295,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text")
        };
        var panel = new DockPanel { Margin = new Thickness(14) };
        var ok = new Button { Content = "Schließen", Width = 95, HorizontalAlignment = HorizontalAlignment.Right, IsDefault = true, IsCancel = true, Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(ok, Dock.Bottom);
        panel.Children.Add(ok);
        panel.Children.Add(new TextBox
        {
            Text = report,
            IsReadOnly = true,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            Background = new SolidColorBrush(Color.FromRgb(14, 20, 24)),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(1),
            TextWrapping = TextWrapping.NoWrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        win.Content = panel;
        win.ShowDialog();
    }

    private void AutoDetectSamples_Click(object sender, RoutedEventArgs e)
    {
        if (document is null || document.FrameCount == 0)
        {
            AppDialog.ShowInfo(this, UiLocalization.T("Bitte zuerst eine Audiodatei in der Wellenform-Ansicht öffnen.", "Please open an audio file in EditView first."), UiLocalization.T("Sample-Erkennung", "Sample Detection"));
            return;
        }
        if (MultitrackPanel.Visibility == Visibility.Visible)
            EditView_Click(this, new RoutedEventArgs());

        var manualHint = MultitrackProject.ReadSampleTempo(document);
        var analysis = LoopAnalyzer.Analyze(document.Samples, document.Channels, document.SampleRate, manualBpm: manualHint);
        var detectedBpm = analysis.Bpm ?? manualHint ?? 120.0;
        var detectedDownbeatMs = analysis.DownbeatFrame * 1000.0 / document.SampleRate;
        var win = new Window
        {
            Title = UiLocalization.T("Samples automatisch erkennen (1 / 2 / 4 / 8 / 16 Takte)", "Auto-Detect Samples (1 / 2 / 4 / 8 / 16 Bars)"),
            Width = 430,
            Height = 330,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text")
        };
        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(new TextBlock
        {
            Text = UiLocalization.T(
                $"Kategorie: {analysis.Category} · Validierung: {analysis.ValidationStatus}\nTempo-Conf: {analysis.TempoConfidence:P0} · Phase-Conf: {analysis.PhaseConfidence:P0}",
                $"Category: {analysis.Category} · Validation: {analysis.ValidationStatus}\nTempo Conf: {analysis.TempoConfidence:P0} · Phase Conf: {analysis.PhaseConfidence:P0}"),
            Foreground = new SolidColorBrush(Color.FromRgb(165, 214, 167)),
            Margin = new Thickness(0, 0, 0, 8)
        });

        panel.Children.Add(new TextBlock { Text = UiLocalization.T("Taktlänge pro Loop:", "Bar length per loop:"), Margin = new Thickness(0, 0, 0, 4) });
        var barsBox = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
        barsBox.Items.Add(UiLocalization.T("1 Takt", "1 Bar"));
        barsBox.Items.Add(UiLocalization.T("2 Takte", "2 Bars"));
        barsBox.Items.Add(UiLocalization.T("4 Takte", "4 Bars"));
        barsBox.Items.Add(UiLocalization.T("8 Takte", "8 Bars"));
        barsBox.Items.Add(UiLocalization.T("16 Takte", "16 Bars"));
        barsBox.SelectedIndex = 2;
        panel.Children.Add(barsBox);

        panel.Children.Add(new TextBlock { Text = UiLocalization.T($"Tempo (BPM, erkannt: {detectedBpm:0.00}):", $"Tempo (BPM, detected: {detectedBpm:0.00}):"), Margin = new Thickness(0, 0, 0, 4) });
        var bpmBox = new TextBox { Text = detectedBpm.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), Margin = new Thickness(0, 0, 0, 8) };
        panel.Children.Add(bpmBox);

        panel.Children.Add(new TextBlock { Text = UiLocalization.T($"Downbeat-Offset (ms, erkannt: {detectedDownbeatMs:0.0}):", $"Downbeat offset (ms, detected: {detectedDownbeatMs:0.0}):"), Margin = new Thickness(0, 0, 0, 4) });
        var downbeatBox = new TextBox { Text = detectedDownbeatMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), Margin = new Thickness(0, 0, 0, 8) };
        panel.Children.Add(downbeatBox);

        var exportCb = new CheckBox { Content = UiLocalization.T("Erkannte Loops zusätzlich als WAV-Dateien exportieren", "Also export detected loops as WAV files"), Foreground = Brushes.White, Margin = new Thickness(0, 2, 0, 12) };
        panel.Children.Add(exportCb);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = UiLocalization.T("Erkennen & Markieren", "Detect & Mark"), Width = 145, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = UiLocalization.T("Abbrechen", "Cancel"), Width = 85, IsCancel = true };
        ok.Click += (_, _) => { win.DialogResult = true; win.Close(); };
        btns.Children.Add(ok); btns.Children.Add(cancel);
        panel.Children.Add(btns);
        win.Content = panel;
        if (win.ShowDialog() != true) return;

        var bars = barsBox.SelectedIndex switch { 0 => 1, 1 => 2, 2 => 4, 3 => 8, _ => 16 };
        var bpm = double.TryParse(bpmBox.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsedBpm) && parsedBpm is >= 20 and <= 300
            ? parsedBpm
            : detectedBpm;
        long? manualDownbeatFrame = double.TryParse(downbeatBox.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsedDbMs) && parsedDbMs >= 0
            ? Math.Clamp((long)Math.Round(parsedDbMs * document.SampleRate / 1000.0), 0, Math.Max(0, document.FrameCount - 1))
            : null;

        IReadOnlyList<LoopExtractionResult> extractions;
        try
        {
            extractions = LoopAnalyzer.ExtractAndValidateAllLoops(
                document.Samples, document.Channels, document.SampleRate, bars,
                manualBpm: bpm, manualDownbeatFrame: manualDownbeatFrame);
        }
        catch (Exception ex)
        {
            AppDialog.ShowWarning(this, UiLocalization.T($"Loop-Extraktion fehlgeschlagen: {ex.Message}", $"Loop extraction failed: {ex.Message}"), UiLocalization.T("Sample-Erkennung", "Sample Detection"));
            return;
        }

        document.Markers.Clear();
        for (var i = 0; i < extractions.Count; i++)
        {
            var ext = extractions[i];
            var barNum = i * bars + 1;
            document.Markers.Add(new ProjectMarker(Guid.NewGuid(), $"L{i + 1} (T{barNum})", ext.DownbeatFrame));
        }
        var lastEndFrame = Math.Min(document.FrameCount, extractions[^1].DownbeatFrame + extractions[^1].ExpectedFrames);
        document.Markers.Add(new ProjectMarker(Guid.NewGuid(), UiLocalization.T("Ende", "End"), lastEndFrame));
        Waveform.SetMarkers(document.Markers);
        Waveform.SetSelection((int)extractions[0].DownbeatFrame, (int)Math.Min(document.FrameCount, extractions[0].DownbeatFrame + extractions[0].ExpectedFrames));

        var validatedCount = extractions.Count(x => x.Validation.Status == LoopValidationStatus.Validated);
        if (validatedCount < extractions.Count)
        {
            var firstIssue = extractions.FirstOrDefault(x => x.Validation.Status != LoopValidationStatus.Validated)?.Validation.Issues.FirstOrDefault() ?? UiLocalization.T("Siehe Validierungsstatus", "See validation status");
            AppDialog.ShowWarning(this,
                UiLocalization.T($"{validatedCount} von {extractions.Count} Loops validiert.\nHinweis: {firstIssue}", $"{validatedCount} of {extractions.Count} loops validated.\nNote: {firstIssue}"),
                UiLocalization.T("Loop-Validierung", "Loop Validation"));
        }

        if (exportCb.IsChecked == true)
        {
            var preferredDir = !string.IsNullOrWhiteSpace(appSettings.WavesDirectory) ? appSettings.WavesDirectory : appSettings.SamplesDirectory;
            var targetDir = ResolveOrPromptFolder(preferredDir, UiLocalization.T("Zielordner für geschnittene Loops wählen", "Choose destination folder for sliced loops"));
            if (!string.IsNullOrWhiteSpace(targetDir))
            {
                var baseName = Path.GetFileNameWithoutExtension(document.DisplayName);
                for (var i = 0; i < extractions.Count; i++)
                {
                    var ext = extractions[i];
                    using var sliceDoc = AudioDocument.FromSamples(ext.StereoSamples, ext.Channels, ext.SampleRate);
                    var outPath = Path.Combine(targetDir, $"{baseName}_{bpm:0.##}bpm_{bars}Takte_L{i + 1:00}_{ext.Validation.Status}.wav");
                    sliceDoc.SaveAsWave(outPath, 24);
                }
            }
        }
        HintText.Content = UiLocalization.T(
            $"{extractions.Count} Loop-Abschnitt(e) ({bars} Takte @ {bpm:0.##} BPM · {validatedCount} Validated) markiert (F2 = nächster Marker).",
            $"{extractions.Count} loop section(s) ({bars} bars @ {bpm:0.##} BPM · {validatedCount} validated) marked (F2 = next marker).");
    }

    private void ProjectMetadata_Click(object sender, RoutedEventArgs e)
    {
        var win = new Window
        {
            Title = UiLocalization.T("Projekt-Metadaten", "Project Metadata"),
            Width = 420,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text"),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13
        };
        var grid = new Grid { Margin = new Thickness(14) };
        for (var i = 0; i < 8; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(105) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());

        TextBox AddField(int r, string label, string val)
        {
            var tb = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 8, 4) };
            var box = new TextBox { Text = val, Margin = new Thickness(0, 4, 0, 4) };
            Grid.SetRow(tb, r); Grid.SetColumn(tb, 0);
            Grid.SetRow(box, r); Grid.SetColumn(box, 1);
            grid.Children.Add(tb); grid.Children.Add(box);
            return box;
        }

        var md = multitrack.Metadata;
        var titleBox = AddField(0, UiLocalization.T("Titel:", "Title:"), md.Title);
        var artistBox = AddField(1, UiLocalization.T("Künstler:", "Artist:"), md.Artist);
        var albumBox = AddField(2, "Album:", md.Album);
        var genreBox = AddField(3, "Genre:", md.Genre);
        var commentBox = AddField(4, UiLocalization.T("Kommentar:", "Comment:"), md.Comment);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var ok = new Button { Content = UiLocalization.T("Speichern", "Save"), Width = 90, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = UiLocalization.T("Abbrechen", "Cancel"), Width = 90, IsCancel = true };
        ok.Click += (_, _) => { win.DialogResult = true; win.Close(); };
        btns.Children.Add(ok); btns.Children.Add(cancel);
        Grid.SetRow(btns, 5); Grid.SetColumnSpan(btns, 2);
        grid.Children.Add(btns);
        win.Content = grid;
        if (win.ShowDialog() != true) return;

        multitrack.Metadata = new ProjectMetadata(
            titleBox.Text.Trim(), artistBox.Text.Trim(), albumBox.Text.Trim(),
            genreBox.Text.Trim(), commentBox.Text.Trim());
        multitrackDirty = true;
        HintText.Content = "Projekt-Metadaten aktualisiert.";
    }

    private async void BatchConvert_Click(object sender, RoutedEventArgs e)
    {
        var openDlg = new OpenFileDialog
        {
            Title = UiLocalization.T("Audiodateien für Stapelkonvertierung wählen", "Select Audio Files for Batch Conversion"),
            Multiselect = true,
            Filter = UiLocalization.T("Audiodateien|*.wav;*.flac;*.ogg;*.opus;*.mp3|Alle Dateien|*.*", "Audio files|*.wav;*.flac;*.ogg;*.opus;*.mp3|All files|*.*")
        };
        if (openDlg.ShowDialog(this) != true || openDlg.FileNames.Length == 0) return;

        var targetDir = ResolveOrPromptFolder(appSettings.WavesDirectory, UiLocalization.T("Zielordner für konvertierte Dateien wählen", "Choose destination folder for converted files"));
        if (string.IsNullOrWhiteSpace(targetDir)) return;

        var cfgWin = new Window
        {
            Title = UiLocalization.T($"Stapelkonvertierung ({openDlg.FileNames.Length} Dateien)", $"Batch Conversion ({openDlg.FileNames.Length} files)"),
            Width = 380,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text"),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13
        };
        var panel = new StackPanel { Margin = new Thickness(14) };
        panel.Children.Add(new TextBlock { Text = UiLocalization.T("Zielformat:", "Target format:"), Margin = new Thickness(0, 0, 0, 4) });
        var fmtBox = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
        fmtBox.Items.Add(".wav");
#if !BETA_PROFILE || COMPRESSED_AUDIO
        fmtBox.Items.Add(".flac");
        fmtBox.Items.Add(".ogg");
        fmtBox.Items.Add(".opus");
        fmtBox.Items.Add(".mp3");
#endif
        fmtBox.SelectedIndex = 0;
        panel.Children.Add(fmtBox);

        panel.Children.Add(new TextBlock { Text = UiLocalization.T("Samplerate:", "Sample rate:"), Margin = new Thickness(0, 0, 0, 4) });
        var srBox = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
        srBox.Items.Add(UiLocalization.T("Original beibehalten", "Keep original"));
        srBox.Items.Add("44100");
        srBox.Items.Add("48000");
        srBox.SelectedIndex = 0;
        panel.Children.Add(srBox);

        var normCb = new CheckBox { Content = UiLocalization.T("Normalisieren (0.98 Peak)", "Normalize (0.98 peak)"), Foreground = UiTheme.Brush("Text"), Margin = new Thickness(0, 2, 0, 4) };
        var dcCb = new CheckBox { Content = UiLocalization.T("DC-Offset entfernen", "Remove DC offset"), Foreground = UiTheme.Brush("Text"), Margin = new Thickness(0, 2, 0, 10) };
        panel.Children.Add(normCb);
        panel.Children.Add(dcCb);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var startBtn = new Button { Content = UiLocalization.T("Konvertieren", "Convert"), Width = 100, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancelBtn = new Button { Content = UiLocalization.T("Abbrechen", "Cancel"), Width = 90, IsCancel = true };
        startBtn.Click += (_, _) => { cfgWin.DialogResult = true; cfgWin.Close(); };
        btns.Children.Add(startBtn); btns.Children.Add(cancelBtn);
        panel.Children.Add(btns);
        cfgWin.Content = panel;
        if (cfgWin.ShowDialog() != true) return;

        int? targetSr = srBox.SelectedItem is string s && int.TryParse(s, out var parsedSr) ? parsedSr : null;
        var opts = new BatchConvertOptions(targetDir, fmtBox.SelectedItem?.ToString() ?? ".wav", targetSr, 32, normCb.IsChecked == true, dcCb.IsChecked == true);
        HintText.Content = "Stapelkonvertierung läuft...";
        var res = await BatchAudioConverter.ConvertFilesAsync(openDlg.FileNames, opts,
            new Progress<(int Done, int Total, string File)>(p => HintText.Content = $"Konvertiere ({p.Done}/{p.Total}): {p.File}"));
        HintText.Content = $"Stapelkonvertierung abgeschlossen: {res.Succeeded} ok, {res.Failed} Fehler.";
        if (res.Errors.Count > 0)
            AppDialog.ShowWarning(this, string.Join("\n", res.Errors.Take(10)), UiLocalization.T("Stapelkonvertierung – Hinweise", "Batch Conversion – Notes"));
    }

    private void PresetInventory_Click(object sender, RoutedEventArgs e)
    {
        var win = new PresetInventoryWindow(this, multitrack.SampleRate);
        win.ShowDialog();
    }

    private async void SampleFactory_Click(object sender, RoutedEventArgs e)
    {
        try { await RunSampleFactoryAsync(); }
        catch (OperationCanceledException) { HintText.Content = "Bibliotheksübernahme abgebrochen; lokale Ergebnisse bleiben erhalten."; }
        catch (Exception ex) { HintText.Content = "Sample Factory / Bibliotheksübernahme fehlgeschlagen.";
            AppDialog.ShowWarning(this, ex.Message, "Sample Factory"); }
    }

    private async Task RunSampleFactoryAsync()
    {
        var instruments = Vst3InstrumentCatalog.LoadCache();
        if (instruments.Count == 0)
        {
            AppDialog.ShowInfo(this, UiLocalization.T("Keine VST3-Instrumente im Katalog gefunden. Bitte zuerst unter Werkzeuge → VST3-Instrumente neu scannen.", "No VST3 instruments found in catalog. Please scan VST3 instruments under Tools first."), "Sample Factory");
            return;
        }
        var defaultDir = !string.IsNullOrWhiteSpace(appSettings.SamplesDirectory)
            ? appSettings.SamplesDirectory
            : !string.IsNullOrWhiteSpace(appSettings.WavesDirectory)
                ? appSettings.WavesDirectory
                : appSettings.SampleLibrary?.LocalPath ?? "";

        var win = new Window
        {
            Title = UiLocalization.T("Sample Factory (Batch-Generator)", "Sample Factory (Batch Generator)"),
            Width = 540,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text")
        };
        var panel = new StackPanel { Margin = new Thickness(14) };

        var useInventoryCheck = new CheckBox
        {
            Content = UiLocalization.T("Aus Preset-Inventar filtern (statt Einzel-Preset)", "Filter from Preset Inventory (instead of single preset)"),
            Margin = new Thickness(0, 0, 0, 8),
            Foreground = UiTheme.Brush("Text")
        };
        var inventory = PresetInventoryStore.Load();
        useInventoryCheck.IsChecked = inventory.Instruments.Any(i => i.Entries.Count > 0);
        panel.Children.Add(useInventoryCheck);

        panel.Children.Add(new TextBlock { Text = UiLocalization.T("VST3-Instrument:", "VST3 Instrument:"), Margin = new Thickness(0, 0, 0, 4) });
        var instBox = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
        instBox.Items.Add(UiLocalization.T("Alle inventarisierten Instrumente", "All inventoried instruments"));
        foreach (var inst in instruments) instBox.Items.Add(inst.Name);
        instBox.SelectedIndex = useInventoryCheck.IsChecked == true ? 0 : (instruments.Count > 0 ? 1 : 0);
        panel.Children.Add(instBox);

        var singlePresetPanel = new StackPanel();
        singlePresetPanel.Children.Add(new TextBlock { Text = UiLocalization.T("Programm / Preset:", "Program / Preset:"), Margin = new Thickness(0, 0, 0, 4) });
        var presetBox = new ComboBox { Margin = new Thickness(0, 0, 0, 4) };
        var presetInfo = new TextBlock
        {
            Foreground = UiTheme.Brush("Muted"),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 11,
            Margin = new Thickness(0, 0, 0, 8),
            Visibility = Visibility.Collapsed
        };
        singlePresetPanel.Children.Add(presetBox);
        singlePresetPanel.Children.Add(presetInfo);
        panel.Children.Add(singlePresetPanel);

        var bucketPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        bucketPanel.Children.Add(new TextBlock { Text = UiLocalization.T("Eimer (Rollen):", "Buckets (Roles):"), Margin = new Thickness(0, 0, 0, 4) });
        var bucketChecksPanel = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        var bucketChecks = new Dictionary<string, CheckBox>(StringComparer.OrdinalIgnoreCase);
        foreach (var bName in SampleBuckets.AllBuckets)
        {
            var cb = new CheckBox { Content = bName, IsChecked = true, Margin = new Thickness(0, 0, 12, 4), Foreground = UiTheme.Brush("Text") };
            bucketChecks[bName] = cb;
            bucketChecksPanel.Children.Add(cb);
        }
        bucketPanel.Children.Add(bucketChecksPanel);

        var rowLimits = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        rowLimits.Children.Add(new TextBlock { Text = UiLocalization.T("Max./Eimer:", "Max/Bucket:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        var maxPerBucketBox = new TextBox { Text = "20", Width = 50, Margin = new Thickness(0, 0, 14, 0) };
        rowLimits.Children.Add(maxPerBucketBox);
        rowLimits.Children.Add(new TextBlock { Text = UiLocalization.T("Tonart:", "Key:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        var keyBox = new ComboBox { Width = 70, Margin = new Thickness(0, 0, 14, 0) };
        foreach (var k in new[] { "C", "Am", "F", "G", "Dm", "Em" }) keyBox.Items.Add(k);
        keyBox.SelectedIndex = 0;
        rowLimits.Children.Add(keyBox);
        rowLimits.Children.Add(new TextBlock { Text = UiLocalization.T("Takte:", "Bars:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        var barsBox = new ComboBox { Width = 55 };
        barsBox.Items.Add("1"); barsBox.Items.Add("2");
        barsBox.SelectedIndex = 1;
        rowLimits.Children.Add(barsBox);
        bucketPanel.Children.Add(rowLimits);
        panel.Children.Add(bucketPanel);

        var presetChoices = new List<(string Label, int? ProgramIndex, string? ProgramName, string? PresetPath)>();
        void RefreshPresetChoices()
        {
            presetChoices.Clear();
            presetBox.Items.Clear();
            presetChoices.Add((UiLocalization.T("Aktuelles Preset", "Current Preset"), null, null, null));

            var idx = instBox.SelectedIndex - 1;
            if (idx >= 0 && idx < instruments.Count)
            {
                var query = VstProgramQuery.List(instruments[idx], multitrack.SampleRate);
                foreach (var p in query.Programs)
                    presetChoices.Add(($"[{p.GlobalIndex}] {p.Name}", p.GlobalIndex, p.Name, null));
                foreach (var f in query.DiscoveredPresets)
                    presetChoices.Add(($".vstpreset: {f.Category}/{f.Name}", null, f.Name, f.Path));

                if (!string.IsNullOrWhiteSpace(query.InfoMessage))
                {
                    presetInfo.Text = query.InfoMessage;
                    presetInfo.Visibility = Visibility.Visible;
                }
                else
                {
                    presetInfo.Text = string.Empty;
                    presetInfo.Visibility = Visibility.Collapsed;
                }
            }

            foreach (var item in presetChoices) presetBox.Items.Add(item.Label);
            presetBox.SelectedIndex = 0;
        }

        panel.Children.Add(new TextBlock { Text = "BPM:", Margin = new Thickness(0, 0, 0, 4) });
        var bpmBox = new TextBox { Text = multitrack.Bpm.ToString("0", System.Globalization.CultureInfo.InvariantCulture), Margin = new Thickness(0, 0, 0, 8) };
        panel.Children.Add(bpmBox);

        panel.Children.Add(new TextBlock { Text = UiLocalization.T("Zielordner:", "Output Folder:"), Margin = new Thickness(0, 0, 0, 4) });
        var dirRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var dirBrowse = new Button { Content = UiLocalization.T("Ordner wählen…", "Choose Folder…"), MinWidth = 110, Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(dirBrowse, Dock.Right);
        dirRow.Children.Add(dirBrowse);
        var dirBox = new TextBox { Text = defaultDir };
        dirRow.Children.Add(dirBox);
        dirBrowse.Click += (_, _) =>
        {
            var dlg = new OpenFolderDialog { Title = UiLocalization.T("Zielordner für Sample Factory wählen", "Choose destination folder for Sample Factory") };
            if (Directory.Exists(dirBox.Text.Trim())) dlg.InitialDirectory = dirBox.Text.Trim();
            if (dlg.ShowDialog(win) == true) dirBox.Text = dlg.FolderName;
        };
        panel.Children.Add(dirRow);

        var libraryBox = new CheckBox { Content = UiLocalization.T("Ergebnisse in konfigurierte Samplebibliothek übernehmen", "Add results to configured Sample Library"),
            IsEnabled = appSettings.SampleLibrary?.Enabled == true, Margin = new Thickness(0, 0, 0, 8), Foreground = UiTheme.Brush("Text") };
        panel.Children.Add(libraryBox);

        var previewText = new TextBlock { Foreground = UiTheme.Brush("AccentLight"), Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(previewText);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = UiLocalization.T("Generieren", "Generate"), Width = 95, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = UiLocalization.T("Abbrechen", "Cancel"), Width = 85, IsCancel = true };

        IReadOnlyList<SampleFactoryJob> BuildCurrentJobs()
        {
            var bpmVal = double.TryParse(bpmBox.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsedBpm) ? Math.Clamp(parsedBpm, 30, 300) : 120;
            if (useInventoryCheck.IsChecked == true)
            {
                var selectedBuckets = bucketChecks.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToArray();
                if (selectedBuckets.Length == 0) return Array.Empty<SampleFactoryJob>();
                var instFilter = instBox.SelectedIndex > 0 && instBox.SelectedIndex - 1 < instruments.Count
                    ? new[] { instruments[instBox.SelectedIndex - 1].Name }
                    : null;
                int maxBucket = int.TryParse(maxPerBucketBox.Text, out var m) && m > 0 ? m : 20;
                int barsVal = barsBox.SelectedItem?.ToString() == "1" ? 1 : 2;
                var keyVal = keyBox.SelectedItem?.ToString() ?? "C";
                return SampleFactory.BuildJobs(inventory, new SampleFactoryBatchRequest(selectedBuckets, instFilter, keyVal, bpmVal, maxBucket, barsVal));
            }
            var instIdx = Math.Max(0, instBox.SelectedIndex - 1);
            var selectedInst = instruments[instIdx];
            var chosenPreset = presetBox.SelectedIndex >= 0 && presetBox.SelectedIndex < presetChoices.Count
                ? presetChoices[presetBox.SelectedIndex]
                : (Label: "", ProgramIndex: (int?)null, ProgramName: (string?)null, PresetPath: (string?)null);
            return
            [
                new SampleFactoryJob("bass", selectedInst.Name,
                    SampleFactory.BuildSampleFileName(selectedInst.Name, chosenPreset.ProgramName, chosenPreset.ProgramIndex, "Bass", "Am", bpmVal),
                    "Bass", "Electronic", bpmVal, "Am", InstrumentPattern.Bassline120Bpm,
                    PresetIndex: chosenPreset.ProgramIndex, PresetPath: chosenPreset.PresetPath, ProgramName: chosenPreset.ProgramName, Bucket: "Bass", Bars: 2),
                new SampleFactoryJob("chords", selectedInst.Name,
                    SampleFactory.BuildSampleFileName(selectedInst.Name, chosenPreset.ProgramName, chosenPreset.ProgramIndex, "Chords", "C", bpmVal),
                    "Chords", "Pop", bpmVal, "C", InstrumentPattern.ChordProgressionPop,
                    PresetIndex: chosenPreset.ProgramIndex, PresetPath: chosenPreset.PresetPath, ProgramName: chosenPreset.ProgramName, Bucket: "Keys", Bars: 2),
                new SampleFactoryJob("chord_c", selectedInst.Name,
                    SampleFactory.BuildSampleFileName(selectedInst.Name, chosenPreset.ProgramName, chosenPreset.ProgramIndex, "Pad", "C", bpmVal),
                    "Pad", "Studio", bpmVal, "C", InstrumentPattern.ChordCMajor,
                    PresetIndex: chosenPreset.ProgramIndex, PresetPath: chosenPreset.PresetPath, ProgramName: chosenPreset.ProgramName, Bucket: "Pad", Bars: 2)
            ];
        }

        void UpdatePreview()
        {
            bool invMode = useInventoryCheck.IsChecked == true;
            singlePresetPanel.Visibility = invMode ? Visibility.Collapsed : Visibility.Visible;
            bucketPanel.Visibility = invMode ? Visibility.Visible : Visibility.Collapsed;
            var jobsPreview = BuildCurrentJobs();
            var previewDir = string.IsNullOrWhiteSpace(dirBox.Text.Trim()) ? Path.GetTempPath() : dirBox.Text.Trim();
            var planPreview = SampleFactory.BuildPlan(previewDir, jobsPreview, overwrite: false, sampleRate: multitrack.SampleRate);
            if (planPreview.JobsToRender.Count == 0)
            {
                previewText.Foreground = UiTheme.Brush("Muted");
                previewText.Text = invMode
                    ? UiLocalization.T("0 Jobs geplant (bitte zuerst Preset-Inventar aktualisieren oder Filter anpassen).", "0 jobs planned (please refresh Preset Inventory first or adjust filters).")
                    : UiLocalization.T("0 Jobs geplant.", "0 jobs planned.");
                ok.IsEnabled = false;
            }
            else if (!planPreview.HasSufficientDiskSpace)
            {
                previewText.Foreground = Brushes.IndianRed;
                previewText.Text = planPreview.DiskSpaceWarning ?? "Insufficient disk space or file limit exceeded.";
                ok.IsEnabled = false;
            }
            else
            {
                previewText.Foreground = UiTheme.Brush("AccentLight");
                previewText.Text = UiLocalization.T(
                    $"Vorschau: {planPreview.JobsToRender.Count} Jobs · ~{planPreview.EstimatedBytes / (1024.0 * 1024.0):0.0} MB · ~{planPreview.EstimatedDurationSeconds / 60.0:0.1} min",
                    $"Preview: {planPreview.JobsToRender.Count} jobs · ~{planPreview.EstimatedBytes / (1024.0 * 1024.0):0.0} MB · ~{planPreview.EstimatedDurationSeconds / 60.0:0.1} min");
                ok.IsEnabled = true;
            }
        }

        useInventoryCheck.Checked += (_, _) => { UpdatePreview(); };
        useInventoryCheck.Unchecked += (_, _) => { if (instBox.SelectedIndex == 0 && instruments.Count > 0) instBox.SelectedIndex = 1; RefreshPresetChoices(); UpdatePreview(); };
        instBox.SelectionChanged += (_, _) => { if (useInventoryCheck.IsChecked != true) RefreshPresetChoices(); UpdatePreview(); };
        foreach (var cb in bucketChecks.Values) { cb.Checked += (_, _) => UpdatePreview(); cb.Unchecked += (_, _) => UpdatePreview(); }
        maxPerBucketBox.TextChanged += (_, _) => UpdatePreview();
        bpmBox.TextChanged += (_, _) => UpdatePreview();
        keyBox.SelectionChanged += (_, _) => UpdatePreview();
        barsBox.SelectionChanged += (_, _) => UpdatePreview();
        if (useInventoryCheck.IsChecked != true) RefreshPresetChoices();
        UpdatePreview();

        ok.Click += (_, _) => { win.DialogResult = true; win.Close(); };
        btns.Children.Add(ok); btns.Children.Add(cancel);
        panel.Children.Add(btns);
        win.Content = panel;
        if (win.ShowDialog() != true) return;

        var jobs = BuildCurrentJobs();
        if (jobs.Count == 0) return;

        var targetDir = dirBox.Text.Trim();
        if (libraryBox.IsChecked != true)
        {
            if (string.IsNullOrWhiteSpace(targetDir))
            {
                targetDir = ResolveOrPromptFolder(null, UiLocalization.T("Zielordner für Sample Factory wählen", "Choose destination folder for Sample Factory")) ?? "";
                if (string.IsNullOrWhiteSpace(targetDir)) return;
            }
            Directory.CreateDirectory(targetDir);
        }

        var generationDir = libraryBox.IsChecked == true
            ? SampleLibrary.SafePath(new SampleLibrary(appSettings.SampleLibrary ?? new()).LocalRoot, "Generated/" + Guid.NewGuid().ToString("N"))
            : targetDir;

        using var cts = new CancellationTokenSource();
        var progWin = new Window
        {
            Title = UiLocalization.T("Sample Factory läuft…", "Sample Factory Running…"),
            Width = 420, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this, ResizeMode = ResizeMode.NoResize, Background = UiTheme.Brush("Surface"), Foreground = UiTheme.Brush("Text")
        };
        var progPanel = new StackPanel { Margin = new Thickness(14) };
        var progLabel = new TextBlock { Text = UiLocalization.T("Starte Batch…", "Starting batch…"), Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap };
        var progBar = new ProgressBar { Height = 16, Minimum = 0, Maximum = jobs.Count, Margin = new Thickness(0, 0, 0, 10) };
        var progCancel = new Button { Content = UiLocalization.T("Abbrechen", "Cancel"), Width = 95, HorizontalAlignment = HorizontalAlignment.Right };
        progCancel.Click += (_, _) => { cts.Cancel(); progCancel.IsEnabled = false; };
        progPanel.Children.Add(progLabel); progPanel.Children.Add(progBar); progPanel.Children.Add(progCancel);
        progWin.Content = progPanel;
        progWin.Show();

        SampleFactoryBatchResult batchReport;
        try
        {
            batchReport = await SampleFactory.ExecuteBatchWithReportAsync(
                generationDir,
                jobs,
                overwrite: false,
                sampleRate: multitrack.SampleRate,
                progress: new Progress<SampleFactoryProgress>(p =>
                {
                    progBar.Value = p.Completed;
                    progLabel.Text = $"({p.Completed}/{p.Total}) {p.CurrentFile}";
                    HintText.Content = $"Sample Factory ({p.Completed}/{p.Total}): {p.CurrentFile}";
                }),
                cancellationToken: cts.Token);
        }
        finally
        {
            progWin.Close();
        }

        HintText.Content = UiLocalization.T(
            $"Sample Factory: gerendert {batchReport.Accepted.Count} · übersprungen {batchReport.SkippedExisting} · verworfen {batchReport.Rejected.Count} ({generationDir})",
            $"Sample Factory: rendered {batchReport.Accepted.Count} · skipped {batchReport.SkippedExisting} · rejected {batchReport.Rejected.Count} ({generationDir})");

        if (libraryBox.IsChecked == true && batchReport.Accepted.Count > 0)
        {
            var lib = new SampleLibrary(appSettings.SampleLibrary ?? new());
            var saved = await lib.SaveBatchAsync(generationDir, batchReport.Accepted);
            HintText.Content = UiLocalization.T(
                $"Sample Factory: {saved.Count} Datei(en) in Bibliothek übernommen, {batchReport.Rejected.Count} verworfen.",
                $"Sample Factory: {saved.Count} file(s) added to library, {batchReport.Rejected.Count} rejected.");
        }
    }

    private string? ResolveOrPromptFolder(string? configuredDir, string promptTitle)
    {
        if (!string.IsNullOrWhiteSpace(configuredDir))
        {
            Directory.CreateDirectory(configuredDir);
            return configuredDir;
        }
        var dlg = new OpenFolderDialog { Title = promptTitle };
        return dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FolderName) ? dlg.FolderName : null;
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(clean) ? UiLocalization.T("Unbenannt", "Untitled") : clean;
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var win = new Window
        {
            Title = UiLocalization.T("Einstellungen (Standardordner)", "Settings"),
            Width = 640,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text")
        };
        var grid = new Grid { Margin = new Thickness(14) };
        for (var i = 0; i < 9; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(175) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        TextBox AddDirRow(int r, string label, string current)
        {
            var tb = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 8, 6) };
            var box = new TextBox { Text = current, Margin = new Thickness(0, 6, 8, 6) };
            var btn = new Button { Content = UiLocalization.T("Durchsuchen...", "Browse..."), Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 6, 0, 6) };
            btn.Click += (_, _) =>
            {
                var dlg = new OpenFolderDialog { Title = label.TrimEnd(':') };
                if (Directory.Exists(box.Text)) dlg.InitialDirectory = box.Text;
                if (dlg.ShowDialog(win) == true) box.Text = dlg.FolderName;
            };
            Grid.SetRow(tb, r); Grid.SetColumn(tb, 0);
            Grid.SetRow(box, r); Grid.SetColumn(box, 1);
            Grid.SetRow(btn, r); Grid.SetColumn(btn, 2);
            grid.Children.Add(tb); grid.Children.Add(box); grid.Children.Add(btn);
            return box;
        }

        var projBox = AddDirRow(0, UiLocalization.T("Ordner für Projekte:", "Projects folder:"), appSettings.ProjectsDirectory);
        var sampBox = AddDirRow(1, UiLocalization.T("Ordner für Samplequellen:", "Samples folder:"), appSettings.SamplesDirectory);
        var waveBox = AddDirRow(2, UiLocalization.T("Ordner für Wave-Dateien:", "Wave files folder:"), appSettings.WavesDirectory);
        var cleanFiles = new CheckBox { Content = UiLocalization.T("Nicht verwendete Projektdateien automatisch aus der Dateiliste ausblenden", "Automatically hide unused project files from the file list"), IsChecked = appSettings.HideUnusedProjectFiles, Margin = new Thickness(0, 8, 0, 0) };
        Grid.SetRow(cleanFiles, 4); Grid.SetColumnSpan(cleanFiles, 3); grid.Children.Add(cleanFiles);
        var blockCheck = new CheckBox { Content = UiLocalization.T("Mehrspur: Blockwiedergabe (experimentell, vorbereitetes Audio)", "Multitrack: Block playback (experimental, pre-rendered audio)"), IsChecked = useExperimentalBlockPlayback, Margin = new Thickness(0, 8, 0, 0) };
        Grid.SetRow(blockCheck, 5); Grid.SetColumnSpan(blockCheck, 3); grid.Children.Add(blockCheck);
        var bufferLabel = new TextBlock { Text = UiLocalization.T("Wiedergabepuffer:", "Playback buffer:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8, 8, 0) };
        var bufferCombo = new ComboBox { Margin = new Thickness(0, 8, 8, 0), Width = 180, HorizontalAlignment = HorizontalAlignment.Left };
        bufferCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("4 Blöcke", "4 blocks"), Tag = 4 });
        bufferCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("8 Blöcke (Standard)", "8 blocks (Default)"), Tag = 8 });
        bufferCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("16 Blöcke", "16 blocks"), Tag = 16 });
        bufferCombo.SelectedItem = bufferCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(item => item.Tag is int val && val == blockBufferBlocks) ?? bufferCombo.Items[1];
        Grid.SetRow(bufferLabel, 6); Grid.SetColumn(bufferLabel, 0);
        Grid.SetRow(bufferCombo, 6); Grid.SetColumn(bufferCombo, 1); Grid.SetColumnSpan(bufferCombo, 2);
        grid.Children.Add(bufferLabel); grid.Children.Add(bufferCombo);

        var langLabel = new TextBlock { Text = UiLocalization.T("Sprache / Language:", "Language / Sprache:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8, 8, 0) };
        var langCombo = new ComboBox { Margin = new Thickness(0, 8, 8, 0), Width = 180, HorizontalAlignment = HorizontalAlignment.Left };
        langCombo.Items.Add(new ComboBoxItem { Content = "Deutsch", Tag = "de" });
        langCombo.Items.Add(new ComboBoxItem { Content = "English", Tag = "en" });
        langCombo.SelectedIndex = UiLocalization.IsEnglish ? 1 : 0;
        Grid.SetRow(langLabel, 7); Grid.SetColumn(langLabel, 0);
        Grid.SetRow(langCombo, 7); Grid.SetColumn(langCombo, 1); Grid.SetColumnSpan(langCombo, 2);
        grid.Children.Add(langLabel); grid.Children.Add(langCombo);

        string? scanRequest = null;
        var scans = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        var scanEffects = new Button { Content = UiLocalization.T("VST3-Effekte scannen…", "Scan VST3 Effects…"), Margin = new Thickness(0, 0, 8, 0) };
        var scanInstruments = new Button { Content = UiLocalization.T("VST3-Instrumente scannen…", "Scan VST3 Instruments…") };
        scanEffects.Click += (_, _) => { scanRequest = "effects"; win.DialogResult = true; };
        scanInstruments.Click += (_, _) => { scanRequest = "instruments"; win.DialogResult = true; };
        scans.Children.Add(scanEffects); scans.Children.Add(scanInstruments);
        Grid.SetRow(scans, 3); Grid.SetColumnSpan(scans, 3); grid.Children.Add(scans);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var ok = new Button { Content = UiLocalization.T("Speichern", "Save"), Width = 90, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = UiLocalization.T("Abbrechen", "Cancel"), Width = 85, IsCancel = true };
        ok.Click += (_, _) => { win.DialogResult = true; win.Close(); };
        btns.Children.Add(ok); btns.Children.Add(cancel);
        Grid.SetRow(btns, 8); Grid.SetColumnSpan(btns, 3);
        grid.Children.Add(btns);
        win.Content = grid;
        if (win.ShowDialog() != true) return;

        var newBlockMode = blockCheck.IsChecked == true;
        var newBuffer = (bufferCombo.SelectedItem as ComboBoxItem)?.Tag as int? ?? 8;
        var selectedLang = (langCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "de";
        if (newBlockMode != useExperimentalBlockPlayback || newBuffer != blockBufferBlocks) StopPlayback();
        useExperimentalBlockPlayback = newBlockMode;
        blockBufferBlocks = newBuffer;
        appSettings.HideUnusedProjectFiles = cleanFiles.IsChecked == true;
        appSettings.ProjectsDirectory = projBox.Text.Trim();
        appSettings.SamplesDirectory = sampBox.Text.Trim();
        appSettings.WavesDirectory = waveBox.Text.Trim();
        if (!string.Equals(UiLocalization.CurrentLanguage, selectedLang, StringComparison.OrdinalIgnoreCase))
            SetUiLanguage(selectedLang);
        else
            appSettings.Save();
        RefreshFileList(); RefreshDocumentTabs(); RefreshProjectsList();
        HintText.Content = UiLocalization.T("Einstellungen (Standardordner) gespeichert.", "Settings saved.");
        if (scanRequest == "effects") ScanVst_Click(this, new RoutedEventArgs());
        else if (scanRequest == "instruments") ScanVsti_Click(this, new RoutedEventArgs());
    }

}
