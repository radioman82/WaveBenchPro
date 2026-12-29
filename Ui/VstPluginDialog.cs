using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using NAudio.Vst3;
using NAudio.Midi;
using NAudio.Wave;

namespace WaveBenchPro;

/// <summary>Dialog für VST3-Plugins mit nativer Oberfläche, Parameter-Reglern und Live-Vorschau.</summary>
internal sealed class VstPluginDialog : Window
{
    private readonly Vst3PluginDescriptorBase descriptor;
    private readonly int sampleRate;
    private readonly double projectBpm;
    private double currentBpm;
    private Vst3Module? module;
    private Vst3PluginView? view;
    private Vst3Plugin? plugin;
    private VstPluginAccess? pluginAccess;
    private VstEditorHost? editorHost;
    private readonly byte[]? initialState;
    private byte[]? currentState;
    private InteractiveVstPreview? interactivePreview;
    private CheckBox? directPlayBox;
    private ComboBox? midiDevices;
    private TextBlock? playStatus;
    private bool closing;
    private float interactiveVolume = 1;
    private readonly int? preferredMidiDevice;
    public int? SelectedMidiInput => (midiDevices?.SelectedItem as ComboBoxItem)?.Tag as int?;

    /// <summary>Wenn das Laden des Plugins fehlgeschlagen ist, hier die vollständige Fehlerausgabe.</summary>
    public string? LoadErrorText { get; private set; }

    /// <summary>Wird gesetzt, wenn ein Instrument direkt in ein AudioDocument gerendert wurde.</summary>
    public AudioDocument? RenderedAudio { get; private set; }

    /// <summary>Gemeinsames Gate aller Zugriffspfade auf die Plugin-Instanz (VstPluginAccess.SyncGate).</summary>
    internal object? PluginSyncGate => pluginAccess?.SyncGate;

    /// <summary>Gibt an, ob das gerenderte Instrument direkt als neue Spur in MultitrackView eingefügt werden soll.</summary>
    public bool InsertIntoMultitrack { get; private set; }

    /// <summary>Gibt an, ob das gerenderte Instrument eine bestehende Multitrack-Spur aktualisieren soll.</summary>
    public bool UpdateExistingTrack { get; private set; }

    /// <summary>Name des ausgewählten Musters für die Spurbeschriftung.</summary>
    public string SelectedPatternName { get; private set; } = "Muster";

    /// <summary>Ausgewähltes Notenmuster.</summary>
    public InstrumentPattern SelectedPattern { get; private set; } = InstrumentPattern.Bassline120Bpm;

    /// <summary>Benutzerdefinierte Notenfolge bei CustomNotes.</summary>
    public string? SelectedCustomNotes { get; private set; }

    /// <summary>Aktuell gewähltes Tempo in BPM.</summary>
    public double CurrentBpm => currentBpm;

    private readonly bool isEditingTrack;
    private readonly InstrumentPattern? initialPattern;
    private readonly string? initialCustomNotes;
    private readonly Vst3MultiOutRenderer.MultiOutSession? multiOutSession;

    /// <summary>Momentaufnahme eines Parameters, auf dem Plugin-Thread gelesen (striktes B).</summary>
    private sealed record ParamSnapshot(Vst3Parameter Param, string Title, int StepCount, bool IsHidden, double NormalizedValue, string DisplayValue);

    /// <summary>Momentaufnahme der Programm-Liste, auf dem Plugin-Thread gelesen (striktes B).</summary>
    private sealed record ProgramSnapshot(IReadOnlyList<string> Programs, int CurrentProgram);

    public VstPluginDialog(Window owner, Vst3PluginDescriptorBase descriptor, int sampleRate = 44100, double projectBpm = 120.0,
        byte[]? existingState = null, InstrumentPattern? initialPattern = null, string? initialCustomNotes = null, double? initialBpm = null, bool isEditingTrack = false,
        int? preferredMidiDevice = null)
    {
        Owner = owner;
        this.descriptor = descriptor ?? throw new ArgumentNullException(nameof(descriptor));
        var rate = sampleRate > 0 ? sampleRate : 44100;
        this.sampleRate = rate;
        this.projectBpm = projectBpm > 0 ? projectBpm : 120.0;
        this.currentBpm = initialBpm.HasValue && initialBpm.Value > 0 ? initialBpm.Value : this.projectBpm;
        this.isEditingTrack = isEditingTrack;
        this.preferredMidiDevice = preferredMidiDevice;
        this.initialPattern = initialPattern;
        this.initialCustomNotes = initialCustomNotes;

        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.CanResize;
        SizeToContent = SizeToContent.Manual;
        MinWidth = 480;
        MinHeight = 380;
        ShowInTaskbar = false;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;
        Background = Application.Current.TryFindResource("Surface") as Brush ?? Brushes.Black;
        Foreground = Application.Current.TryFindResource("Text") as Brush ?? Brushes.White;

        try
        {
            // Keep the proven realtime-host compatibility route for Stage-73 and
            // actual multi-output instruments. Don't open a disposable editor
            // session when the module is already known to require the bus host.
            if (descriptor is Vst3InstrumentDescriptor instrumentDescriptor &&
                (VstInstrumentHosting.RequiresRealtimeBusHost(instrumentDescriptor) ||
                 Vst3MultiOutRenderer.Inspect(descriptor.Path, descriptor.ClassInfo.ClassId).AudioOutputBuses > 1))
            {
                multiOutSession = Vst3MultiOutRenderer.OpenSession(descriptor.Path, descriptor.ClassInfo.ClassId);
            }
            if (multiOutSession == null)
            {
                // Vst3ModulePool hält Module im Speicher, damit FreeLibrary beim Schließen
                // nicht den Prozess bei nachfolgenden VST3-Fenstern / Singletons zum Absturz bringt.
                module = Vst3ModulePool.GetOrLoad(descriptor.Path);
                // Echte ClassInfo aus dem Modul lösen (funktioniert auch mit Cache-ClassInfo, die nur die ClassId trägt)
                var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, descriptor.ClassInfo.ClassId);
                plugin = module.CreatePlugin(classInfo, rate, 512);
                pluginAccess = new VstPluginAccess($"VstPlugin-{descriptor.Name}");
                view = plugin.CreateView();
                // Striktes B: auch die Initial-State-Zugriffe laufen über den Plugin-Thread
                // (Konstruktor-Phase: der Thread ist idle, der sync-wait ist sofort fertig).
                initialState = pluginAccess.Post(() => plugin.SaveState()).GetAwaiter().GetResult();
                if (existingState != null && existingState.Length > 0)
                {
                    try { pluginAccess.Post(() => plugin.LoadState(existingState)).GetAwaiter().GetResult(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.Init.LoadState"); }
                    currentState = existingState;
                }
                else
                {
                    currentState = initialState;
                }
            }
        }
        catch (Exception ex)
        {
            if (descriptor is Vst3InstrumentDescriptor && Vst3MultiOutRenderer.IsMultiOutBusError(ex))
            {
                try { multiOutSession = Vst3MultiOutRenderer.OpenSession(descriptor.Path, descriptor.ClassInfo.ClassId); }
                catch { LoadErrorText = BuildErrorText(ex, descriptor); }
            }
            else
            {
                LoadErrorText = BuildErrorText(ex, descriptor);
            }
            try { plugin?.Dispose(); } catch (Exception disposeEx) { AppDialog.TraceCatch(disposeEx, "VstPluginDialog.InitFail.DisposePlugin"); }
            plugin = null; view = null; module = null;
            try { pluginAccess?.Dispose(); } catch (Exception disposeEx) { AppDialog.TraceCatch(disposeEx, "VstPluginDialog.InitFail.DisposeAccess"); }
            pluginAccess = null;
        }

        if (multiOutSession is not null)
        {
            try
            {
                initialState = multiOutSession.SaveState();
                if (existingState is { Length: > 0 }) multiOutSession.LoadState(existingState);
                currentState = existingState ?? initialState;
            }
            catch (Exception ex) { LoadErrorText = BuildErrorText(ex, descriptor); }
        }

        Title = $"{descriptor.DisplayName} – VST3";
        ComponentDispatcher.ThreadFilterMessage += OnThreadFilterMessage;
        PreviewKeyDown += (sender, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Tab)
            {
                if (e.OriginalSource is not TextBox)
                {
                    toggleLivePreviewAction?.Invoke();
                    e.Handled = true;
                }
            }
        };

        try
        {
            BuildUi();
        }
        catch (Exception uiEx)
        {
            LoadErrorText = BuildErrorText(uiEx, descriptor);
            BuildErrorUi();
        }
    }

    private Action? toggleLivePreviewAction;

    private void OnThreadFilterMessage(ref MSG msg, ref bool handled)
    {
        if (handled) return;
        // WM_KEYDOWN = 0x0100, VK_TAB = 0x09
        if (msg.message == 0x0100 && (int)msg.wParam == 0x09)
        {
            if (FocusManager.GetFocusedElement(this) is not TextBox)
            {
                Dispatcher.InvokeAsync(() => toggleLivePreviewAction?.Invoke());
                handled = true;
            }
        }
    }

    /// <summary>Aktueller Plugin-State – wird beim OK-Klick gesichert, bevor das Plugin disposed wird.</summary>
    public byte[]? ResultState { get; private set; }

    /// <summary>Live-Vorschau: MainWindow bekommt das laufende Plugin-Objekt, das Muster, optionale Custom-Noten und das Tempo.</summary>
    public event Action<Vst3Plugin?, InstrumentPattern, string?, double>? LivePreviewRequested;

    /// <summary>Live-Vorschau für Multi-Out-Instrumente (z. B. Groove Agent), die über MultiOutSession gerendert werden.</summary>
    public event Action<float[], int>? LiveSamplesPreviewRequested;

    /// <summary>Lautstärkeänderung für die Live-Vorschau.</summary>
    public event Action<float>? LiveVolumeChanged;

    public event Func<ISampleProvider?, bool>? InteractivePreviewRequested;

    private void StopInteractive()
    {
        var current = interactivePreview;
        interactivePreview = null;
        if (current is null) return;
        try { InteractivePreviewRequested?.Invoke(null); }
        finally { current.Dispose(); }
    }

    private void StartInteractive()
    {
        if (closing || directPlayBox?.IsChecked != true || interactivePreview is not null) return;
        try
        {
            if (InteractivePreviewRequested is null) return;
            IMidiInstrument instrument = plugin is not null ? new Vst3MidiInstrument(plugin)
                : multiOutSession!.CreateLiveInstrument(sampleRate, currentBpm);
            interactivePreview = new InteractiveVstPreview(instrument, Dispatcher, pluginAccess?.SyncGate);
            interactivePreview.Volume = interactiveVolume;
            interactivePreview.Failed += ex =>
            {
                StopInteractive();
                if (playStatus is not null) playStatus.Text = UiLocalization.Format("VstPluginDialog_PlaybackStopped", ex.Message);
            };
            if (InteractivePreviewRequested.Invoke(interactivePreview) != true)
                throw new InvalidOperationException(UiLocalization.GetResource("VstPluginDialog_AudioOutputCouldNot"));
            SetMidiInput();
        }
        catch (Exception ex)
        {
            StopInteractive();
            if (playStatus is not null) playStatus.Text = UiLocalization.Format("VstPluginDialog_NotReadyPlay", ex.Message);
        }
    }

    private void SetMidiInput()
    {
        try
        {
            int? device = (midiDevices?.SelectedItem as ComboBoxItem)?.Tag as int?;
            interactivePreview?.SetInput(device);
            if (playStatus is not null) playStatus.Text = interactivePreview is null
                ? UiLocalization.GetResource("VstPluginDialog_PlayDisabled")
                : device.HasValue
                    ? UiLocalization.GetResource("VstPluginDialog_ReadyMIDIKeyboardPlugin")
                    : UiLocalization.GetResource("VstPluginDialog_ReadyPluginKeysNo");
        }
        catch (Exception ex)
        {
            if (playStatus is not null) playStatus.Text = UiLocalization.Format("VstPluginDialog_MIDIInputUnavailablePlugin", ex.Message);
        }
    }

    private void RefreshMidiInputs()
    {
        if (midiDevices is null) return;
        // Reset first so a removed device cannot leave held notes in the instrument.
        try { interactivePreview?.SetInput(null); }
        catch (Exception ex) { if (playStatus is not null) playStatus.Text = UiLocalization.Format("VstPluginDialog_MIDIRelease", ex.Message); }
        midiDevices.Items.Clear();
        try
        {
            for (int i = 0; i < MidiIn.NumberOfDevices; i++)
                midiDevices.Items.Add(new ComboBoxItem { Content = MidiIn.DeviceInfo(i).ProductName, Tag = i });
        }
        catch (Exception ex) { if (playStatus is not null) playStatus.Text = UiLocalization.Format("VstPluginDialog_MIDIDeviceList", ex.Message); }
        midiDevices.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_NoMIDIKeyboard") });
        midiDevices.SelectedIndex = preferredMidiDevice.HasValue
            ? midiDevices.Items.OfType<ComboBoxItem>().ToList().FindIndex(item => Equals(item.Tag, preferredMidiDevice.Value)) : 0;
        if (midiDevices.SelectedIndex < 0) midiDevices.SelectedIndex = midiDevices.Items.Count - 1;
    }

    /// <summary>Baut eine vollständige Fehlerausgabe aus der Exception-Kette (inkl. InnerException + StackTrace).</summary>
    private static string BuildErrorText(Exception ex, Vst3PluginDescriptorBase descriptor)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"VST3-Plugin konnte nicht geladen werden: {descriptor.Name}");
        sb.AppendLine($"Pfad:        {descriptor.Path}");
        sb.AppendLine($"ClassInfo:   {descriptor.ClassInfo}");
        sb.AppendLine();

        var current = ex;
        int depth = 0;
        while (current != null)
        {
            if (depth > 0) sb.AppendLine("--- Innere Exception ---");
            sb.AppendLine($"Typ:        {current.GetType().FullName}");
            sb.AppendLine($"Nachricht:  {current.Message}");
            sb.AppendLine($"Source:     {current.Source}");
            if (!string.IsNullOrWhiteSpace(current.StackTrace))
                sb.AppendLine($"StackTrace:\n{current.StackTrace}");
            if (current.Data?.Count > 0)
            {
                sb.AppendLine("Data:");
                foreach (System.Collections.DictionaryEntry entry in current.Data)
                    sb.AppendLine($"  {entry.Key}: {entry.Value}");
            }
            current = current.InnerException;
            depth++;
        }

        sb.AppendLine();
        sb.AppendLine("--- Geladene VST3-relevante Module im Prozess ---");
        try
        {
            var vstDlls = System.Diagnostics.Process.GetCurrentProcess().Modules
                .OfType<System.Diagnostics.ProcessModule>()
                .Where(m => m.ModuleName?.IndexOf("vst", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            m.ModuleName?.IndexOf("naudio", StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(m => m.ModuleName, StringComparer.OrdinalIgnoreCase);
            foreach (var m in vstDlls)
                sb.AppendLine($"{m.ModuleName}  @ {m.FileName}");
            if (!vstDlls.Any())
                sb.AppendLine("(keine vst/naudio-Module im Prozess geladen)");
        }
        catch (Exception loadEx)
        {
            sb.AppendLine($"Modulauflistung fehlgeschlagen: {loadEx.Message}");
        }

        sb.AppendLine();
        sb.AppendLine("Tipp: Kopieren Sie diesen Text und senden Sie ihn zur Fehleranalyse.");
        return sb.ToString();
    }

    internal static FrameworkElement CreatePreviewControls(WrapPanel toolbar, bool isInstrument, bool isEditingTrack, Brush foreground)
    {
        // Effects use the toolbar directly. Assigning it to an unused Expander
        // first would already give it a logical parent and prevent that.
        if (!isInstrument) return toolbar;
        return new Expander
        {
            Header = UiLocalization.GetResource("VstPluginDialog_NotePatternsRendering"),
            Content = toolbar,
            IsExpanded = !isEditingTrack,
            Margin = new Thickness(0, 6, 0, 0),
            Foreground = foreground,
            Tag = "instrument-patterns"
        };
    }

    private void BuildUi()
    {
        // Fehlerfall: Zeige den Debug-Text statt des Plugin-UI
        if (LoadErrorText != null)
        {
            BuildErrorUi();
            return;
        }

        // Striktes B: Momentaufnahmen aller nativen Lese-Zugriffe über den Plugin-Thread.
        // Die UI baut ihre Kontrollen aus den Snapshots, statt live native APIs zu lesen.
        // (Konstruktor-Phase: der Plugin-Thread ist idle, sync-wait ist sofort fertig.)
        List<ParamSnapshot>? paramSnapshots = null;
        ProgramSnapshot? programSnapshot = null;
        if (pluginAccess is not null && plugin is not null)
        {
            paramSnapshots = pluginAccess.Post(() => plugin.Parameters
                .Select(p => new ParamSnapshot(p, p.Title, p.StepCount, p.IsHidden, p.NormalizedValue, p.DisplayValue))
                .ToList()).GetAwaiter().GetResult();
            programSnapshot = pluginAccess.Post(() => new ProgramSnapshot(
                plugin.ProgramLists.Count > 0 ? plugin.ProgramLists[0].Programs.ToList() : new List<string>(),
                plugin.CurrentProgram)).GetAwaiter().GetResult();
        }

        var scale = 1.0;
        if (PresentationSource.FromVisual(this) is HwndSource source)
            scale = source.CompositionTarget.TransformToDevice.M11;

        var isInstrument = descriptor is Vst3InstrumentDescriptor;

        var screenW = SystemParameters.WorkArea.Width;
        var screenH = SystemParameters.WorkArea.Height;
        if (multiOutSession != null && multiOutSession.HasView)
        {
            var vSize = multiOutSession.GetViewSize();
            Width = Math.Min(screenW * 0.95, Math.Max(840, vSize.Width * scale + 40));
            Height = Math.Min(screenH * 0.95, Math.Max(600, vSize.Height * scale + 150));
        }
        else if (multiOutSession != null)
        {
            Width = Math.Min(screenW * 0.85, 960);
            Height = Math.Min(screenH * 0.85, 340);
        }
        else if (view != null)
        {
            var vSize = view.GetSize();
            Width = Math.Min(screenW * 0.95, Math.Max(840, vSize.Width * scale + 40));
            Height = Math.Min(screenH * 0.95, Math.Max(600, vSize.Height * scale + 150));
        }
        else
        {
            Width = Math.Min(screenW * 0.85, 880);
            Height = Math.Min(screenH * 0.85, 600);
        }

        // Top Toolbar & Header in markantem Kontrast-Container (hebt sich klar vom VST-Fenster ab)
        var topBorder = new Border
        {
            Background = (Brush)Application.Current.FindResource("Panel"),
            BorderBrush = (Brush)Application.Current.FindResource("Line"),
            BorderThickness = new Thickness(0, 0, 0, 2),
            Padding = new Thickness(12, 8, 12, 8)
        };

        var topStack = new StackPanel();
        topBorder.Child = topStack;

        var headerText = new TextBlock
        {
            Text = isInstrument
                ? UiLocalization.Format("VstPluginDialog_Instrument", descriptor.DisplayName)
                : UiLocalization.Format("VstPluginDialog_ApplySelectionEntireClip", descriptor.DisplayName),
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)Application.Current.FindResource("Text"),
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 8)
        };
        topStack.Children.Add(headerText);

        var toolbar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        var patternSection = CreatePreviewControls(toolbar, isInstrument, isEditingTrack, Foreground);
        topStack.Children.Add(patternSection);
        var footerActions = new StackPanel { Orientation = Orientation.Horizontal };
        var footer = new DockPanel { LastChildFill = true, Margin = new Thickness(12, 8, 12, 8) };
        var footerBorder = new Border
        {
            Background = (Brush)Application.Current.FindResource("Panel"),
            BorderBrush = (Brush)Application.Current.FindResource("Line"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = footer
        };

        // Plugin UI-Bereich
        var mainGrid = new Grid();

        if (view != null)
        {
            // Bei nativer Oberfläche keine doppelten Parameter anzeigen – VST füllt den gesamten Dialog
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            editorHost = new VstEditorHost(view, scale);
            var host = editorHost;
            var viewSize = view.GetSize();
            host.Width = viewSize.Width * scale;
            host.Height = viewSize.Height * scale;
            host.MinWidth = viewSize.Width * scale;
            host.MinHeight = viewSize.Height * scale;

            var hostScroll = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = host
            };
            Grid.SetColumn(hostScroll, 0);
            mainGrid.Children.Add(hostScroll);
        }
        else if (multiOutSession != null && multiOutSession.HasView)
        {
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            editorHost = new VstEditorHost(multiOutSession, scale);
            var host = editorHost;
            var viewSize = multiOutSession.GetViewSize();
            host.Width = viewSize.Width * scale;
            host.Height = viewSize.Height * scale;
            host.MinWidth = viewSize.Width * scale;
            host.MinHeight = viewSize.Height * scale;

            var hostScroll = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = host
            };
            Grid.SetColumn(hostScroll, 0);
            mainGrid.Children.Add(hostScroll);
        }
        else if (multiOutSession != null)
        {
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var infoCard = new Border
            {
                Margin = new Thickness(18),
                Padding = new Thickness(16),
                Background = (Brush)Application.Current.FindResource("WaveSurface"),
                BorderBrush = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Child = new TextBlock
                {
                    Text = $"Multi-Output-Bus VST3-Instrument erkannt ({multiOutSession.OutBusCount} Ausgangsbusse: {string.Join(", ", multiOutSession.BusNames.Take(6))}{(multiOutSession.BusNames.Count > 6 ? ", …" : "")}).\n\n" +
                           "Das Plugin stellt keine separate Editor-View bereit, aber Offline-Rendering & Multitrack-Einfügen über die obere Toolbar sind aktiv.",
                    Foreground = Foreground,
                    FontSize = 13,
                    TextWrapping = TextWrapping.Wrap
                }
            };
            Grid.SetColumn(infoCard, 0);
            mainGrid.Children.Add(infoCard);
        }
        else
        {
            // Nur wenn das Plugin keine native Oberfläche besitzt: Drehregler-Sektion rechts anzeigen
            var paramCol = new ColumnDefinition { Width = new GridLength(320), MinWidth = 240 };
            var splitterCol = new ColumnDefinition { Width = GridLength.Auto };
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            mainGrid.ColumnDefinitions.Add(splitterCol);
            mainGrid.ColumnDefinitions.Add(paramCol);

            var noViewText = new TextBlock
            {
                Text = UiLocalization.GetResource("VstPluginDialog_ThisPluginDoesNot"),
                Foreground = Application.Current.TryFindResource("Muted") as Brush ?? Brushes.Gray,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(20)
            };
            Grid.SetColumn(noViewText, 0);
            mainGrid.Children.Add(noViewText);

            var separator = new GridSplitter { Width = 4, HorizontalAlignment = HorizontalAlignment.Center, Background = Application.Current.TryFindResource("Line") as Brush ?? Brushes.Gray };
            Grid.SetColumn(separator, 1);
            mainGrid.Children.Add(separator);

            var paramPanel = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Margin = new Thickness(8, 0, 0, 0)
            };
            var paramWrap = new WrapPanel { Orientation = Orientation.Horizontal };
            paramPanel.Content = paramWrap;
            Grid.SetColumn(paramPanel, 2);
            mainGrid.Children.Add(paramPanel);

            if (paramSnapshots is not null)
            {
                foreach (var snapshot in paramSnapshots)
                {
                    if (snapshot.IsHidden) continue;
                    AddParameterCard(paramWrap, snapshot);
                }
            }
        }

        // Toolbar-Steuerelemente
        if (isInstrument && (plugin != null || multiOutSession != null))
        {
            var playBar = new WrapPanel { Margin = new Thickness(0, 4, 0, 6) };
            topStack.Children.Insert(topStack.Children.IndexOf(patternSection), playBar);
            directPlayBox = new CheckBox
            {
                Content = UiLocalization.GetResource("VstPluginDialog_PreviewMIDI"),
                IsChecked = true,
                Foreground = Foreground,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0),
                ToolTip = UiLocalization.GetResource("VstPluginDialog_LivePreviewAuditioningSounds")
            };
            midiDevices = new ComboBox { MinWidth = 180, MaxWidth = 300, Margin = new Thickness(0, 0, 6, 0) };
            var refreshMidi = new Button { Content = "↻ MIDI", Margin = new Thickness(0, 0, 6, 0) };
            var panic = new Button { Content = UiLocalization.GetResource("VstPluginDialog_AllNotesOff"), Margin = new Thickness(0, 0, 6, 0) };
            playStatus = new TextBlock { Foreground = (Brush)Application.Current.FindResource("Muted"), Text = UiLocalization.GetResource("VstPluginDialog_PreparingInstrument"), TextWrapping = TextWrapping.Wrap };
            playBar.Children.Add(directPlayBox); playBar.Children.Add(midiDevices);
            playBar.Children.Add(refreshMidi); playBar.Children.Add(panic);
            topStack.Children.Insert(topStack.Children.IndexOf(patternSection), playStatus);
            RefreshMidiInputs();
            midiDevices.SelectionChanged += (_, _) => SetMidiInput();
            refreshMidi.Click += (_, _) => RefreshMidiInputs();
            Loaded += (_, _) => StartInteractive();
            var patternLabel = new TextBlock
            {
                Text = UiLocalization.GetResource("VstPluginDialog_Pattern"),
                Foreground = Foreground,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };

            var patternCombo = new ComboBox
            {
                MinWidth = 230,
                Height = 32,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };

            // Notenmuster-Kategorien
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_DrumsHouseDisco2"), Tag = InstrumentPattern.DrumHouse124Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_DrumsItaloDisco2"), Tag = InstrumentPattern.DrumItalo120Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_DrumsTechno16thHi"), Tag = InstrumentPattern.DrumTechno130Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_DrumsHipHopBoom"), Tag = InstrumentPattern.DrumHipHop90Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_BasslineGroove4Bars"), Tag = InstrumentPattern.Bassline120Bpm, IsSelected = true });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_HouseEDMBass4"), Tag = InstrumentPattern.HouseBass124Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_Acid303Groove2"), Tag = InstrumentPattern.AcidBass130Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_WalkingBassJazz4"), Tag = InstrumentPattern.WalkingBass110Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_Item808SubBass4"), Tag = InstrumentPattern.Sub808Bass });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_PopChordsAmF"), Tag = InstrumentPattern.ChordProgressionPop });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_RetroSynthwaveDmBb"), Tag = InstrumentPattern.ChordProgressionRetro });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_JazzChordsDm7G7"), Tag = InstrumentPattern.ChordProgressionJazz });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_NeoSoulFmaj7Em7"), Tag = InstrumentPattern.ChordProgressionSoul });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_EDMSuperSawStabs4"), Tag = InstrumentPattern.EdmSawStabs });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_ChordCMajor2"), Tag = InstrumentPattern.ChordCMajor });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_ChordMinor2Bars"), Tag = InstrumentPattern.ChordAMinor });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_ClassicArpeggio2Bars"), Tag = InstrumentPattern.Arpeggio120Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_TranceUpliftingArp4"), Tag = InstrumentPattern.TranceArp136Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_PluckMelody2Bars"), Tag = InstrumentPattern.PluckMelody120Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_LeadHookline2Bars"), Tag = InstrumentPattern.LeadHookline120Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_PentatonicRiff2Bars"), Tag = InstrumentPattern.PentatonicRiff });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_OctaveTestC1C5"), Tag = InstrumentPattern.OctaveRangeTest });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_SingleNoteC1Sub"), Tag = InstrumentPattern.NoteC1Sub });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_SingleNoteC2Bass"), Tag = InstrumentPattern.NoteC2Bass });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_SingleNoteC3Mid"), Tag = InstrumentPattern.NoteC3Mid });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_SingleNoteC4High"), Tag = InstrumentPattern.NoteC4High });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_SingleNoteC5Lead"), Tag = InstrumentPattern.NoteC5Lead });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("VstPluginDialog_CustomNotePatternEnter"), Tag = InstrumentPattern.CustomNotes });

            var effectivePattern = initialPattern ?? (!string.IsNullOrWhiteSpace(initialCustomNotes) ? InstrumentPattern.CustomNotes : (InstrumentPattern?)null);
            if (effectivePattern.HasValue)
            {
                foreach (ComboBoxItem item in patternCombo.Items)
                {
                    if (item.Tag is InstrumentPattern p && p == effectivePattern.Value)
                    {
                        item.IsSelected = true;
                        break;
                    }
                }
            }
            else if (patternCombo.Items.Count > 0)
            {
                patternCombo.SelectedIndex = 0;
            }

            InstrumentPattern GetSelectedPattern()
            {
                if (patternCombo.SelectedItem is ComboBoxItem item && item.Tag is InstrumentPattern p) return p;
                return InstrumentPattern.Bassline120Bpm;
            }

            string GetPatternTitle()
            {
                return (patternCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Muster";
            }

            var customNotesBox = new TextBox
            {
                Width = 230,
                Height = 32,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Background = (Brush)Application.Current.FindResource("WaveSurface"),
                Foreground = Foreground,
                BorderBrush = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
                Text = !string.IsNullOrWhiteSpace(initialCustomNotes) ? initialCustomNotes : "Am F C G",
                ToolTip = UiLocalization.GetResource("VstPluginDialog_EnterNoteNamesE"),
                Visibility = effectivePattern == InstrumentPattern.CustomNotes ? Visibility.Visible : Visibility.Collapsed
            };

            var bpmLabel = new TextBlock
            {
                Text = "BPM:",
                Foreground = Foreground,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 4, 0)
            };

            var minusBpm = new Button
            {
                Content = "−",
                Width = 22,
                Padding = new Thickness(0),
                Height = 28,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                Background = (Brush)Application.Current.FindResource("Raised"),
                Foreground = Foreground,
                BorderBrush = (Brush)Application.Current.FindResource("Line"),
                Margin = new Thickness(0, 0, 2, 0),
                ToolTip = UiLocalization.GetResource("VstPluginDialog_DecreaseTempoBy1")
            };

            var bpmBox = new TextBox
            {
                Text = Math.Round(currentBpm).ToString(),
                Width = 44,
                Height = 28,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Background = (Brush)Application.Current.FindResource("WaveSurface"),
                Foreground = Foreground,
                BorderBrush = (Brush)Application.Current.FindResource("Line"),
                Margin = new Thickness(0, 0, 2, 0),
                ToolTip = UiLocalization.GetResource("VstPluginDialog_EnterCustomTempoBPM")
            };

            var plusBpm = new Button
            {
                Content = "+",
                Width = 22,
                Padding = new Thickness(0),
                Height = 28,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                Background = (Brush)Application.Current.FindResource("Raised"),
                Foreground = Foreground,
                BorderBrush = (Brush)Application.Current.FindResource("Line"),
                Margin = new Thickness(0, 0, 4, 0),
                ToolTip = UiLocalization.GetResource("VstPluginDialog_IncreaseTempoBy1")
            };

            var syncBpmBtn = new Button
            {
                Content = UiLocalization.Format("VstPluginDialog_ProjectBPM", Math.Round(projectBpm)),
                Height = 28,
                VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(8, 0, 8, 0),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Background = (Brush)Application.Current.FindResource("Raised"),
                Foreground = Foreground,
                BorderBrush = (Brush)Application.Current.FindResource("Line"),
                Margin = new Thickness(0, 0, 8, 0),
                ToolTip = UiLocalization.Format("VstPluginDialog_SyncTempoCurrentMultitrack", Math.Round(projectBpm))
            };

            bool isLivePlaying = false;
            Action<bool>? setLiveBtnState = null;

            void TriggerLivePreview() => UiAsyncRunner.FireAndForget(TriggerLivePreviewAsync, nameof(TriggerLivePreview), this);

            async Task TriggerLivePreviewAsync()
            {
                StopInteractive();
                if (playStatus is not null) playStatus.Text = UiLocalization.GetResource("VstPluginDialog_PatternPreviewActiveStop");
                if (plugin != null)
                {
                    LivePreviewRequested?.Invoke(plugin, GetSelectedPattern(), customNotesBox.Text, currentBpm);
                    return;
                }
                if (multiOutSession != null)
                {
                    var pat = GetSelectedPattern();
                    var previewNotes = pat == InstrumentPattern.CustomNotes
                        ? Vst3OfflineRenderer.ParseCustomNotes(customNotesBox.Text, currentBpm, out var dur)
                        : Vst3OfflineRenderer.GetPatternNotes(pat, currentBpm, out dur);
                    var previewSamples = multiOutSession.Render(sampleRate, currentBpm, previewNotes, dur + 0.5f);
                    if (previewSamples.Length > 0 && previewSamples.Max(Math.Abs) < 1e-6f)
                    {
                        await System.Threading.Tasks.Task.Delay(150);
                        previewSamples = multiOutSession.Render(sampleRate, currentBpm, previewNotes, dur + 0.5f);
                    }
                    if (previewSamples.Length > 0 && previewSamples.Max(Math.Abs) < 1e-6f)
                    {
                        setLiveBtnState?.Invoke(false);
                        AppDialog.ShowInfo(this, UiLocalization.GetResource("VstPluginDialog_NoAudibleOutputSent"), UiLocalization.GetResource("VstPluginDialog_Preview"));
                        return;
                    }
                    LiveSamplesPreviewRequested?.Invoke(previewSamples, sampleRate);
                }
            }

            void SetBpm(double newBpm)
            {
                newBpm = Math.Clamp(Math.Round(newBpm), 30, 300);
                currentBpm = newBpm;
                bpmBox.Text = newBpm.ToString();
                if (isLivePlaying)
                {
                    TriggerLivePreview();
                }
            }

            minusBpm.Click += (_, _) => SetBpm(currentBpm - 1);
            plusBpm.Click += (_, _) => SetBpm(currentBpm + 1);
            syncBpmBtn.Click += (_, _) => SetBpm(projectBpm);
            bpmBox.LostFocus += (_, _) =>
            {
                if (double.TryParse(bpmBox.Text, out var parsed)) SetBpm(parsed);
                else bpmBox.Text = Math.Round(currentBpm).ToString();
            };
            bpmBox.KeyDown += (_, ke) =>
            {
                if (ke.Key == Key.Enter)
                {
                    if (double.TryParse(bpmBox.Text, out var parsed)) SetBpm(parsed);
                    ke.Handled = true;
                }
            };

            var liveBtn = new Button
            {
                Content = UiLocalization.GetResource("VstPluginDialog_Preview_2"),
                MinWidth = 110,
                Height = 32,
                Margin = new Thickness(0, 0, 8, 0),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Background = new SolidColorBrush(Color.FromRgb(16, 185, 129)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(52, 211, 153)),
                ToolTip = UiLocalization.GetResource("VstPluginDialog_PlaysNotePatternLive")
            };

            var volLabel = new TextBlock
            {
                Text = UiLocalization.GetResource("VstPluginDialog_Volume"),
                Foreground = Foreground,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 4, 0)
            };
            var volSlider = new Slider
            {
                Minimum = 20,
                Maximum = 250,
                Value = 100,
                Width = 70,
                Height = 22,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0),
                ToolTip = UiLocalization.GetResource("VstPluginDialog_PreviewVolume20250")
            };
            var volText = new TextBlock
            {
                Text = "100%",
                Foreground = new SolidColorBrush(Color.FromRgb(156, 163, 175)),
                FontSize = 11,
                Width = 38,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            volSlider.ValueChanged += (_, _) =>
            {
                var pct = (int)volSlider.Value;
                volText.Text = $"{pct}%";
                LiveVolumeChanged?.Invoke((float)(volSlider.Value / 100.0));
                interactiveVolume = (float)(volSlider.Value / 100.0);
                if (interactivePreview is not null) interactivePreview.Volume = interactiveVolume;
            };

            void UpdateLiveButton(bool playing)
            {
                isLivePlaying = playing;
                if (playing)
                {
                    liveBtn.Content = UiLocalization.GetResource("VstPluginDialog_Stop");
                    liveBtn.Background = new SolidColorBrush(Color.FromRgb(220, 38, 38));
                    liveBtn.BorderBrush = new SolidColorBrush(Color.FromRgb(248, 113, 113));
                }
                else
                {
                    liveBtn.Content = UiLocalization.GetResource("VstPluginDialog_Preview_2");
                    liveBtn.Background = new SolidColorBrush(Color.FromRgb(16, 185, 129));
                    liveBtn.BorderBrush = new SolidColorBrush(Color.FromRgb(52, 211, 153));
                }
            }

            void ToggleLivePreview()
            {
                if (isLivePlaying)
                {
                    UpdateLiveButton(false);
                    LivePreviewRequested?.Invoke(null, GetSelectedPattern(), customNotesBox.Text, currentBpm);
                    StartInteractive();
                }
                else
                {
                    UpdateLiveButton(true);
                    SelectedPattern = GetSelectedPattern();
                    SelectedCustomNotes = customNotesBox.Text;
                    SelectedPatternName = $"{GetPatternTitle()} ({Math.Round(currentBpm)} BPM)";
                    TriggerLivePreview();
                }
            }

            toggleLivePreviewAction = ToggleLivePreview;
            panic.Click += (_, _) =>
            {
                if (isLivePlaying)
                {
                    UpdateLiveButton(false);
                    LivePreviewRequested?.Invoke(null, GetSelectedPattern(), null, currentBpm);
                    StartInteractive();
                }
                interactivePreview?.Panic();
            };
            directPlayBox.Checked += (_, _) =>
            {
                UpdateLiveButton(false);
                LivePreviewRequested?.Invoke(null, GetSelectedPattern(), null, currentBpm);
                StartInteractive();
            };
            directPlayBox.Unchecked += (_, _) => { StopInteractive(); if (playStatus is not null) playStatus.Text = UiLocalization.GetResource("VstPluginDialog_PlayDisabled"); };
            setLiveBtnState = UpdateLiveButton;
            if (plugin == null && multiOutSession == null)
            {
                liveBtn.IsEnabled = false;
                liveBtn.Opacity = 0.45;
            }
            liveBtn.Click += (_, _) => ToggleLivePreview();

            patternCombo.SelectionChanged += (_, _) =>
            {
                var isCustom = GetSelectedPattern() == InstrumentPattern.CustomNotes;
                customNotesBox.Visibility = isCustom ? Visibility.Visible : Visibility.Collapsed;
                SelectedPattern = GetSelectedPattern();
                SelectedPatternName = $"{GetPatternTitle()} ({Math.Round(currentBpm)} BPM)";
                if (isLivePlaying)
                {
                    LivePreviewRequested?.Invoke(plugin, GetSelectedPattern(), customNotesBox.Text, currentBpm);
                }
            };

            customNotesBox.LostFocus += (_, _) =>
            {
                SelectedCustomNotes = customNotesBox.Text;
                if (isLivePlaying && GetSelectedPattern() == InstrumentPattern.CustomNotes)
                {
                    LivePreviewRequested?.Invoke(plugin, GetSelectedPattern(), customNotesBox.Text, currentBpm);
                }
            };

            var multitrackBtn = new Button
            {
                Content = isEditingTrack ? UiLocalization.GetResource("VstPluginDialog_ApplyPatternAsClip") : UiLocalization.GetResource("VstPluginDialog_InsertPatternIntoMultitrack"),
                MinWidth = isEditingTrack ? 185 : 195,
                Height = 32,
                Margin = new Thickness(0, 0, 8, 0),
                Padding = new Thickness(14, 0, 14, 0),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Background = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(96, 165, 250)),
                ToolTip = isEditingTrack
                    ? UiLocalization.GetResource("VstPluginDialog_RendersUpdatedSoundUpdates")
                    : UiLocalization.GetResource("VstPluginDialog_RendersSelectedPatternAdds")
            };
            float[] RenderInstrumentSelection(InstrumentPattern pat)
            {
                if (plugin != null)
                {
                    if (pat == InstrumentPattern.CustomNotes)
                    {
                        var notes = Vst3OfflineRenderer.ParseCustomNotes(customNotesBox.Text, currentBpm, out var duration);
                        return Vst3OfflineRenderer.RenderInstrumentNotes(plugin, sampleRate, notes, duration);
                    }
                    return Vst3OfflineRenderer.RenderInstrumentPattern(plugin, sampleRate, pat, currentBpm);
                }

                var targetNotes = pat == InstrumentPattern.CustomNotes
                    ? Vst3OfflineRenderer.ParseCustomNotes(customNotesBox.Text, currentBpm, out var dur)
                    : Vst3OfflineRenderer.GetPatternNotes(pat, currentBpm, out dur);
                return multiOutSession!.Render(sampleRate, currentBpm, targetNotes, dur + 1.0f);
            }

            // Offline-Render über den Plugin-Thread unter dem SyncGate: serialisiert
            // mit allen anderen Pfaden auf derselben Instanz und blockiert die UI nicht.
            Task<float[]> RenderInstrumentSelectionAsync(InstrumentPattern pat)
            {
                if (pluginAccess is not null && plugin is not null)
                    return pluginAccess.Post(() => RenderInstrumentSelection(pat));
                return Task.FromResult(RenderInstrumentSelection(pat));
            }

            multitrackBtn.Click += async (_, _) =>
            {
                try
                {
                    StopInteractive();
                    UpdateLiveButton(false);
                    LivePreviewRequested?.Invoke(null, GetSelectedPattern(), null, currentBpm);
                    await System.Threading.Tasks.Task.Delay(30);

                    var pat = GetSelectedPattern();
                    SelectedPattern = pat;
                    SelectedCustomNotes = customNotesBox.Text;
                    SelectedPatternName = $"{GetPatternTitle()} ({Math.Round(currentBpm)} BPM)";
                    var samples = await RenderInstrumentSelectionAsync(pat);
                    if (samples.Length > 0 && samples.Max(Math.Abs) < 1e-6f)
                    {
                        var res = AppDialog.ConfirmYesNo(this, UiLocalization.GetResource("VstPluginDialog_MIDIPreviewSilentPlease"), null, MessageBoxImage.Warning);
                        if (res != MessageBoxResult.Yes) return;
                    }

                    RenderedAudio = AudioDocument.FromSamples(samples, 2, sampleRate, $"{descriptor.Name} - {SelectedPatternName}.wav");
                    InsertIntoMultitrack = !isEditingTrack;
                    UpdateExistingTrack = isEditingTrack;
                    ResultState = await CaptureInstrumentStateAsync() ?? currentState ?? initialState;
                    DialogResult = true;
                    Close();
                }
                catch (Exception ex)
                {
                    AppDialog.ShowError(this, UiLocalization.Format("VstPluginDialog_RenderingFailed", ex.Message), "VST3");
                }
            };

            var editViewBtn = new Button
            {
                Content = UiLocalization.GetResource("VstPluginDialog_OpenEditView"),
                MinWidth = 145,
                Height = 32,
                Margin = new Thickness(0, 0, 8, 0),
                Padding = new Thickness(12, 0, 12, 0),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Background = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                ToolTip = UiLocalization.GetResource("VstPluginDialog_RendersSelectedPatternOpens")
            };
            editViewBtn.Click += async (_, _) =>
            {
                try
                {
                    StopInteractive();
                    UpdateLiveButton(false);
                    LivePreviewRequested?.Invoke(null, GetSelectedPattern(), null, currentBpm);
                    await System.Threading.Tasks.Task.Delay(30);

                    var pat = GetSelectedPattern();
                    SelectedPattern = pat;
                    SelectedCustomNotes = customNotesBox.Text;
                    SelectedPatternName = $"{GetPatternTitle()} ({Math.Round(currentBpm)} BPM)";
                    var samples = await RenderInstrumentSelectionAsync(pat);
                    if (samples.Length > 0 && samples.Max(Math.Abs) < 1e-6f)
                    {
                        var res = MessageBox.Show(this, "Die MIDI-Vorschau bleibt stumm. Bitte geladenen Sound sowie MIDI-Port und Kanal im Instrument prüfen.\nTrotzdem als leeren Clip einfügen?", "WaveBench Pro", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                        if (res != MessageBoxResult.Yes) return;
                    }

                    RenderedAudio = AudioDocument.FromSamples(samples, 2, sampleRate, $"{descriptor.Name} - {SelectedPatternName}.wav");
                    InsertIntoMultitrack = false;
                    UpdateExistingTrack = false;
                    ResultState = await CaptureInstrumentStateAsync() ?? currentState ?? initialState;
                    DialogResult = true;
                    Close();
                }
                catch (Exception ex)
                {
                    AppDialog.ShowError(this, UiLocalization.Format("VstPluginDialog_RenderingFailed", ex.Message));
                }
            };

            if (programSnapshot is not null && programSnapshot.Programs.Count > 1)
            {
                var presetLabel = new TextBlock
                {
                    Text = UiLocalization.GetResource("VstPluginDialog_Sound"),
                    Foreground = Foreground,
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 4, 0)
                };
                var presetCombo = new ComboBox
                {
                    Width = 175,
                    Height = 30,
                    Margin = new Thickness(0, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    FontSize = 11,
                    ToolTip = UiLocalization.GetResource("VstPluginDialog_SwitchPluginPresetDirectly")
                };
                var programs = programSnapshot.Programs;
                for (var idx = 0; idx < programs.Count; idx++)
                {
                    var pName = string.IsNullOrWhiteSpace(programs[idx]) ? $"Preset {idx + 1}" : programs[idx];
                    presetCombo.Items.Add(new ComboBoxItem { Content = pName, Tag = idx });
                }
                if (programSnapshot.CurrentProgram >= 0 && programSnapshot.CurrentProgram < presetCombo.Items.Count)
                    presetCombo.SelectedIndex = programSnapshot.CurrentProgram;
                presetCombo.SelectionChanged += (_, _) =>
                {
                    if (presetCombo.SelectedItem is ComboBoxItem ci && ci.Tag is int progIdx && pluginAccess is not null)
                    {
                        // Programmwechsel auf dem Plugin-Thread unter dem SyncGate:
                        // nie konkurrierend zum Echtzeit-Read (vorher: lock(plugin)
                        // ausschloss den RT-Pfad nicht — echter nativer Race).
                        // (Increment 6: unerreichbare lock(plugin)-Rückfallebene entfernt —
                        // die Combo existiert nur bei vorhandenem pluginAccess.)
                        UiAsyncRunner.FireAndForget(() => pluginAccess.Post(() =>
                        {
                            try { plugin!.AllNotesOff(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.ProgramChange.AllNotesOff"); }
                            plugin!.SendProgramChange(progIdx, 0);
                        }), "VstPresetChange", this);
                    }
                };
                toolbar.Children.Add(presetLabel);
                toolbar.Children.Add(presetCombo);
            }

            toolbar.Children.Add(patternLabel);
            toolbar.Children.Add(patternCombo);
            toolbar.Children.Add(customNotesBox);
            toolbar.Children.Add(bpmLabel);
            toolbar.Children.Add(minusBpm);
            toolbar.Children.Add(bpmBox);
            toolbar.Children.Add(plusBpm);
            toolbar.Children.Add(syncBpmBtn);
            toolbar.Children.Add(liveBtn);
            toolbar.Children.Add(volLabel);
            toolbar.Children.Add(volSlider);
            toolbar.Children.Add(volText);
            toolbar.Children.Add(multitrackBtn);
            if (!isEditingTrack) toolbar.Children.Add(editViewBtn);
            if (plugin is not null)
            {
                var savePresetBtn = new Button
                {
                    Content = UiLocalization.GetResource("VstPluginDialog_SaveVstpreset"),
                    MinWidth = 135,
                    Height = 32,
                    Padding = new Thickness(12, 0, 12, 0),
                    Margin = new Thickness(0, 0, 8, 0),
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Background = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                    Foreground = Brushes.White,
                    BorderBrush = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                    ToolTip = UiLocalization.GetResource("VstPluginDialog_SavesCurrentPluginSound")
                };
                savePresetBtn.Click += async (_, _) =>
                {
                    try
                    {
                        var vendorSlug = SampleFactory.SanitizeSlug(descriptor.Vendor, "Vendor");
                        var pluginSlug = SampleFactory.SanitizeSlug(descriptor.Name, "Plugin");
                        // Der Button existiert nur bei vorhandenem pluginAccess (Increment 6:
                        // unerreichbare lock(plugin)-Rückfallebenen entfernt).
                        string? activeProgramName = pluginAccess is not null
                            ? await pluginAccess.Post(() =>
                                plugin!.ProgramLists.Count > 0 &&
                                plugin.CurrentProgram >= 0 &&
                                plugin.CurrentProgram < plugin.ProgramLists[0].Programs.Count
                                    ? plugin.ProgramLists[0].Programs[plugin.CurrentProgram]
                                    : null)
                            : null;
                        var presetSlug = !string.IsNullOrWhiteSpace(activeProgramName)
                            ? SampleFactory.SanitizeSlug(activeProgramName, "Preset")
                            : "Preset";
                        var presetDir = System.IO.Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                            "VST3 Presets",
                            vendorSlug,
                            pluginSlug);
                        System.IO.Directory.CreateDirectory(presetDir);
                        var dlg = new Microsoft.Win32.SaveFileDialog
                        {
                            Title = UiLocalization.GetResource("VstPluginDialog_SaveVST3Preset"),
                            Filter = "VST3 Preset (*.vstpreset)|*.vstpreset",
                            InitialDirectory = presetDir,
                            FileName = $"{pluginSlug}_{presetSlug}.vstpreset"
                        };
                        if (dlg.ShowDialog(this) != true) return;
                        if (pluginAccess is not null)
                            await pluginAccess.Post(() => plugin!.SavePreset(dlg.FileName));
                        AppDialog.ShowInfo(
                            this,
                            UiLocalization.Format("VstPluginDialog_PresetSaved", dlg.FileName),
                            descriptor.Name);
                    }
                    catch (Exception ex)
                    {
                        AppDialog.ShowWarning(this, ex.Message, descriptor.Name);
                    }
                };
                toolbar.Children.Add(savePresetBtn);
            }
            if (isEditingTrack) footerActions.Children.Add(new TextBlock
            {
                Text = UiLocalization.GetResource("VstPluginDialog_SoundPresetSavedTrack"),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Foreground,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12
            });
        }
        else
        {
            var liveBtn = new Button
            {
                Content = "Live ▶",
                MinWidth = 90,
                Height = 32,
                Margin = new Thickness(0, 0, 8, 0),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Background = new SolidColorBrush(Color.FromRgb(16, 185, 129)),
                Foreground = Brushes.White,
                ToolTip = UiLocalization.GetResource("VstPluginDialog_LoopsSelectionThroughPlugin")
            };
            liveBtn.Click += (_, _) => LivePreviewRequested?.Invoke(plugin, InstrumentPattern.Bassline120Bpm, null, currentBpm);

            var okBtn = new Button
            {
                Content = UiLocalization.GetResource("VstPluginDialog_Apply"),
                IsDefault = true,
                MinWidth = 95,
                Height = 32,
                Margin = new Thickness(0, 0, 8, 0),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Background = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                Foreground = Brushes.White
            };
            okBtn.Click += async (_, _) => { ResultState = await CaptureInstrumentStateAsync() ?? currentState ?? initialState; DialogResult = true; };
            toolbar.Children.Add(liveBtn);
            toolbar.Children.Add(okBtn);
        }

        var closeBtn = new Button
        {
            Content = isInstrument ? UiLocalization.GetResource("VstPluginDialog_Close") : UiLocalization.GetResource("VstPluginDialog_Cancel"),
            Tag = "plugin-close",
            IsCancel = true,
            MinWidth = 90,
            Height = 32,
            Margin = new Thickness(0, 0, 8, 0),
            Padding = new Thickness(12, 0, 12, 0),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Background = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(148, 163, 184))
        };
        closeBtn.Click += (_, _) => { LivePreviewRequested?.Invoke(null, InstrumentPattern.Bassline120Bpm, null, currentBpm); DialogResult = false; };
        toolbar.Children.Add(closeBtn);

        var outerGrid = new Grid();
        outerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        outerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(topBorder, 0);
        Grid.SetRow(mainGrid, 1);
        outerGrid.Children.Add(topBorder);
        outerGrid.Children.Add(mainGrid);
        Closed += (_, _) => { try { multiOutSession?.Dispose(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.Closed.DisposeMultiOut"); } };

        Content = outerGrid;
    }

    /// <summary>Zeigt den vollständigen Fehlertext in einer kopierbaren TextBox.</summary>
    private void BuildErrorUi()
    {
        var root = new DockPanel { Margin = new Thickness(12) };

        var header = new TextBlock
        {
            Text = "VST3-Plugin konnte nicht geladen werden – Debug-Informationen",
            FontWeight = FontWeights.Bold,
            Foreground = Application.Current.TryFindResource("Muted") as Brush ?? Brushes.Gray,
            Margin = new Thickness(0, 0, 0, 8)
        };
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);

        var textBox = new TextBox
        {
            Text = LoadErrorText,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 10,
            AcceptsReturn = true,
            Background = Application.Current.TryFindResource("Panel") as Brush ?? Brushes.DarkGray,
            Foreground = Application.Current.TryFindResource("Text") as Brush ?? Brushes.White,
            Height = 400
        };
        root.Children.Add(textBox);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        var okBtn = new Button { Content = "OK", IsDefault = true, MinWidth = 80, Margin = new Thickness(0, 0, 8, 0), FontSize = 13 };
        okBtn.Click += (_, _) => { DialogResult = true; };
        buttons.Children.Add(okBtn);
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);

        Content = root;
    }

    private void AddParameterCard(WrapPanel panel, ParamSnapshot snapshot)
    {
        var param = snapshot.Param;
        var card = new Border
        {
            Width = 84,
            Height = 74,
            Margin = new Thickness(3),
            Padding = new Thickness(2),
            Background = new SolidColorBrush(Color.FromRgb(21, 28, 35)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(42, 56, 69)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4)
        };

        if (snapshot.StepCount == 1)
        {
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var label = new TextBlock
            {
                Text = snapshot.Title,
                FontSize = 9.5,
                Foreground = new SolidColorBrush(Color.FromRgb(204, 214, 221)),
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = snapshot.Title,
                Margin = new Thickness(2, 0, 2, 4)
            };
            var toggle = new CheckBox
            {
                IsChecked = snapshot.NormalizedValue >= 0.5,
                Content = snapshot.NormalizedValue >= 0.5 ? "Ein" : "Aus",
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 2)
            };
            var valText = new TextBlock
            {
                Text = snapshot.DisplayValue,
                FontSize = 9.0,
                Foreground = new SolidColorBrush(Color.FromRgb(86, 182, 232)),
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(2, 4, 2, 0)
            };
            var changeSeq = 0;
            toggle.Click += (_, _) =>
            {
                toggle.Content = toggle.IsChecked == true ? "Ein" : "Aus";
                var seq = ++changeSeq;
                PostParamChange(param, toggle.IsChecked == true ? 1 : 0, display =>
                {
                    if (seq != changeSeq) return; // eine neuere Änderung hat Vorrang
                    valText.Text = display;
                });
                UpdateState();
            };
            stack.Children.Add(label);
            stack.Children.Add(toggle);
            stack.Children.Add(valText);
            card.Child = stack;
        }
        else
        {
            // Display-Text wird aus dem Readback-Kommando gespeist (Cache),
            // nicht mehr live vom UI-Thread aus der nativen API gelesen.
            var displayCache = snapshot.DisplayValue;
            var changeSeq = 0;
            RotaryKnob knob = null!;
            knob = new RotaryKnob(
                snapshot.Title,
                0, 1,
                snapshot.NormalizedValue,
                0.5,
                v =>
                {
                    var seq = ++changeSeq;
                    PostParamChange(param, v, display =>
                    {
                        if (seq != changeSeq) return; // eine neuere Änderung hat Vorrang
                        displayCache = display;
                        knob.InvalidateVisual();
                    });
                    UpdateState();
                },
                _ => displayCache)
            {
                IsStepped = snapshot.StepCount > 1 && snapshot.StepCount <= 12,
                StepCount = snapshot.StepCount
            };
            card.Child = knob;
        }

        panel.Children.Add(card);
    }

    /// <summary>
    /// Striktes B: Parameter-Set und Display-Readback als EIN Kommando auf dem
    /// Plugin-Thread (FIFO-geordnet mit dem State-Capture aus UpdateState).
    /// Die UI wird erst nach Abschluss über den Dispatcher aktualisiert und liest
    /// nie live native Parameter-APIs.
    /// </summary>
    private void PostParamChange(Vst3Parameter param, double value, Action<string> updateDisplay)
    {
        // Karten existieren nur bei vorhandenem pluginAccess (Increment 6: tote
        // Rückfallebene mit direktem nativen Zugriff entfernt).
        if (pluginAccess is null) return;
        UiAsyncRunner.FireAndForget(async () =>
        {
            var (_, display) = await pluginAccess.Post(() =>
            {
                param.NormalizedValue = value;
                return (param.NormalizedValue, param.DisplayValue);
            });
            _ = Dispatcher.InvokeAsync(() => updateDisplay(display));
        }, "VstParamChange", this);
    }

    private byte[]? CaptureInstrumentState()
    {
        byte[]? Capture() => plugin?.SaveState() ?? multiOutSession?.SaveState();
        return interactivePreview is { } preview ? preview.WithRenderGate(Capture) : Capture();
    }

    /// <summary>
    /// State-Capture über den Plugin-Thread unter dem gemeinsamen SyncGate —
    /// läuft damit nie konkurrierend zu einem laufenden Process (T4).
    /// </summary>
    private Task<byte[]?> CaptureInstrumentStateAsync()
    {
        if (pluginAccess is not null && plugin is not null)
            return pluginAccess.Post<byte[]?>(() => plugin.SaveState());
        return Task.FromResult(CaptureInstrumentState());
    }

    private void UpdateState()
    {
        if (pluginAccess is not null)
        {
            // Hot Path (Regler-Drehen): UI nicht blockieren; der Capture läuft
            // FIFO auf dem Plugin-Thread und aktualisiert currentState asynchron.
            UiAsyncRunner.FireAndForget(UpdateStateAsync, nameof(UpdateState), this);
            return;
        }
        currentState = CaptureInstrumentState();
    }

    private async Task UpdateStateAsync()
    {
        try { currentState = await CaptureInstrumentStateAsync(); }
        catch { /* Capture-Fehler darf die Regler-Interaktion nicht abbrechen. */ }
    }

    protected override void OnClosed(EventArgs e)
    {
        closing = true;
        if (ResultState is null)
            try { ResultState = CaptureInstrumentStateAsync().GetAwaiter().GetResult(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.CaptureState"); }
        try { StopInteractive(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.StopInteractive"); }
        toggleLivePreviewAction = null;
        ComponentDispatcher.ThreadFilterMessage -= OnThreadFilterMessage;
        // Zuerst die Live-Vorschau stoppen – sie läuft evtl. auf einem WasapiOut-Thread
        // durch DIESES Plugin und darf nicht auf einem disposed Plugin weiterlaufen.
        try { LivePreviewRequested?.Invoke(null, InstrumentPattern.Bassline120Bpm, null, currentBpm); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.StopLivePreview"); }
        // Reihenfolge gegen nativen Crash bei wiederholtem Öffnen:
        // 1) HwndHost explizit aufräumen, damit Child-HWNDs noch während geladenem DLL-Code zerstört werden.
        try { editorHost?.Dispose(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.DisposeEditorHost"); }
        editorHost = null;
        // 2) View vom HWND lösen und COM-Interfaces freigeben.
        try { view?.Detach(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.DetachView"); }
        try { view?.Dispose(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.DisposeView"); }
        view = null;
        // 3) Plugin disposen – über den Plugin-Thread unter dem SyncGate, damit kein
        //    Process mehr in Flight ist (NAudio synchronisiert Dispose nicht gegen
        //    ein laufendes Process, siehe docs/Vst3ThreadVerification.md T4).
        if (pluginAccess is not null && plugin is not null)
        {
            try { pluginAccess.Post(() => plugin.Dispose()).GetAwaiter().GetResult(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.DisposePluginAsync"); }
        }
        else
        {
            try { plugin?.Dispose(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.DisposePlugin"); }
        }
        plugin = null;
        try { pluginAccess?.Dispose(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.DisposeAccess"); }
        pluginAccess = null;
        try { multiOutSession?.Dispose(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.DisposeMultiOut"); }
        // 4) Modul verbleibt sicher im Vst3ModulePool (kein FreeLibrary während Prozesslaufzeit).
        module = null;
        base.OnClosed(e);
    }
}