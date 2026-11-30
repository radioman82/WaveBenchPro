using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using NAudio.Vst3;

namespace WellenEditor;

/// <summary>Dialog für VST3-Plugins mit nativer Oberfläche, Parameter-Reglern und Live-Vorschau.</summary>
internal sealed class VstPluginDialog : Window
{
    private readonly Vst3PluginDescriptorBase descriptor;
    private readonly int sampleRate;
    private Vst3Module? module;
    private Vst3PluginView? view;
    private Vst3Plugin? plugin;
    private readonly byte[]? initialState;
    private readonly List<Action> updaters = new();
    private byte[]? currentState;
    private bool updating;

    /// <summary>Wenn das Laden des Plugins fehlgeschlagen ist, hier die vollständige Fehlerausgabe.</summary>
    public string? LoadErrorText { get; private set; }

    /// <summary>Wird gesetzt, wenn ein Instrument direkt in ein AudioDocument gerendert wurde.</summary>
    public AudioDocument? RenderedAudio { get; private set; }

    /// <summary>Gibt an, ob das gerenderte Instrument direkt als Spur in MultitrackView eingefügt werden soll.</summary>
    public bool InsertIntoMultitrack { get; private set; }

    /// <summary>Name des ausgewählten Musters für die Spurbeschriftung.</summary>
    public string SelectedPatternName { get; private set; } = "Muster";

    public VstPluginDialog(Window owner, Vst3PluginDescriptorBase descriptor, int sampleRate = 44100)
    {
        Owner = owner;
        this.descriptor = descriptor ?? throw new ArgumentNullException(nameof(descriptor));
        var rate = sampleRate > 0 ? sampleRate : 44100;
        this.sampleRate = rate;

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
            module = Vst3Module.Load(descriptor.Path);
            // Echte ClassInfo aus dem Modul lösen (funktioniert auch mit Cache-ClassInfo, die nur die ClassId trägt)
            var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, descriptor.ClassInfo.ClassId);
            plugin = module.CreatePlugin(classInfo, rate, 512);
            view = plugin.CreateView();
            initialState = plugin.SaveState();
            currentState = initialState;
            // HINWEIS: module/plugin/view leben bewusst über die Dialog-Lebensdauer hinaus
            // (Dispose in OnClosed). NICHT "using" – sonst ObjectDisposedException beim 2. Öffnen.
        }
        catch (Exception ex)
        {
            LoadErrorText = BuildErrorText(ex, descriptor);
            try { plugin?.Dispose(); } catch { }
            try { module?.Dispose(); } catch { }
            plugin = null; view = null; module = null;
        }

        Title = $"{descriptor.DisplayName} – VST3";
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

    /// <summary>Aktueller Plugin-State – wird beim OK-Klick gesichert, bevor das Plugin disposed wird.</summary>
    public byte[]? ResultState { get; private set; }

    /// <summary>Live-Vorschau: MainWindow bekommt das laufende Plugin-Objekt, während der Dialog offen ist.</summary>
    public event Action<Vst3Plugin?>? LivePreviewRequested;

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
        if (view != null)
        {
            var vSize = view.GetSize();
            Width = Math.Min(screenW * 0.95, Math.Max(780, vSize.Width * scale + 40));
            Height = Math.Min(screenH * 0.95, Math.Max(560, vSize.Height * scale + 130));
        }
        else
        {
            Width = Math.Min(screenW * 0.85, 880);
            Height = Math.Min(screenH * 0.85, 600);
        }

        // Top Toolbar & Header (oben platziert, damit Win32-Plugin-Fenster keine Buttons überdeckt)
        var topContainer = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };

        var headerText = new TextBlock
        {
            Text = isInstrument
                ? $"{descriptor.DisplayName} (VST3-Instrument) – Preset im Plugin wählen und als Spur einfügen."
                : $"{descriptor.DisplayName} auf die Auswahl anwenden (ohne Auswahl auf gesamten Clip).",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Application.Current.TryFindResource("Muted") as Brush ?? Brushes.Gray,
            FontSize = 11,
            Margin = new Thickness(0, 0, 0, 6)
        };
        topContainer.Children.Add(headerText);

        var toolbar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };

        // Plugin UI (links) + Parameter (rechts, standardmäßig eingeklappt bei nativem GUI)
        var mainGrid = new Grid();
        var paramCol = new ColumnDefinition
        {
            Width = view != null ? new GridLength(0) : new GridLength(310),
            MinWidth = view != null ? 0 : 220
        };
        var splitterCol = new ColumnDefinition { Width = GridLength.Auto };
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        mainGrid.ColumnDefinitions.Add(splitterCol);
        mainGrid.ColumnDefinitions.Add(paramCol);

        // VST Editor Host in ScrollViewer (verhindert Abschneiden der GUI)
        if (view != null)
        {
            var host = new VstEditorHost(view, scale);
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
        else
        {
            var noViewText = new TextBlock
            {
                Text = "Dieses Plugin stellt keine native Benutzeroberfläche bereit.\nDie Parameter können rechts eingestellt werden.",
                Foreground = Application.Current.TryFindResource("Muted") as Brush ?? Brushes.Gray,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(20)
            };
            Grid.SetColumn(noViewText, 0);
            mainGrid.Children.Add(noViewText);
        }

        // Separator
        var separator = new GridSplitter { Width = 4, HorizontalAlignment = HorizontalAlignment.Center, Background = Application.Current.TryFindResource("Line") as Brush ?? Brushes.Gray };
        Grid.SetColumn(separator, 1);
        mainGrid.Children.Add(separator);

        // Parameter Panel (rechts mit professionellen Drehreglern)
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

        // Parameter-Regler generieren (Drehregler-Karten)
        if (plugin?.Parameters != null)
        {
            foreach (var param in plugin.Parameters)
            {
                if (param.IsHidden) continue;
                AddParameterCard(paramWrap, param);
            }
        }

        // Buttons & Toolbar oben
        if (isInstrument && plugin != null)
        {
            var patternLabel = new TextBlock
            {
                Text = "Muster:",
                Foreground = Application.Current.TryFindResource("Muted") as Brush ?? Brushes.Gray,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            var patternCombo = new ComboBox
            {
                MinWidth = 200,
                Height = 28,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            patternCombo.Items.Add(new ComboBoxItem { Content = "Basslauf (120 BPM, 4 Takte)", Tag = InstrumentPattern.Bassline120Bpm, IsSelected = true });
            patternCombo.Items.Add(new ComboBoxItem { Content = "Akkord C-Dur (4s)", Tag = InstrumentPattern.ChordCMajor });
            patternCombo.Items.Add(new ComboBoxItem { Content = "Akkord A-Moll (4s)", Tag = InstrumentPattern.ChordAMinor });
            patternCombo.Items.Add(new ComboBoxItem { Content = "Arpeggio (120 BPM, 2 Takte)", Tag = InstrumentPattern.Arpeggio120Bpm });
            patternCombo.Items.Add(new ComboBoxItem { Content = "Einzeltöne: C2 (Bass)", Tag = InstrumentPattern.NoteC2Bass });
            patternCombo.Items.Add(new ComboBoxItem { Content = "Einzeltöne: C3 (Mitte)", Tag = InstrumentPattern.NoteC3Mid });
            patternCombo.Items.Add(new ComboBoxItem { Content = "Einzeltöne: C4 (Hoch)", Tag = InstrumentPattern.NoteC4High });

            InstrumentPattern GetSelectedPattern()
            {
                if (patternCombo.SelectedItem is ComboBoxItem item && item.Tag is InstrumentPattern p) return p;
                return InstrumentPattern.Bassline120Bpm;
            }

            string GetPatternTitle()
            {
                return (patternCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Muster";
            }

            var liveBtn = new Button
            {
                Content = "Vorhören ▶",
                MinWidth = 95,
                Height = 28,
                Margin = new Thickness(0, 0, 8, 0),
                FontSize = 12,
                ToolTip = "Spielt das ausgewählte Muster live über das Instrument ab."
            };
            liveBtn.Click += (_, _) =>
            {
                SelectedPatternName = GetPatternTitle();
                LivePreviewRequested?.Invoke(plugin);
            };

            var multitrackBtn = new Button
            {
                Content = "Als Multitrack-Spur einfügen ⊞",
                MinWidth = 190,
                Height = 28,
                Margin = new Thickness(0, 0, 8, 0),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                ToolTip = "Rendert das ausgewählte Muster und legt es direkt als neue Spur in die Multitrack View."
            };
            multitrackBtn.Click += (_, _) =>
            {
                try
                {
                    var pat = GetSelectedPattern();
                    SelectedPatternName = GetPatternTitle();
                    var samples = Vst3OfflineRenderer.RenderInstrumentPattern(plugin, sampleRate, pat);
                    RenderedAudio = AudioDocument.FromSamples(samples, 2, sampleRate, $"{descriptor.Name} - {SelectedPatternName}.wav");
                    InsertIntoMultitrack = true;
                    ResultState = plugin.SaveState() ?? currentState ?? initialState;
                    DialogResult = true;
                    Close();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, $"Rendering fehlgeschlagen: {ex.Message}", "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            };

            var editViewBtn = new Button
            {
                Content = "In Edit View öffnen ♫",
                MinWidth = 140,
                Height = 28,
                Margin = new Thickness(0, 0, 8, 0),
                FontSize = 12,
                ToolTip = "Rendert das ausgewählte Muster und öffnet es als Wellenform in der Einzelansicht."
            };
            editViewBtn.Click += (_, _) =>
            {
                try
                {
                    var pat = GetSelectedPattern();
                    SelectedPatternName = GetPatternTitle();
                    var samples = Vst3OfflineRenderer.RenderInstrumentPattern(plugin, sampleRate, pat);
                    RenderedAudio = AudioDocument.FromSamples(samples, 2, sampleRate, $"{descriptor.Name} - {SelectedPatternName}.wav");
                    InsertIntoMultitrack = false;
                    ResultState = plugin.SaveState() ?? currentState ?? initialState;
                    DialogResult = true;
                    Close();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, $"Rendering fehlgeschlagen: {ex.Message}", "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            };

            toolbar.Children.Add(patternLabel);
            toolbar.Children.Add(patternCombo);
            toolbar.Children.Add(liveBtn);
            toolbar.Children.Add(multitrackBtn);
            toolbar.Children.Add(editViewBtn);
        }
        else
        {
            var liveBtn = new Button
            {
                Content = "Live ▶",
                MinWidth = 85,
                Height = 28,
                Margin = new Thickness(0, 0, 8, 0),
                FontSize = 12,
                ToolTip = "Spielt die Auswahl in Schleife durch das Plugin ab – Regler im Plugin wirken sofort hörbar."
            };
            liveBtn.Click += (_, _) => LivePreviewRequested?.Invoke(plugin);
            var okBtn = new Button
            {
                Content = "Anwenden",
                IsDefault = true,
                MinWidth = 90,
                Height = 28,
                Margin = new Thickness(0, 0, 8, 0),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold
            };
            okBtn.Click += (_, _) => { ResultState = plugin?.SaveState() ?? currentState ?? initialState; DialogResult = true; };
            toolbar.Children.Add(liveBtn);
            toolbar.Children.Add(okBtn);
        }

        // Parameter-Toggle Button (falls Plugin native View hat)
        if (view != null)
        {
            var paramToggle = new Button
            {
                Content = "Parameter ⚙",
                FontSize = 12,
                Padding = new Thickness(8, 2, 8, 2),
                Height = 28,
                Margin = new Thickness(0, 0, 8, 0),
                ToolTip = "Blendet die VST-Drehregler-Sektion neben der Plugin-Oberfläche ein oder aus."
            };
            paramToggle.Click += (_, _) =>
            {
                if (paramCol.Width.Value == 0)
                {
                    paramCol.Width = new GridLength(310);
                    paramCol.MinWidth = 220;
                    paramToggle.Content = "Parameter verbergen ✕";
                }
                else
                {
                    paramCol.Width = new GridLength(0);
                    paramCol.MinWidth = 0;
                    paramToggle.Content = "Parameter ⚙";
                }
            };
            toolbar.Children.Add(paramToggle);
        }

        var closeBtn = new Button
        {
            Content = isInstrument ? "Schließen" : "Abbrechen",
            IsCancel = true,
            MinWidth = 85,
            Height = 28,
            Margin = new Thickness(0, 0, 8, 0),
            FontSize = 12
        };
        closeBtn.Click += (_, _) => { DialogResult = false; };
        toolbar.Children.Add(closeBtn);

        topContainer.Children.Add(toolbar);

        var outerGrid = new Grid();
        outerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        outerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(topContainer, 0);
        Grid.SetRow(mainGrid, 1);
        outerGrid.Children.Add(topContainer);
        outerGrid.Children.Add(mainGrid);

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
                Foreground = new SolidColorBrush(Color.FromRgb(73, 214, 191)),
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

    private void UpdateState()
    {
        if (plugin != null)
            currentState = plugin.SaveState();
    }

    protected override void OnClosed(EventArgs e)
    {
        // Zuerst die Live-Vorschau stoppen – sie läuft evtl. auf einem WasapiOut-Thread
        // durch DIESES Plugin und darf nicht auf einem disposed Plugin weiterlaufen.
        try { LivePreviewRequested?.Invoke(null); } catch { }
        // Reihenfolge kritisch gegen nativen Crash beim 2. Öffnen:
        // 1) View vom HWND lösen (Detach), 2) View disposen, 3) Plugin disposen, 4) Modul disposen.
        try { view?.Detach(); } catch { }
        try { view?.Dispose(); } catch { }
        try { plugin?.Dispose(); } catch { }
        try { module?.Dispose(); } catch { }
        view = null; plugin = null; module = null;
        base.OnClosed(e);
    }
}
