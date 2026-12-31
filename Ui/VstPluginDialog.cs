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
internal sealed partial class VstPluginDialog : Window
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

        if (VstCrashGuard.IsQuarantined(descriptor.Path))
        {
            LoadErrorText = UiLocalization.Format("VstCrashGuard_QuarantinedMessage", descriptor.DisplayName);
        }
        else
        {
            VstCrashGuard.BeginLoad(descriptor.Path, descriptor.DisplayName);
            try
            {
                // Keep the proven realtime-host compatibility route for plugins known to
                // crash natively on the NAudio path (e.g. Stage-73 V). Other multi-out
                // plugins try NAudio first so preset/program switching and live preview
                // behave identically to single-bus plugins (e.g. Knight9000, WAVESTATION);
                // plugins rejecting stereo fall back to MultiOutSession in the catch block.
                if (descriptor is Vst3InstrumentDescriptor instrumentDescriptor &&
                    VstInstrumentHosting.RequiresRealtimeBusHost(instrumentDescriptor))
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
            finally
            {
                VstCrashGuard.EndLoadPlugin(descriptor.Path);
            }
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


    /// <summary>Aktueller Plugin-State – wird beim OK-Klick gesichert, bevor das Plugin disposed wird.</summary>
    public byte[]? ResultState { get; private set; }

    /// <summary>Live-Vorschau: MainWindow bekommt das laufende Plugin-Objekt, das Muster, optionale Custom-Noten und das Tempo.</summary>
    public event Action<Vst3Plugin?, InstrumentPattern, string?, double>? LivePreviewRequested;

    /// <summary>Live-Vorschau für Multi-Out-Instrumente (z. B. Groove Agent), die über MultiOutSession gerendert werden.</summary>
    public event Action<float[], int>? LiveSamplesPreviewRequested;

    /// <summary>Lautstärkeänderung für die Live-Vorschau.</summary>
    public event Action<float>? LiveVolumeChanged;

    public event Func<ISampleProvider?, bool>? InteractivePreviewRequested;

}