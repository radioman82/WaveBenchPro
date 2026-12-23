using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;

namespace WaveBenchPro;

/// <summary>
/// Self-explanatory 1-click Sample Factory:
/// 1) Select instrument(s) on the left (nothing pre-selected),
/// 2) Choose sound categories, key, BPM, length, and ONE output folder,
/// 3) Click "Generate Samples" — WaveBench automatically probes presets (with fallback to active sound) and renders WAVs.
/// </summary>
internal sealed class SampleFactoryWindow : Window
{
    private readonly AppSettings appSettings;
    private readonly int sampleRate;
    private readonly double defaultBpm;
    private readonly List<Vst3InstrumentDescriptor> catalog;
    private readonly List<(Vst3InstrumentDescriptor Descriptor, CheckBox Check)> instrumentChecks = new();
    private readonly Dictionary<string, CheckBox> categoryChecks = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ComboBox> categoryPatternBoxes = new(StringComparer.OrdinalIgnoreCase);

    private readonly TextBox maxPresetsBox = new() { Text = "24", Width = 46, Margin = new Thickness(6, 0, 12, 0) };
    private readonly TextBox maxPerCategoryBox = new() { Text = "8", Width = 46, Margin = new Thickness(6, 0, 12, 0) };
    private readonly ComboBox keyBox = new() { Width = 64, Margin = new Thickness(6, 0, 12, 0) };
    private readonly TextBox bpmBox;
    private readonly ComboBox barsBox = new() { Width = 52, Margin = new Thickness(6, 0, 0, 0) };
    private readonly TextBox dirBox = new();

    private readonly ListBox outputLogList = new()
    {
        Background = UiTheme.Brush("WaveSurface"),
        Foreground = UiTheme.Brush("Text"),
        BorderBrush = UiTheme.Brush("Line"),
        Height = 165
    };

    private readonly TextBlock previewText = new() { Margin = new Thickness(0, 8, 0, 4), Foreground = UiTheme.Brush("AccentLight"), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock statusText = new() { Margin = new Thickness(0, 4, 0, 4), Foreground = UiTheme.Brush("Muted"), TextWrapping = TextWrapping.Wrap };
    private readonly ProgressBar progressBar = new() { Height = 16, Minimum = 0, Maximum = 100, Value = 0, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };

    private readonly Button actionBtn;
    private readonly Button closeBtn;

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
        Owner = owner;
        this.appSettings = appSettings;
        this.sampleRate = sampleRate;
        this.defaultBpm = Math.Clamp(defaultBpm, 30, 300);
        this.catalog = catalog.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList();

        Title = AppDialog.FormatTitle("Sample Factory");
        Width = 900;
        Height = 600;
        MinWidth = 740;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = UiTheme.Brush("Surface");
        Foreground = UiTheme.Brush("Text");
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12;

        bpmBox = new TextBox { Text = this.defaultBpm.ToString("0", System.Globalization.CultureInfo.InvariantCulture), Width = 56, Margin = new Thickness(6, 0, 12, 0) };
        foreach (var k in new[] { "C", "Am", "F", "G", "Dm", "Em" }) keyBox.Items.Add(k);
        keyBox.SelectedIndex = 0;
        barsBox.Items.Add("1");
        barsBox.Items.Add("2");
        barsBox.SelectedIndex = 1;
        dirBox.Text = ResolveDefaultOutputDirectory(appSettings);

        var root = new DockPanel { Margin = new Thickness(16) };

        // Top Header
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(header, Dock.Top);
        header.Children.Add(new TextBlock
        {
            Text = UiLocalization.GetResource("SampleFactor_36d20844"),
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Foreground = UiTheme.Brush("AccentLight")
        });
        header.Children.Add(new TextBlock
        {
            Text = UiLocalization.GetResource("SampleFactor_80c6fb87"),
            Foreground = UiTheme.Brush("Muted"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 0)
        });
        root.Children.Add(header);

        // Footer (only 2 clear buttons)
        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        DockPanel.SetDock(footer, Dock.Bottom);

        actionBtn = new Button
        {
            Content = UiLocalization.GetResource("SampleFactor_08f4096a"),
            Padding = new Thickness(16, 6, 16, 6),
            Margin = new Thickness(0, 0, 8, 0),
            FontWeight = FontWeights.SemiBold,
            IsDefault = true
        };
        actionBtn.Click += async (_, _) =>
        {
            if (isBusy)
            {
                actionBtn.IsEnabled = false;
                statusText.Text = UiLocalization.GetResource("SampleFactor_d53ca3b2");
                workCts?.Cancel();
            }
            else
            {
                await RunOneClickGenerateAsync();
            }
        };

        closeBtn = new Button
        {
            Content = UiLocalization.GetResource("SampleFactor_44424b18"),
            Width = 95,
            Padding = new Thickness(10, 6, 10, 6),
            IsCancel = true
        };
        closeBtn.Click += (_, _) => { workCts?.Cancel(); Close(); };

        footer.Children.Add(actionBtn);
        footer.Children.Add(closeBtn);
        root.Children.Add(footer);

        // 2-Column Body
        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Left: Instrument list (nothing pre-checked)
        var leftPanel = new DockPanel();
        var leftHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(leftHeader, Dock.Top);
        leftHeader.Children.Add(new TextBlock
        {
            Text = UiLocalization.GetResource("SampleFactor_ddf6d3a6"),
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        });
        var selBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var allBtn = new Button { Content = UiLocalization.GetResource("SampleFactor_4c7a986f"), Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 4, 0) };
        var noneBtn = new Button { Content = UiLocalization.GetResource("SampleFactor_3ce60e74"), Padding = new Thickness(6, 2, 6, 2) };
        allBtn.Click += (_, _) => { foreach (var (_, cb) in instrumentChecks) cb.IsChecked = true; UpdateSelectionSummary(); };
        noneBtn.Click += (_, _) => { foreach (var (_, cb) in instrumentChecks) cb.IsChecked = false; UpdateSelectionSummary(); };
        selBtns.Children.Add(allBtn);
        selBtns.Children.Add(noneBtn);
        leftHeader.Children.Add(selBtns);
        leftPanel.Children.Add(leftHeader);

        var listScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = UiTheme.Brush("WaveSurface"),
            BorderBrush = UiTheme.Brush("Line"),
            BorderThickness = new Thickness(1)
        };
        var listStack = new StackPanel { Margin = new Thickness(6) };
        foreach (var inst in this.catalog)
        {
            var cb = new CheckBox
            {
                Content = inst.Name,
                IsChecked = false,
                Margin = new Thickness(0, 2, 0, 2),
                Foreground = UiTheme.Brush("Text")
            };
            cb.Checked += (_, _) => UpdateSelectionSummary();
            cb.Unchecked += (_, _) => UpdateSelectionSummary();
            instrumentChecks.Add((inst, cb));
            listStack.Children.Add(cb);
        }
        listScroll.Content = listStack;
        leftPanel.Children.Add(listScroll);
        Grid.SetColumn(leftPanel, 0);
        body.Children.Add(leftPanel);

        // Right: Settings + Output Folder + Result List
        var rightPanel = new StackPanel();

        rightPanel.Children.Add(new TextBlock { Text = UiLocalization.GetResource("SampleFactor_8d534937"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        var catsGrid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 8) };
        foreach (var cName in SampleBuckets.AllBuckets)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 10, 4), LastChildFill = true };
            var cb = new CheckBox
            {
                Content = cName,
                IsChecked = true,
                Width = 68,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = UiTheme.Brush("Text")
            };
            cb.Checked += (_, _) => UpdateSelectionSummary();
            cb.Unchecked += (_, _) => UpdateSelectionSummary();
            categoryChecks[cName] = cb;
            DockPanel.SetDock(cb, Dock.Left);
            row.Children.Add(cb);

            var patBox = new ComboBox
            {
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = UiLocalization.GetResource("SampleFactor_578fc71d")
            };
            patBox.Items.Add(new PatternChoice(UiLocalization.GetResource("SampleFactor_72b71df7"), null));
            foreach (var pat in SampleRoleMatrix.GetSpec(cName).AllowedPatterns)
            {
                patBox.Items.Add(new PatternChoice(FormatPatternDisplayName(pat), pat));
            }
            patBox.SelectedIndex = 0;
            categoryPatternBoxes[cName] = patBox;
            row.Children.Add(patBox);

            catsGrid.Children.Add(row);
        }
        rightPanel.Children.Add(catsGrid);

        var paramsRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        paramsRow.Children.Add(new TextBlock { Text = UiLocalization.GetResource("SampleFactor_c772462b"), VerticalAlignment = VerticalAlignment.Center });
        paramsRow.Children.Add(maxPresetsBox);
        paramsRow.Children.Add(new TextBlock { Text = UiLocalization.GetResource("SampleFactor_cf172388"), VerticalAlignment = VerticalAlignment.Center });
        paramsRow.Children.Add(maxPerCategoryBox);
        paramsRow.Children.Add(new TextBlock { Text = UiLocalization.GetResource("SampleFactor_67f03216"), VerticalAlignment = VerticalAlignment.Center });
        paramsRow.Children.Add(keyBox);
        paramsRow.Children.Add(new TextBlock { Text = "BPM:", VerticalAlignment = VerticalAlignment.Center });
        paramsRow.Children.Add(bpmBox);
        paramsRow.Children.Add(new TextBlock { Text = UiLocalization.GetResource("SampleFactor_f06c1c65"), VerticalAlignment = VerticalAlignment.Center });
        paramsRow.Children.Add(barsBox);
        rightPanel.Children.Add(paramsRow);

        rightPanel.Children.Add(new TextBlock { Text = UiLocalization.GetResource("SampleFactor_265e79b0"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4) });
        var dirRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var openBtn = new Button { Content = UiLocalization.GetResource("SampleFactor_fc718f82"), MinWidth = 72, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(8, 4, 8, 4) };
        openBtn.Click += (_, _) => OpenOutputFolder();
        DockPanel.SetDock(openBtn, Dock.Right);
        dirRow.Children.Add(openBtn);

        var browseBtn = new Button { Content = UiLocalization.GetResource("SampleFactor_c03085ec"), MinWidth = 115, Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(8, 4, 8, 4) };
        browseBtn.Click += (_, _) =>
        {
            var dlg = new OpenFolderDialog { Title = UiLocalization.GetResource("SampleFactor_f8900365") };
            if (Directory.Exists(dirBox.Text.Trim())) dlg.InitialDirectory = dirBox.Text.Trim();
            if (dlg.ShowDialog(this) == true)
            {
                dirBox.Text = dlg.FolderName;
                this.appSettings.SamplesDirectory = dlg.FolderName;
                this.appSettings.Save();
                UpdateSelectionSummary();
            }
        };
        DockPanel.SetDock(browseBtn, Dock.Right);
        dirRow.Children.Add(browseBtn);
        dirRow.Children.Add(dirBox);
        rightPanel.Children.Add(dirRow);

        rightPanel.Children.Add(previewText);
        rightPanel.Children.Add(progressBar);
        rightPanel.Children.Add(statusText);

        rightPanel.Children.Add(new TextBlock { Text = UiLocalization.GetResource("SampleFactor_f7ef8745"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 4) });
        rightPanel.Children.Add(outputLogList);

        Grid.SetColumn(rightPanel, 2);
        body.Children.Add(rightPanel);
        root.Children.Add(body);
        Content = root;

        UpdateSelectionSummary();
    }

    private static string ResolveDefaultOutputDirectory(AppSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.SamplesDirectory))
            return settings.SamplesDirectory;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WaveBench Pro", "Samples");
    }

    private string ComputeEffectiveOutputFolder()
    {
        var baseDir = dirBox.Text.Trim();
        return string.IsNullOrWhiteSpace(baseDir) ? ResolveDefaultOutputDirectory(appSettings) : baseDir;
    }

    private double ParseBpm() =>
        double.TryParse(bpmBox.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var b)
            ? Math.Clamp(b, 30, 300)
            : defaultBpm;

    private void UpdateSelectionSummary()
    {
        if (isBusy) return;
        var selectedInsts = instrumentChecks.Where(x => x.Check.IsChecked == true).Select(x => x.Descriptor).ToList();
        var selectedCats = categoryChecks.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList();

        if (selectedInsts.Count == 0)
        {
            previewText.Foreground = UiTheme.Brush("Muted");
            previewText.Text = UiLocalization.GetResource("SampleFactor_2387f99c");
            actionBtn.IsEnabled = false;
            return;
        }
        if (selectedCats.Count == 0)
        {
            previewText.Foreground = UiTheme.Brush("Muted");
            previewText.Text = UiLocalization.GetResource("SampleFactor_35ae16d4");
            actionBtn.IsEnabled = false;
            return;
        }

        previewText.Foreground = UiTheme.Brush("AccentLight");
        previewText.Text = UiLocalization.Format("SampleFactor_40a3226a", selectedInsts.Count, string.Join(", ", selectedCats));
        actionBtn.IsEnabled = true;
    }

    private void SetBusy(bool busy)
    {
        isBusy = busy;
        progressBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        actionBtn.Content = busy
            ? UiLocalization.GetResource("SampleFactor_07af7cb3")
            : UiLocalization.GetResource("SampleFactor_08f4096a");
        actionBtn.IsEnabled = busy || instrumentChecks.Any(x => x.Check.IsChecked == true);
    }

    private async Task RunOneClickGenerateAsync()
    {
        var selectedInsts = instrumentChecks.Where(x => x.Check.IsChecked == true).Select(x => x.Descriptor).ToList();
        var selectedCats = categoryChecks.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList();
        if (selectedInsts.Count == 0 || selectedCats.Count == 0) return;

        var targetDir = ComputeEffectiveOutputFolder();
        Directory.CreateDirectory(targetDir);
        appSettings.SamplesDirectory = targetDir;
        appSettings.Save();

        int maxPresets = int.TryParse(maxPresetsBox.Text.Trim(), out var mp) && mp >= 0 ? mp : 24;
        int maxPerCat = int.TryParse(maxPerCategoryBox.Text.Trim(), out var mc) && mc > 0 ? mc : 8;
        int barsVal = barsBox.SelectedItem?.ToString() == "1" ? 1 : 2;
        var keyVal = keyBox.SelectedItem?.ToString() ?? "C";
        var bpmVal = ParseBpm();

        workCts?.Cancel();
        workCts = new CancellationTokenSource();
        SetBusy(true);
        outputLogList.Items.Clear();
        progressBar.Minimum = 0;
        progressBar.Maximum = selectedInsts.Count;
        progressBar.Value = 0;

        string activeInst = string.Empty;
        try
        {
            // Step A: Automatically scan/probe selected instruments (uses cache for unchanged plugins!)
            var scanProgress = new Progress<(int Completed, int Total, string InstrumentName)>(p =>
            {
                activeInst = p.InstrumentName;
                progressBar.Maximum = Math.Max(1, p.Total);
                progressBar.Value = Math.Clamp(p.Completed, 0, p.Total);
                statusText.Text = UiLocalization.Format("SampleFactor_b39eae22", p.Completed + 1, p.Total, p.InstrumentName);
            });

            var inventory = await PresetInventoryScanner.ScanAsync(
                catalog: selectedInsts,
                forceReprobe: true,
                sampleRate: sampleRate,
                progress: scanProgress,
                cancellationToken: workCts.Token,
                maxProgramsPerInstrument: maxPresets,
                onPresetProgress: (cur, tot, name) => Dispatcher.BeginInvoke(() =>
                {
                    if (workCts?.IsCancellationRequested == true) return;
                    progressBar.Maximum = Math.Max(1, tot);
                    progressBar.Value = Math.Clamp(cur, 0, tot);
                    statusText.Text = $"{activeInst}: Preset {cur}/{tot} — {name}";
                }));

            // Step B: Build jobs from discovered presets; for any instrument with 0 matching presets
            // (e.g. plugins without VST3 ProgramLists or without .vstpreset files), automatically
            // render its active sound across the user's selected categories!
            var selectedNames = selectedInsts.Select(d => d.Name).ToArray();
            var patternOverrides = SelectedPatternOverrides();
            var jobs = SampleFactory.BuildJobs(inventory, new SampleFactoryBatchRequest(
                Buckets: selectedCats,
                InstrumentNames: selectedNames,
                Key: keyVal,
                Bpm: bpmVal,
                MaxPerBucket: maxPerCat,
                Bars: barsVal,
                PatternOverridesByBucket: patternOverrides)).ToList();

            // If an instrument has NO matching presets at all (e.g. no .vstpreset and no matching ProgramList),
            // render its active sound once in its first detected/selected category rather than faking 6 copies.
            var instrumentsWithJobs = new HashSet<string>(jobs.Select(j => j.InstrumentName), StringComparer.OrdinalIgnoreCase);
            foreach (var inst in selectedInsts)
            {
                if (instrumentsWithJobs.Contains(inst.Name)) continue;
                var invInst = inventory.Instruments.FirstOrDefault(i => string.Equals(i.InstrumentName, inst.Name, StringComparison.OrdinalIgnoreCase));
                var detectedCat = invInst?.Entries.Select(e => e.Bucket).FirstOrDefault(b => !string.IsNullOrWhiteSpace(b) && selectedCats.Contains(b, StringComparer.OrdinalIgnoreCase))
                                  ?? selectedCats[0];
                var requestedPat = patternOverrides.TryGetValue(detectedCat, out var patOverride) ? patOverride : (InstrumentPattern?)null;
                var isSeamlessLoopPattern = requestedPat is InstrumentPattern.BassSequencer1451
                    or InstrumentPattern.DrumKick4x4
                    or InstrumentPattern.DrumSnare8ths
                    or InstrumentPattern.DrumHiHat16ths;
                var resolved = SampleRoleMatrix.Resolve(
                    detectedCat,
                    bpmVal,
                    requestedPattern: requestedPat,
                    requestedRegister: null,
                    requestedBars: requestedPat == InstrumentPattern.BassSequencer1451 ? 2 : isSeamlessLoopPattern ? 1 : barsVal);
                IReadOnlyList<MidiNoteEvent>? customNotes = null;
                if (isSeamlessLoopPattern)
                {
                    var baseNotes = Vst3OfflineRenderer.GetPatternNotes(resolved.Pattern, bpmVal, out _);
                    customNotes = resolved.Pattern == InstrumentPattern.BassSequencer1451
                        ? MidiKeyTranspose.Transpose(baseNotes, MidiKeyTranspose.GetBassSemitoneOffset(keyVal))
                        : baseNotes;
                }
                var fileName = SampleFactory.BuildSampleFileName(
                    inst.Name,
                    "ActiveSound",
                    null,
                    detectedCat,
                    keyVal,
                    bpmVal,
                    requestedPat?.ToString());
                var jobId = $"sf_active_{SampleFactory.SanitizeSlug(inst.Name)}_{detectedCat}_{resolved.Pattern}_{Math.Round(bpmVal):0}";
                jobs.Add(new SampleFactoryJob(
                    jobId,
                    inst.Name,
                    fileName,
                    detectedCat,
                    "ActiveSound",
                    bpmVal,
                    keyVal,
                    resolved.Pattern,
                    Notes: customNotes,
                    TailSeconds: isSeamlessLoopPattern ? 0.0 : 0.5,
                    Bucket: detectedCat,
                    Register: resolved.Register,
                    Bars: resolved.Bars,
                    InstrumentClassId: inst.ClassInfo.ClassId));
            }

            if (jobs.Count == 0)
            {
                statusText.Text = UiLocalization.GetResource("SampleFactor_7ff8169e");
                return;
            }

            // Step C: Render WAVs directly into targetDir
            progressBar.Minimum = 0;
            progressBar.Maximum = jobs.Count;
            progressBar.Value = 0;

            var report = await SampleFactory.ExecuteBatchWithReportAsync(
                targetDir,
                jobs,
                overwrite: false,
                sampleRate: sampleRate,
                progress: new Progress<SampleFactoryProgress>(p =>
                {
                    progressBar.Maximum = Math.Max(1, p.Total);
                    progressBar.Value = Math.Clamp(p.Completed, 0, p.Total);
                    statusText.Text = UiLocalization.Format("SampleFactor_c47d37e8", p.Completed, p.Total, p.CurrentFile);
                }),
                cancellationToken: workCts.Token);

            foreach (var item in report.Accepted)
                outputLogList.Items.Add($"✓ {item.FileName}  [{item.Bucket ?? item.Role}]");
            foreach (var rej in report.Rejected)
                outputLogList.Items.Add($"✗ {rej.FileName}  ({rej.Reason})");

            LastOutputDirectory = targetDir;
            LastSummaryMessage = UiLocalization.Format("SampleFactor_8d414ed3", report.Accepted.Count, report.SkippedExisting, report.Rejected.Count, targetDir);

            statusText.Text = LastSummaryMessage.Replace("\n", " · ");
            var openNow = AppDialog.ConfirmYesNo(
                this,
                LastSummaryMessage + "\n\n" + UiLocalization.GetResource("SampleFactor_570d40d5"),
                Title) == MessageBoxResult.Yes;
            if (openNow)
                OpenFolder(targetDir);
        }
        catch (OperationCanceledException)
        {
            statusText.Text = UiLocalization.Format("SampleFactor_169464f5", targetDir);
        }
        catch (Exception ex)
        {
            statusText.Text = ex.Message;
            AppDialog.ShowWarning(this, ex.Message, Title);
        }
        finally
        {
            SetBusy(false);
            UpdateSelectionSummary();
        }
    }

    private void OpenOutputFolder()
    {
        var dir = ComputeEffectiveOutputFolder();
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        OpenFolder(dir);
    }

    private static void OpenFolder(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppDialog.TraceCatch(ex, "OpenOutputFolder");
        }
    }

    private IReadOnlyDictionary<string, InstrumentPattern> SelectedPatternOverrides()
    {
        var result = new Dictionary<string, InstrumentPattern>(StringComparer.OrdinalIgnoreCase);
        foreach (var (bucket, box) in categoryPatternBoxes)
        {
            if (box.SelectedItem is PatternChoice { Pattern: InstrumentPattern pat })
                result[bucket] = pat;
        }
        return result;
    }

    private static string FormatPatternDisplayName(InstrumentPattern pattern) => pattern switch
    {
        InstrumentPattern.NoteC3Mid or InstrumentPattern.NoteC2Bass or InstrumentPattern.NoteC4High
            => UiLocalization.GetResource("SampleFactor_829ff45f"),
        InstrumentPattern.Bassline120Bpm => "Bassline",
        InstrumentPattern.BassSequencer1451 => UiLocalization.GetResource("SampleFactor_c3f08456"),
        InstrumentPattern.ChordCMajor => UiLocalization.GetResource("SampleFactor_d2fc9079"),
        InstrumentPattern.ChordProgressionPop => UiLocalization.GetResource("SampleFactor_94ef91a2"),
        InstrumentPattern.Arpeggio120Bpm => "Arpeggio",
        InstrumentPattern.LeadHookline120Bpm => UiLocalization.GetResource("SampleFactor_d7795a77"),
        InstrumentPattern.PluckMelody120Bpm => UiLocalization.GetResource("SampleFactor_e8d02e75"),
        InstrumentPattern.DrumItalo120Bpm => "Italo Beat",
        InstrumentPattern.DrumKick4x4 => UiLocalization.GetResource("SampleFactor_a896ea8f"),
        InstrumentPattern.DrumSnare8ths => UiLocalization.GetResource("SampleFactor_e5f55064"),
        InstrumentPattern.DrumHiHat16ths => UiLocalization.GetResource("SampleFactor_2a438b04"),
        _ => pattern.ToString()
    };

    private sealed record PatternChoice(string Label, InstrumentPattern? Pattern)
    {
        public override string ToString() => Label;
    }
}