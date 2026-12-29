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

namespace WaveBenchPro;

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
                AppDialog.ShowInfo(this, UiLocalization.GetResource("MainWindowSample_PleaseOpenAudioFile"), UiLocalization.GetResource("MainWindowSample_AudioAnalysis"));
                return;
            }
        }
        catch (Exception ex)
        {
            AppDialog.ShowError(this, UiLocalization.Format("MainWindowSample_AudioAnalysisFailed", ex.Message), UiLocalization.GetResource("MainWindowSample_AudioAnalysis"));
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
        var ok = new Button { Content = UiLocalization.GetResource("SampleFactory_Close_2"), Width = 95, HorizontalAlignment = HorizontalAlignment.Right, IsDefault = true, IsCancel = true, Margin = new Thickness(0, 10, 0, 0) };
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
            AppDialog.ShowInfo(this, UiLocalization.GetResource("MainWindowSample_PleaseOpenAudioFile_2"), UiLocalization.GetResource("MainWindowSample_SampleDetection"));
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
            Title = UiLocalization.GetResource("MainWindowSample_AutoDetectSamples1"),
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
            Text = UiLocalization.Format("MainWindowSample_CategoryValidationTempoConf", analysis.Category, analysis.ValidationStatus, analysis.TempoConfidence, analysis.PhaseConfidence),
            Foreground = new SolidColorBrush(Color.FromRgb(165, 214, 167)),
            Margin = new Thickness(0, 0, 0, 8)
        });

        panel.Children.Add(new TextBlock { Text = UiLocalization.GetResource("MainWindowSample_BarLengthPerLoop"), Margin = new Thickness(0, 0, 0, 4) });
        var barsBox = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
        barsBox.Items.Add(UiLocalization.GetResource("MainWindowSample_Item1Bar"));
        barsBox.Items.Add(UiLocalization.GetResource("MainWindowSample_Item2Bars"));
        barsBox.Items.Add(UiLocalization.GetResource("MainWindowSample_Item4Bars"));
        barsBox.Items.Add(UiLocalization.GetResource("MainWindowSample_Item8Bars"));
        barsBox.Items.Add(UiLocalization.GetResource("MainWindowSample_Item16Bars"));
        barsBox.SelectedIndex = 2;
        panel.Children.Add(barsBox);

        panel.Children.Add(new TextBlock { Text = UiLocalization.Format("MainWindowSample_TempoBPMDetected", detectedBpm), Margin = new Thickness(0, 0, 0, 4) });
        var bpmBox = new TextBox { Text = detectedBpm.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), Margin = new Thickness(0, 0, 0, 8) };
        panel.Children.Add(bpmBox);

        panel.Children.Add(new TextBlock { Text = UiLocalization.Format("MainWindowSample_DownbeatOffsetMsDetected", detectedDownbeatMs), Margin = new Thickness(0, 0, 0, 4) });
        var downbeatBox = new TextBox { Text = detectedDownbeatMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), Margin = new Thickness(0, 0, 0, 8) };
        panel.Children.Add(downbeatBox);

        var exportCb = new CheckBox { Content = UiLocalization.GetResource("MainWindowSample_AlsoExportDetectedLoops"), Foreground = Brushes.White, Margin = new Thickness(0, 2, 0, 12) };
        panel.Children.Add(exportCb);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = UiLocalization.GetResource("MainWindowSample_DetectMark"), Width = 145, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = UiLocalization.GetResource("MainWindowSample_Cancel"), Width = 85, IsCancel = true };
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
            AppDialog.ShowWarning(this, UiLocalization.Format("MainWindowSample_LoopExtractionFailed", ex.Message), UiLocalization.GetResource("MainWindowSample_SampleDetection"));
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
        document.Markers.Add(new ProjectMarker(Guid.NewGuid(), UiLocalization.GetResource("MainWindowSample_End"), lastEndFrame));
        Waveform.SetMarkers(document.Markers);
        Waveform.SetSelection((int)extractions[0].DownbeatFrame, (int)Math.Min(document.FrameCount, extractions[0].DownbeatFrame + extractions[0].ExpectedFrames));

        var validatedCount = extractions.Count(x => x.Validation.Status == LoopValidationStatus.Validated);
        if (validatedCount < extractions.Count)
        {
            var firstIssue = extractions.FirstOrDefault(x => x.Validation.Status != LoopValidationStatus.Validated)?.Validation.Issues.FirstOrDefault() ?? UiLocalization.GetResource("MainWindowSample_SeeValidationStatus");
            AppDialog.ShowWarning(this,
                UiLocalization.Format("MainWindowSample_OfLoopsValidatedNote", validatedCount, extractions.Count, firstIssue),
                UiLocalization.GetResource("MainWindowSample_LoopValidation"));
        }

        if (exportCb.IsChecked == true)
        {
            var preferredDir = !string.IsNullOrWhiteSpace(appSettings.WavesDirectory) ? appSettings.WavesDirectory : appSettings.SamplesDirectory;
            var targetDir = ResolveOrPromptFolder(preferredDir, UiLocalization.GetResource("MainWindowSample_ChooseDestinationFolderSliced"));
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
        HintText.Content = UiLocalization.Format("MainWindowSample_LoopSectionSBars", extractions.Count, bars, bpm, validatedCount);
    }

    private void ProjectMetadata_Click(object sender, RoutedEventArgs e)
    {
        var win = new Window
        {
            Title = UiLocalization.GetResource("MainWindowSample_ProjectMetadata"),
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
        var titleBox = AddField(0, UiLocalization.GetResource("MainWindowSample_Title"), md.Title);
        var artistBox = AddField(1, UiLocalization.GetResource("MainWindowSample_Artist"), md.Artist);
        var albumBox = AddField(2, "Album:", md.Album);
        var genreBox = AddField(3, "Genre:", md.Genre);
        var commentBox = AddField(4, UiLocalization.GetResource("MainWindowSample_Comment"), md.Comment);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var ok = new Button { Content = UiLocalization.GetResource("MainWindowSample_Save"), Width = 90, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = UiLocalization.GetResource("MainWindowSample_Cancel"), Width = 90, IsCancel = true };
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
        HintText.Content = UiLocalization.GetResource("Ui_ProjectMetadataUpdated");
    }

    private void BatchConvert_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(BatchConvertAsync, nameof(BatchConvert_Click), this);

    private async Task BatchConvertAsync()
    {
        var openDlg = new OpenFileDialog
        {
            Title = UiLocalization.GetResource("MainWindowSample_SelectAudioFilesBatch"),
            Multiselect = true,
            Filter = UiLocalization.GetResource("MainWindowSample_AudioFilesWavFlac")
        };
        if (openDlg.ShowDialog(this) != true || openDlg.FileNames.Length == 0) return;

        var targetDir = ResolveOrPromptFolder(appSettings.WavesDirectory, UiLocalization.GetResource("MainWindowSample_ChooseDestinationFolderConverted"));
        if (string.IsNullOrWhiteSpace(targetDir)) return;

        var cfgWin = new Window
        {
            Title = UiLocalization.Format("MainWindowSample_BatchConversionFiles", openDlg.FileNames.Length),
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
        panel.Children.Add(new TextBlock { Text = UiLocalization.GetResource("MainWindowSample_TargetFormat"), Margin = new Thickness(0, 0, 0, 4) });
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

        panel.Children.Add(new TextBlock { Text = UiLocalization.GetResource("MainWindowSample_SampleRate"), Margin = new Thickness(0, 0, 0, 4) });
        var srBox = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
        srBox.Items.Add(UiLocalization.GetResource("MainWindowSample_KeepOriginal"));
        srBox.Items.Add("44100");
        srBox.Items.Add("48000");
        srBox.SelectedIndex = 0;
        panel.Children.Add(srBox);

        var normCb = new CheckBox { Content = UiLocalization.GetResource("MainWindowSample_Normalize098Peak"), Foreground = UiTheme.Brush("Text"), Margin = new Thickness(0, 2, 0, 4) };
        var dcCb = new CheckBox { Content = UiLocalization.GetResource("MainWindowSample_RemoveDCOffset"), Foreground = UiTheme.Brush("Text"), Margin = new Thickness(0, 2, 0, 10) };
        panel.Children.Add(normCb);
        panel.Children.Add(dcCb);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var startBtn = new Button { Content = UiLocalization.GetResource("MainWindowSample_Convert"), Width = 100, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancelBtn = new Button { Content = UiLocalization.GetResource("MainWindowSample_Cancel"), Width = 90, IsCancel = true };
        startBtn.Click += (_, _) => { cfgWin.DialogResult = true; cfgWin.Close(); };
        btns.Children.Add(startBtn); btns.Children.Add(cancelBtn);
        panel.Children.Add(btns);
        cfgWin.Content = panel;
        if (cfgWin.ShowDialog() != true) return;

        int? targetSr = srBox.SelectedItem is string s && int.TryParse(s, out var parsedSr) ? parsedSr : null;
        var opts = new BatchConvertOptions(targetDir, fmtBox.SelectedItem?.ToString() ?? ".wav", targetSr, 32, normCb.IsChecked == true, dcCb.IsChecked == true);
        HintText.Content = UiLocalization.GetResource("Ui_BatchConversionRunning");
        var res = await BatchAudioConverter.ConvertFilesAsync(openDlg.FileNames, opts,
            new Progress<(int Done, int Total, string File)>(p => HintText.Content = UiLocalization.Format("SampleTools_BatchConvertProgress", p.Done, p.Total, p.File)));
        HintText.Content = UiLocalization.Format("SampleTools_BatchConvertDone", res.Succeeded, res.Failed);
        if (res.Errors.Count > 0)
            AppDialog.ShowWarning(this, string.Join("\n", res.Errors.Take(10)), UiLocalization.GetResource("MainWindowSample_BatchConversionNotes"));
    }

    private void SampleFactory_Click(object sender, RoutedEventArgs e)
    {
        var instruments = Vst3InstrumentCatalog.LoadCache();
        if (instruments.Count == 0)
        {
            AppDialog.ShowInfo(this, UiLocalization.GetResource("MainWindowSample_NoVST3InstrumentsFound"), "Sample Factory");
            return;
        }
        var win = new SampleFactoryWindow(this, appSettings, instruments, multitrack.SampleRate, multitrack.Bpm);
        win.ShowDialog();
        if (!string.IsNullOrWhiteSpace(win.LastSummaryMessage))
            HintText.Content = win.LastSummaryMessage.Replace("\n", " · ");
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
        return string.IsNullOrWhiteSpace(clean) ? UiLocalization.GetResource("MainWindowSample_Untitled") : clean;
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var win = new Window
        {
            Title = UiLocalization.GetResource("MainWindowSample_Settings"),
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
            var btn = new Button { Content = UiLocalization.GetResource("MainWindowSample_Browse"), Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 6, 0, 6) };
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

        var projBox = AddDirRow(0, UiLocalization.GetResource("MainWindowSample_ProjectsFolder"), appSettings.ProjectsDirectory);
        var driveBox = AddDirRow(1, UiLocalization.IsEnglish ? "SamplePool (Google Drive):" : "SamplePool (Google Drive):", appSettings.SampleLibrary?.SyncPath ?? string.Empty);

        var extraLbl = new TextBlock { Text = UiLocalization.IsEnglish ? "Additional sample folders:" : "Weitere Sample-Ordner:", VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 8, 6) };
        var extraList = new ListBox
        {
            Height = 68,
            Margin = new Thickness(0, 6, 8, 6),
            Background = UiTheme.Brush("WaveSurface"),
            Foreground = UiTheme.Brush("Text"),
            BorderBrush = UiTheme.Brush("Line")
        };
        foreach (var dir in appSettings.AdditionalSampleDirectories ?? new List<string>())
            if (!string.IsNullOrWhiteSpace(dir)) extraList.Items.Add(dir);
        var extraBtns = new StackPanel { Margin = new Thickness(0, 6, 0, 6) };
        var addExtra = new Button { Content = UiLocalization.IsEnglish ? "+ Folder…" : "+ Ordner…", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 0, 4) };
        var remExtra = new Button { Content = UiLocalization.IsEnglish ? "Remove" : "Entfernen", Padding = new Thickness(10, 3, 10, 3) };
        addExtra.Click += (_, _) =>
        {
            var dlg = new OpenFolderDialog { Title = UiLocalization.IsEnglish ? "Add sample folder" : "Zusätzliches Sample-Verzeichnis hinzufügen" };
            if (dlg.ShowDialog(win) == true &&
                !extraList.Items.Cast<string>().Any(x => string.Equals(x, dlg.FolderName, StringComparison.OrdinalIgnoreCase)))
                extraList.Items.Add(dlg.FolderName);
        };
        remExtra.Click += (_, _) =>
        {
            if (extraList.SelectedItem is not null)
                extraList.Items.Remove(extraList.SelectedItem);
        };
        extraBtns.Children.Add(addExtra); extraBtns.Children.Add(remExtra);
        Grid.SetRow(extraLbl, 2); Grid.SetColumn(extraLbl, 0);
        Grid.SetRow(extraList, 2); Grid.SetColumn(extraList, 1);
        Grid.SetRow(extraBtns, 2); Grid.SetColumn(extraBtns, 2);
        grid.Children.Add(extraLbl); grid.Children.Add(extraList); grid.Children.Add(extraBtns);

        var cleanFiles = new CheckBox { Content = UiLocalization.GetResource("MainWindowSample_AutomaticallyHideUnusedProject"), IsChecked = appSettings.HideUnusedProjectFiles, Margin = new Thickness(0, 8, 0, 0) };
        Grid.SetRow(cleanFiles, 4); Grid.SetColumnSpan(cleanFiles, 3); grid.Children.Add(cleanFiles);
        var blockCheck = new CheckBox { Content = UiLocalization.GetResource("MainWindowSample_MultitrackBlockPlaybackExperimenta"), IsChecked = useExperimentalBlockPlayback, Margin = new Thickness(0, 8, 0, 0) };
        Grid.SetRow(blockCheck, 5); Grid.SetColumnSpan(blockCheck, 3); grid.Children.Add(blockCheck);
        var bufferLabel = new TextBlock { Text = UiLocalization.GetResource("MainWindowSample_PlaybackBuffer"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8, 8, 0) };
        var bufferCombo = new ComboBox { Margin = new Thickness(0, 8, 8, 0), Width = 180, HorizontalAlignment = HorizontalAlignment.Left };
        bufferCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("MainWindowSample_Item4Blocks"), Tag = 4 });
        bufferCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("MainWindowSample_Item8BlocksDefault"), Tag = 8 });
        bufferCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("MainWindowSample_Item16Blocks"), Tag = 16 });
        bufferCombo.SelectedItem = bufferCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(item => item.Tag is int val && val == blockBufferBlocks) ?? bufferCombo.Items[1];
        Grid.SetRow(bufferLabel, 6); Grid.SetColumn(bufferLabel, 0);
        Grid.SetRow(bufferCombo, 6); Grid.SetColumn(bufferCombo, 1); Grid.SetColumnSpan(bufferCombo, 2);
        grid.Children.Add(bufferLabel); grid.Children.Add(bufferCombo);

        var langLabel = new TextBlock { Text = UiLocalization.GetResource("MainWindowSample_LanguageSprache"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8, 8, 0) };
        var langCombo = new ComboBox { Margin = new Thickness(0, 8, 8, 0), Width = 180, HorizontalAlignment = HorizontalAlignment.Left };
        langCombo.Items.Add(new ComboBoxItem { Content = "Deutsch", Tag = "de" });
        langCombo.Items.Add(new ComboBoxItem { Content = "English", Tag = "en" });
        langCombo.SelectedIndex = UiLocalization.IsEnglish ? 1 : 0;
        Grid.SetRow(langLabel, 7); Grid.SetColumn(langLabel, 0);
        Grid.SetRow(langCombo, 7); Grid.SetColumn(langCombo, 1); Grid.SetColumnSpan(langCombo, 2);
        grid.Children.Add(langLabel); grid.Children.Add(langCombo);

        string? scanRequest = null;
        var scans = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        var scanEffects = new Button { Content = UiLocalization.GetResource("MainWindowSample_ScanVST3Effects"), Margin = new Thickness(0, 0, 8, 0) };
        var scanInstruments = new Button { Content = UiLocalization.GetResource("MainWindowSample_ScanVST3Instruments") };
        scanEffects.Click += (_, _) => { scanRequest = "effects"; win.DialogResult = true; };
        scanInstruments.Click += (_, _) => { scanRequest = "instruments"; win.DialogResult = true; };
        scans.Children.Add(scanEffects); scans.Children.Add(scanInstruments);
        Grid.SetRow(scans, 3); Grid.SetColumnSpan(scans, 3); grid.Children.Add(scans);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var ok = new Button { Content = UiLocalization.GetResource("MainWindowSample_Save"), Width = 90, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = UiLocalization.GetResource("MainWindowSample_Cancel"), Width = 85, IsCancel = true };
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
        appSettings.SampleLibrary ??= new SampleLibrarySettings();
        appSettings.SampleLibrary.SyncPath = driveBox.Text.Trim();
        appSettings.AdditionalSampleDirectories = extraList.Items.Cast<string>()
            .Select(s => s.Trim())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (!string.Equals(UiLocalization.CurrentLanguage, selectedLang, StringComparison.OrdinalIgnoreCase))
            SetUiLanguage(selectedLang);
        else
            appSettings.Save();
        RefreshFileList(); RefreshDocumentTabs(); RefreshProjectsList();
        HintText.Content = UiLocalization.GetResource("MainWindowSample_SettingsSaved");
        if (scanRequest == "effects") ScanVst_Click(this, new RoutedEventArgs());
        else if (scanRequest == "instruments") ScanVsti_Click(this, new RoutedEventArgs());
    }

}