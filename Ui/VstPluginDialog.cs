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

namespace WellenEditor;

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
    private VstEditorHost? editorHost;
    private readonly byte[]? initialState;
    private readonly List<Action> updaters = new();
    private byte[]? currentState;
    private bool updating;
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
                view = plugin.CreateView();
                initialState = plugin.SaveState();
                if (existingState != null && existingState.Length > 0)
                {
                    try { plugin.LoadState(existingState); } catch { }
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
            try { plugin?.Dispose(); } catch { }
            plugin = null; view = null; module = null;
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
            interactivePreview = new InteractiveVstPreview(instrument, Dispatcher);
            interactivePreview.Volume = interactiveVolume;
            interactivePreview.Failed += ex =>
            {
                StopInteractive();
                if (playStatus is not null) playStatus.Text = UiLocalization.T($"Spielen gestoppt: {ex.Message}", $"Playback stopped: {ex.Message}");
            };
            if (InteractivePreviewRequested.Invoke(interactivePreview) != true)
                throw new InvalidOperationException(UiLocalization.T("Audioausgabe konnte nicht gestartet werden.", "Audio output could not be started."));
            SetMidiInput();
        }
        catch (Exception ex)
        {
            StopInteractive();
            if (playStatus is not null) playStatus.Text = UiLocalization.T($"Nicht spielbereit: {ex.Message}", $"Not ready to play: {ex.Message}");
        }
    }

    private void SetMidiInput()
    {
        try
        {
            int? device = (midiDevices?.SelectedItem as ComboBoxItem)?.Tag as int?;
            interactivePreview?.SetInput(device);
            if (playStatus is not null) playStatus.Text = interactivePreview is null
                ? UiLocalization.T("Spielen ausgeschaltet", "Play disabled")
                : device.HasValue
                    ? UiLocalization.T("Spielbereit: MIDI-Keyboard und Plugin-Tasten", "Ready: MIDI keyboard and plugin keys")
                    : UiLocalization.T("Spielbereit: Plugin-Tasten (kein MIDI-Eingang)", "Ready: Plugin keys (no MIDI input)");
        }
        catch (Exception ex)
        {
            if (playStatus is not null) playStatus.Text = UiLocalization.T($"MIDI-Eingang nicht verfügbar: {ex.Message}. Plugin-Tasten bleiben nutzbar.", $"MIDI input unavailable: {ex.Message}. Plugin keys remain usable.");
        }
    }

    private void RefreshMidiInputs()
    {
        if (midiDevices is null) return;
        // Reset first so a removed device cannot leave held notes in the instrument.
        try { interactivePreview?.SetInput(null); }
        catch (Exception ex) { if (playStatus is not null) playStatus.Text = UiLocalization.T($"MIDI-Freigabe: {ex.Message}", $"MIDI release: {ex.Message}"); }
        midiDevices.Items.Clear();
        try
        {
            for (int i = 0; i < MidiIn.NumberOfDevices; i++)
                midiDevices.Items.Add(new ComboBoxItem { Content = MidiIn.DeviceInfo(i).ProductName, Tag = i });
        }
        catch (Exception ex) { if (playStatus is not null) playStatus.Text = UiLocalization.T($"MIDI-Geräteliste: {ex.Message}", $"MIDI device list: {ex.Message}"); }
        midiDevices.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Kein MIDI-Keyboard", "No MIDI keyboard") });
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
            Header = UiLocalization.T("Notenmuster und Rendern", "Note Patterns and Rendering"),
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
                ? UiLocalization.T($"{descriptor.DisplayName} · Instrument", $"{descriptor.DisplayName} · Instrument")
                : UiLocalization.T($"{descriptor.DisplayName} auf die Auswahl anwenden (ohne Auswahl auf gesamten Clip).", $"Apply {descriptor.DisplayName} to selection (or entire clip if no selection)."),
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
                Text = UiLocalization.T(
                    "Dieses Plugin stellt keine native Benutzeroberfläche bereit.\nDie Parameter können rechts mit den Drehreglern eingestellt werden.",
                    "This plugin does not provide a native UI.\nParameters can be adjusted using the knobs on the right."),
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

            if (plugin?.Parameters != null)
            {
                foreach (var param in plugin.Parameters)
                {
                    if (param.IsHidden) continue;
                    AddParameterCard(paramWrap, param);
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
                Content = UiLocalization.T("Vorhören (MIDI)", "Preview (MIDI)"),
                IsChecked = true,
                Foreground = Foreground,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0),
                ToolTip = UiLocalization.T("Live-Vorhören zum Sound-Auswählen über MIDI-Keyboard oder Plugin-Tasten.", "Live preview for auditioning sounds via MIDI keyboard or plugin keys.")
            };
            midiDevices = new ComboBox { MinWidth = 180, MaxWidth = 300, Margin = new Thickness(0, 0, 6, 0) };
            var refreshMidi = new Button { Content = "↻ MIDI", Margin = new Thickness(0, 0, 6, 0) };
            var panic = new Button { Content = UiLocalization.T("Alle Noten aus", "All Notes Off"), Margin = new Thickness(0, 0, 6, 0) };
            playStatus = new TextBlock { Foreground = (Brush)Application.Current.FindResource("Muted"), Text = UiLocalization.T("Instrument wird vorbereitet…", "Preparing instrument…"), TextWrapping = TextWrapping.Wrap };
            playBar.Children.Add(directPlayBox); playBar.Children.Add(midiDevices);
            playBar.Children.Add(refreshMidi); playBar.Children.Add(panic);
            topStack.Children.Insert(topStack.Children.IndexOf(patternSection), playStatus);
            RefreshMidiInputs();
            midiDevices.SelectionChanged += (_, _) => SetMidiInput();
            refreshMidi.Click += (_, _) => RefreshMidiInputs();
            Loaded += (_, _) => StartInteractive();
            var patternLabel = new TextBlock
            {
                Text = UiLocalization.T("Muster:", "Pattern:"),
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
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Drums: House / Disco (2 Takte)", "Drums: House / Disco (2 bars)"), Tag = InstrumentPattern.DrumHouse124Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Drums: Italo-Disco (2 Takte)", "Drums: Italo-Disco (2 bars)"), Tag = InstrumentPattern.DrumItalo120Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Drums: Techno / 16tel-HiHat (2 Takte)", "Drums: Techno / 16th Hi-Hat (2 bars)"), Tag = InstrumentPattern.DrumTechno130Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Drums: Hip-Hop / Boom-Bap (2 Takte)", "Drums: Hip-Hop / Boom-Bap (2 bars)"), Tag = InstrumentPattern.DrumHipHop90Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Basslauf Groove (4 Takte)", "Bassline Groove (4 bars)"), Tag = InstrumentPattern.Bassline120Bpm, IsSelected = true });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("House / EDM Bass (4 Takte)", "House / EDM Bass (4 bars)"), Tag = InstrumentPattern.HouseBass124Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Acid 303 Groove (2 Takte)", "Acid 303 Groove (2 bars)"), Tag = InstrumentPattern.AcidBass130Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Walking Bass Jazz (4 Takte)", "Walking Bass Jazz (4 bars)"), Tag = InstrumentPattern.WalkingBass110Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("808 Sub-Bass (4 Takte)", "808 Sub-Bass (4 bars)"), Tag = InstrumentPattern.Sub808Bass });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Pop-Akkordfolge: Am - F - C - G (4 Takte)", "Pop Chords: Am - F - C - G (4 bars)"), Tag = InstrumentPattern.ChordProgressionPop });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Retro Synthwave: Dm - Bb - F - C (4 Takte)", "Retro Synthwave: Dm - Bb - F - C (4 bars)"), Tag = InstrumentPattern.ChordProgressionRetro });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Jazz Chords: Dm7 - G7 - Cmaj7 - A7 (4 Takte)", "Jazz Chords: Dm7 - G7 - Cmaj7 - A7 (4 bars)"), Tag = InstrumentPattern.ChordProgressionJazz });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Neo-Soul: Fmaj7 - Em7 - Dm7 - Cmaj7 (4 Takte)", "Neo-Soul: Fmaj7 - Em7 - Dm7 - Cmaj7 (4 bars)"), Tag = InstrumentPattern.ChordProgressionSoul });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("EDM SuperSaw Stabs (4 Takte)", "EDM SuperSaw Stabs (4 bars)"), Tag = InstrumentPattern.EdmSawStabs });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Akkord C-Dur (2 Takte)", "Chord C Major (2 bars)"), Tag = InstrumentPattern.ChordCMajor });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Akkord A-Moll (2 Takte)", "Chord A Minor (2 bars)"), Tag = InstrumentPattern.ChordAMinor });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Klassisches Arpeggio (2 Takte)", "Classic Arpeggio (2 bars)"), Tag = InstrumentPattern.Arpeggio120Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Trance / Uplifting Arp (4 Takte)", "Trance / Uplifting Arp (4 bars)"), Tag = InstrumentPattern.TranceArp136Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Pluck Melodie (2 Takte)", "Pluck Melody (2 bars)"), Tag = InstrumentPattern.PluckMelody120Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Lead Hookline (2 Takte)", "Lead Hookline (2 bars)"), Tag = InstrumentPattern.LeadHookline120Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Pentatonik Riff (2 Takte)", "Pentatonic Riff (2 bars)"), Tag = InstrumentPattern.PentatonicRiff });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Oktaven-Testlauf C1-C5 (4 Takte)", "Octave Test C1-C5 (4 bars)"), Tag = InstrumentPattern.OctaveRangeTest });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Einzelton: C1 (Sub)", "Single Note: C1 (Sub)"), Tag = InstrumentPattern.NoteC1Sub });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Einzelton: C2 (Bass)", "Single Note: C2 (Bass)"), Tag = InstrumentPattern.NoteC2Bass });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Einzelton: C3 (Mitte)", "Single Note: C3 (Mid)"), Tag = InstrumentPattern.NoteC3Mid });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Einzelton: C4 (Hoch)", "Single Note: C4 (High)"), Tag = InstrumentPattern.NoteC4High });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Einzelton: C5 (Lead)", "Single Note: C5 (Lead)"), Tag = InstrumentPattern.NoteC5Lead });
            patternCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("Eigenes Notenmuster... (Text eingeben)", "Custom Note Pattern... (enter text)"), Tag = InstrumentPattern.CustomNotes });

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
                ToolTip = UiLocalization.T("Geben Sie Notennamen (z.B. C3 E3 G3), Akkorde (z.B. Am F C G) oder MIDI-Nummern (z.B. 60 64 67) ein.", "Enter note names (e.g. C3 E3 G3), chords (e.g. Am F C G), or MIDI numbers (e.g. 60 64 67)."),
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
                ToolTip = UiLocalization.T("Tempo um 1 BPM verringern", "Decrease tempo by 1 BPM")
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
                ToolTip = UiLocalization.T("Freies Tempo in BPM eingeben (30–300 BPM)", "Enter custom tempo in BPM (30–300 BPM)")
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
                ToolTip = UiLocalization.T("Tempo um 1 BPM erhöhen", "Increase tempo by 1 BPM")
            };

            var syncBpmBtn = new Button
            {
                Content = UiLocalization.T($"⟳ Projekt ({Math.Round(projectBpm)} BPM)", $"⟳ Project ({Math.Round(projectBpm)} BPM)"),
                Height = 28,
                VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(8, 0, 8, 0),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Background = (Brush)Application.Current.FindResource("Raised"),
                Foreground = Foreground,
                BorderBrush = (Brush)Application.Current.FindResource("Line"),
                Margin = new Thickness(0, 0, 8, 0),
                ToolTip = UiLocalization.T($"Tempo an das aktuelle Multitrack-Projekt ({Math.Round(projectBpm)} BPM) anpassen", $"Sync tempo to current multitrack project ({Math.Round(projectBpm)} BPM)")
            };

            bool isLivePlaying = false;
            Action<bool>? setLiveBtnState = null;

            void TriggerLivePreview() => UiAsyncRunner.FireAndForget(TriggerLivePreviewAsync, nameof(TriggerLivePreview), this);

            async Task TriggerLivePreviewAsync()
            {
                StopInteractive();
                if (playStatus is not null) playStatus.Text = UiLocalization.T("Muster-Vorschau aktiv. Zum freien Spielen die Vorschau stoppen.", "Pattern preview active. Stop preview to play freely.");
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
                        AppDialog.ShowInfo(this, UiLocalization.T("Keine hörbare Ausgabe auf die gesendeten MIDI-Noten. Bitte den geladenen Sound und seinen MIDI-Eingang prüfen: erster Port, Kanal 1 (bei Drum-Kits gegebenenfalls Kanal 10).", "No audible output for the sent MIDI notes. Please check the loaded sound and its MIDI input: port 1, channel 1 (or channel 10 for drum kits)."), UiLocalization.T("Vorschau", "Preview"));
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
                Content = UiLocalization.T("▶ Vorhören", "▶ Preview"),
                MinWidth = 110,
                Height = 32,
                Margin = new Thickness(0, 0, 8, 0),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Background = new SolidColorBrush(Color.FromRgb(16, 185, 129)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(52, 211, 153)),
                ToolTip = UiLocalization.T("Spielt das Notenmuster live ab (Taste: TAB zum Starten/Stoppen). Regler und Presets im Plugin wirken sofort.", "Plays the note pattern live. Controls and presets in the plugin take effect immediately.")
            };

            var volLabel = new TextBlock
            {
                Text = UiLocalization.T("Lautstärke:", "Volume:"),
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
                ToolTip = UiLocalization.T("Vorhör-Lautstärke (20% bis 250%, 100% = unverzerrter Originalpegel)", "Preview volume (20% to 250%, 100% = unity gain)")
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
                    liveBtn.Content = UiLocalization.T("■ Stopp", "■ Stop");
                    liveBtn.Background = new SolidColorBrush(Color.FromRgb(220, 38, 38));
                    liveBtn.BorderBrush = new SolidColorBrush(Color.FromRgb(248, 113, 113));
                }
                else
                {
                    liveBtn.Content = UiLocalization.T("▶ Vorhören", "▶ Preview");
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
            directPlayBox.Unchecked += (_, _) => { StopInteractive(); if (playStatus is not null) playStatus.Text = UiLocalization.T("Spielen ausgeschaltet", "Play disabled"); };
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
                Content = isEditingTrack ? UiLocalization.T("Muster als Clip übernehmen", "Apply Pattern as Clip") : UiLocalization.T("Muster in Mehrspur einfügen", "Insert Pattern into Multitrack"),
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
                    ? UiLocalization.T("Rendert den geänderten Klang und aktualisiert diese Spur (keine neue Spur).", "Renders the updated sound and updates this track (no new track).")
                    : UiLocalization.T("Rendert das ausgewählte Muster und legt es direkt als neue Spur in die Multitrack View.", "Renders the selected pattern and adds it as a new track in MultitrackView.")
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
                    var samples = RenderInstrumentSelection(pat);
                    if (samples.Length > 0 && samples.Max(Math.Abs) < 1e-6f)
                    {
                        var res = AppDialog.ConfirmYesNo(this, UiLocalization.T("Die MIDI-Vorschau bleibt stumm. Bitte geladenen Sound sowie MIDI-Port und Kanal im Instrument prüfen.\nTrotzdem als leeren Clip einfügen?", "MIDI preview is silent. Please check the loaded sound as well as MIDI port and channel in the instrument.\nInsert as an empty clip anyway?"), null, MessageBoxImage.Warning);
                        if (res != MessageBoxResult.Yes) return;
                    }

                    RenderedAudio = AudioDocument.FromSamples(samples, 2, sampleRate, $"{descriptor.Name} - {SelectedPatternName}.wav");
                    InsertIntoMultitrack = !isEditingTrack;
                    UpdateExistingTrack = isEditingTrack;
                    ResultState = CaptureInstrumentState() ?? currentState ?? initialState;
                    DialogResult = true;
                    Close();
                }
                catch (Exception ex)
                {
                    AppDialog.ShowError(this, UiLocalization.T($"Rendering fehlgeschlagen: {ex.Message}", $"Rendering failed: {ex.Message}"), "VST3");
                }
            };

            var editViewBtn = new Button
            {
                Content = UiLocalization.T("In Edit View öffnen ♫", "Open in EditView ♫"),
                MinWidth = 145,
                Height = 32,
                Margin = new Thickness(0, 0, 8, 0),
                Padding = new Thickness(12, 0, 12, 0),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Background = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                ToolTip = UiLocalization.T("Rendert das ausgewählte Muster und öffnet es als Wellenform in der Einzelansicht.", "Renders the selected pattern and opens it as a waveform in EditView.")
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
                    var samples = RenderInstrumentSelection(pat);
                    if (samples.Length > 0 && samples.Max(Math.Abs) < 1e-6f)
                    {
                        var res = MessageBox.Show(this, "Die MIDI-Vorschau bleibt stumm. Bitte geladenen Sound sowie MIDI-Port und Kanal im Instrument prüfen.\nTrotzdem als leeren Clip einfügen?", "WaveBench Pro", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                        if (res != MessageBoxResult.Yes) return;
                    }

                    RenderedAudio = AudioDocument.FromSamples(samples, 2, sampleRate, $"{descriptor.Name} - {SelectedPatternName}.wav");
                    InsertIntoMultitrack = false;
                    UpdateExistingTrack = false;
                    ResultState = CaptureInstrumentState() ?? currentState ?? initialState;
                    DialogResult = true;
                    Close();
                }
                catch (Exception ex)
                {
                    AppDialog.ShowError(this, UiLocalization.T($"Rendering fehlgeschlagen: {ex.Message}", $"Rendering failed: {ex.Message}"));
                }
            };

            if (plugin != null && plugin.ProgramLists.Count > 0 && plugin.ProgramLists[0].Programs.Count > 1)
            {
                var presetLabel = new TextBlock
                {
                    Text = UiLocalization.T("Klang:", "Sound:"),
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
                    ToolTip = UiLocalization.T("Plugin-Preset direkt umschalten (wirkt auch live beim Vorhören).", "Switch plugin preset directly (also takes effect live during preview).")
                };
                var programs = plugin.ProgramLists[0].Programs;
                for (var idx = 0; idx < programs.Count; idx++)
                {
                    var pName = string.IsNullOrWhiteSpace(programs[idx]) ? $"Preset {idx + 1}" : programs[idx];
                    presetCombo.Items.Add(new ComboBoxItem { Content = pName, Tag = idx });
                }
                if (plugin.CurrentProgram >= 0 && plugin.CurrentProgram < presetCombo.Items.Count)
                    presetCombo.SelectedIndex = plugin.CurrentProgram;
                presetCombo.SelectionChanged += (_, _) =>
                {
                    if (presetCombo.SelectedItem is ComboBoxItem ci && ci.Tag is int progIdx)
                    {
                        try
                        {
                            lock (plugin)
                            {
                                try { plugin.AllNotesOff(); } catch { }
                                plugin.SendProgramChange(progIdx, 0);
                            }
                        }
                        catch { }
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
                    Content = UiLocalization.T("Preset speichern…", "Save .vstpreset…"),
                    MinWidth = 135,
                    Height = 32,
                    Padding = new Thickness(12, 0, 12, 0),
                    Margin = new Thickness(0, 0, 8, 0),
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Background = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                    Foreground = Brushes.White,
                    BorderBrush = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                    ToolTip = UiLocalization.T(
                        "Speichert den aktuellen Plugin-Klang als .vstpreset in Documents\\VST3 Presets.",
                        "Saves the current plugin sound as .vstpreset under Documents\\VST3 Presets.")
                };
                savePresetBtn.Click += (_, _) =>
                {
                    try
                    {
                        var vendorSlug = SampleFactory.SanitizeSlug(descriptor.Vendor, "Vendor");
                        var pluginSlug = SampleFactory.SanitizeSlug(descriptor.Name, "Plugin");
                        string? activeProgramName = null;
                        lock (plugin)
                        {
                            if (plugin.ProgramLists.Count > 0 &&
                                plugin.CurrentProgram >= 0 &&
                                plugin.CurrentProgram < plugin.ProgramLists[0].Programs.Count)
                            {
                                activeProgramName = plugin.ProgramLists[0].Programs[plugin.CurrentProgram];
                            }
                        }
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
                            Title = UiLocalization.T("VST3-Preset speichern", "Save VST3 Preset"),
                            Filter = "VST3 Preset (*.vstpreset)|*.vstpreset",
                            InitialDirectory = presetDir,
                            FileName = $"{pluginSlug}_{presetSlug}.vstpreset"
                        };
                        if (dlg.ShowDialog(this) != true) return;
                        lock (plugin)
                        {
                            plugin.SavePreset(dlg.FileName);
                        }
                        AppDialog.ShowInfo(
                            this,
                            UiLocalization.T($"Preset gespeichert:\n{dlg.FileName}", $"Preset saved:\n{dlg.FileName}"),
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
                Text = UiLocalization.T("Sound und Preset werden beim Schließen in der Spur gespeichert.", "Sound and preset are saved in the track when closing."),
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
                ToolTip = UiLocalization.T("Spielt die Auswahl in Schleife durch das Plugin ab – Regler im Plugin wirken sofort hörbar.", "Loops the selection through the plugin – plugin controls take effect immediately.")
            };
            liveBtn.Click += (_, _) => LivePreviewRequested?.Invoke(plugin, InstrumentPattern.Bassline120Bpm, null, currentBpm);

            var okBtn = new Button
            {
                Content = UiLocalization.T("Anwenden", "Apply"),
                IsDefault = true,
                MinWidth = 95,
                Height = 32,
                Margin = new Thickness(0, 0, 8, 0),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Background = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                Foreground = Brushes.White
            };
            okBtn.Click += (_, _) => { ResultState = CaptureInstrumentState() ?? currentState ?? initialState; DialogResult = true; };
            toolbar.Children.Add(liveBtn);
            toolbar.Children.Add(okBtn);
        }

        var closeBtn = new Button
        {
            Content = isInstrument ? UiLocalization.T("Schließen", "Close") : UiLocalization.T("Abbrechen", "Cancel"),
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
        Closed += (_, _) => { try { multiOutSession?.Dispose(); } catch { } };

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

    private void AddParameterCard(WrapPanel panel, Vst3Parameter param)
    {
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

        if (param.StepCount == 1)
        {
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var label = new TextBlock
            {
                Text = param.Title,
                FontSize = 9.5,
                Foreground = new SolidColorBrush(Color.FromRgb(204, 214, 221)),
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = param.Title,
                Margin = new Thickness(2, 0, 2, 4)
            };
            var toggle = new CheckBox
            {
                IsChecked = param.NormalizedValue >= 0.5,
                Content = param.NormalizedValue >= 0.5 ? "Ein" : "Aus",
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 2)
            };
            var valText = new TextBlock
            {
                Text = param.DisplayValue,
                FontSize = 9.0,
                Foreground = new SolidColorBrush(Color.FromRgb(86, 182, 232)),
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(2, 4, 2, 0)
            };
            toggle.Click += (_, _) =>
            {
                if (updating) return;
                param.NormalizedValue = toggle.IsChecked == true ? 1 : 0;
                toggle.Content = toggle.IsChecked == true ? "Ein" : "Aus";
                valText.Text = param.DisplayValue;
                UpdateState();
            };
            updaters.Add(() =>
            {
                updating = true;
                toggle.IsChecked = param.NormalizedValue >= 0.5;
                toggle.Content = toggle.IsChecked == true ? "Ein" : "Aus";
                valText.Text = param.DisplayValue;
                updating = false;
            });
            stack.Children.Add(label);
            stack.Children.Add(toggle);
            stack.Children.Add(valText);
            card.Child = stack;
        }
        else
        {
            RotaryKnob knob = null!;
            knob = new RotaryKnob(
                param.Title,
                0, 1,
                param.NormalizedValue,
                0.5,
                v =>
                {
                    if (updating) return;
                    param.NormalizedValue = v;
                    UpdateState();
                },
                _ => param.DisplayValue)
            {
                IsStepped = param.StepCount > 1 && param.StepCount <= 12,
                StepCount = param.StepCount
            };
            updaters.Add(() =>
            {
                updating = true;
                knob.Value = param.NormalizedValue;
                updating = false;
            });
            card.Child = knob;
        }

        panel.Children.Add(card);
    }

    private byte[]? CaptureInstrumentState()
    {
        byte[]? Capture() => plugin?.SaveState() ?? multiOutSession?.SaveState();
        return interactivePreview is { } preview ? preview.WithRenderGate(Capture) : Capture();
    }

    private void UpdateState() => currentState = CaptureInstrumentState();

    protected override void OnClosed(EventArgs e)
    {
        closing = true;
        if (ResultState is null)
            try { ResultState = CaptureInstrumentState(); } catch { }
        try { StopInteractive(); } catch { }
        toggleLivePreviewAction = null;
        ComponentDispatcher.ThreadFilterMessage -= OnThreadFilterMessage;
        // Zuerst die Live-Vorschau stoppen – sie läuft evtl. auf einem WasapiOut-Thread
        // durch DIESES Plugin und darf nicht auf einem disposed Plugin weiterlaufen.
        try { LivePreviewRequested?.Invoke(null, InstrumentPattern.Bassline120Bpm, null, currentBpm); } catch { }
        // Reihenfolge gegen nativen Crash bei wiederholtem Öffnen:
        // 1) HwndHost explizit aufräumen, damit Child-HWNDs noch während geladenem DLL-Code zerstört werden.
        try { editorHost?.Dispose(); } catch { }
        editorHost = null;
        // 2) View vom HWND lösen und COM-Interfaces freigeben.
        try { view?.Detach(); } catch { }
        try { view?.Dispose(); } catch { }
        view = null;
        // 3) Plugin disposen.
        try { plugin?.Dispose(); } catch { }
        plugin = null;
        try { multiOutSession?.Dispose(); } catch { }
        // 4) Modul verbleibt sicher im Vst3ModulePool (kein FreeLibrary während Prozesslaufzeit).
        module = null;
        base.OnClosed(e);
    }
}