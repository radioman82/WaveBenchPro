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

        // Header
        var header = new TextBlock
        {
            Text = isInstrument
                ? $"{descriptor.DisplayName} (VST3-Instrument) – Plugin-Oberfläche und Parameter anpassen."
                : $"{descriptor.DisplayName} auf die Auswahl anwenden (ohne Auswahl auf den gesamten Clip).",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Application.Current.TryFindResource("Muted") as Brush ?? Brushes.Gray,
            Margin = new Thickness(0, 0, 0, 10)
        };

        // Plugin UI (links) + Parameter (rechts)
        var mainGrid = new Grid();
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(460), MinWidth = 420 });

        // VST Editor Host
        if (view != null)
        {
            var host = new VstEditorHost(view, scale);
            var viewSize = view.GetSize();
            host.Width = viewSize.Width * scale;
            host.Height = viewSize.Height * scale;
            host.MinWidth = viewSize.Width * scale;
            host.MinHeight = viewSize.Height * scale;
            Grid.SetColumn(host, 0);
            mainGrid.Children.Add(host);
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

        // Parameter Panel (rechts)
        var paramPanel = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(12, 0, 0, 0)
        };
        var paramStack = new StackPanel();
        paramPanel.Content = paramStack;
        Grid.SetColumn(paramPanel, 2);
        mainGrid.Children.Add(paramPanel);

        // Parameter-Regler generieren
        if (plugin?.Parameters != null)
        {
            foreach (var param in plugin.Parameters)
            {
                if (param.IsHidden) continue;
                AddParameterRow(paramStack, param);
            }
        }

        // Buttons unten
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0)
        };
        var liveBtn = new Button
        {
            Content = isInstrument ? "Test-Ton ▶" : "Live ▶",
            MinWidth = 90,
            Margin = new Thickness(0, 0, 8, 0),
            FontSize = 13,
            ToolTip = isInstrument
                ? "Spielt einen Testton (C3) über das Instrument ab – Regler und Tasten wirken hörbar."
                : "Spielt die Auswahl in Schleife durch das Plugin ab – Regler im Plugin wirken sofort hörbar."
        };
        liveBtn.Click += (_, _) => LivePreviewRequested?.Invoke(plugin);
        buttons.Children.Add(liveBtn);

        if (isInstrument && plugin != null)
        {
            var renderBtn = new Button
            {
                Content = "Als Audiodatei rendern ♫",
                MinWidth = 170,
                Margin = new Thickness(0, 0, 8, 0),
                FontSize = 13,
                ToolTip = "Rendert eine Testnote direkt als neues Audiodokument in WaveBench Pro."
            };
            renderBtn.Click += (_, _) =>
            {
                try
                {
                    var samples = Vst3OfflineRenderer.RenderInstrumentNote(plugin, sampleRate);
                    RenderedAudio = AudioDocument.FromSamples(samples, 2, sampleRate, $"{descriptor.Name} - Note C3.wav");
                    ResultState = plugin.SaveState() ?? currentState ?? initialState;
                    DialogResult = true;
                    Close();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, $"Rendering fehlgeschlagen: {ex.Message}", "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            };
            buttons.Children.Add(renderBtn);
        }

        var okBtn = new Button
        {
            Content = isInstrument ? "Schließen" : "OK",
            IsDefault = true,
            MinWidth = 96,
            Margin = new Thickness(0, 0, 8, 0),
            FontSize = 13
        };
        okBtn.Click += (_, _) => { ResultState = plugin?.SaveState() ?? currentState ?? initialState; DialogResult = true; };
        var cancelBtn = new Button { Content = "Abbrechen", IsCancel = true, MinWidth = 110, FontSize = 13 };
        cancelBtn.Click += (_, _) => { DialogResult = false; };
        buttons.Children.Add(okBtn);
        buttons.Children.Add(cancelBtn);

        var buttonBorder = new Border { Child = buttons, Margin = new Thickness(0, 14, 0, 0) };
        Grid.SetColumn(buttonBorder, 0);
        Grid.SetColumnSpan(buttonBorder, 3);

        var outerGrid = new Grid();
        outerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        outerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        outerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(header, 0);
        Grid.SetRow(mainGrid, 1);
        Grid.SetRow(buttonBorder, 2);
        outerGrid.Children.Add(header);
        outerGrid.Children.Add(mainGrid);
        outerGrid.Children.Add(buttonBorder);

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

    private void AddParameterRow(StackPanel panel, Vst3Parameter param)
    {
        var valueText = new TextBlock
        {
            TextAlignment = TextAlignment.Right,
            MinWidth = 58,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        valueText.Text = param.DisplayValue;

        var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var label = new TextBlock
        {
            Text = param.Title,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
            ToolTip = param.Title
        };

        FrameworkElement control;
        if (param.StepCount == 1)
        {
            // Zweistufiger Parameter (Bypass, On/Off) – Schalter statt Slider.
            var toggle = new CheckBox
            {
                IsChecked = param.NormalizedValue >= 0.5,
                VerticalAlignment = VerticalAlignment.Center,
                Content = param.NormalizedValue >= 0.5 ? "Ein" : "Aus"
            };
            toggle.Click += (_, _) =>
            {
                if (updating) return;
                param.NormalizedValue = toggle.IsChecked == true ? 1 : 0;
                toggle.Content = toggle.IsChecked == true ? "Ein" : "Aus";
                valueText.Text = param.DisplayValue;
                UpdateState();
            };
            updaters.Add(() =>
            {
                updating = true;
                toggle.IsChecked = param.NormalizedValue >= 0.5;
                toggle.Content = toggle.IsChecked == true ? "Ein" : "Aus";
                valueText.Text = param.DisplayValue;
                updating = false;
            });
            control = toggle;
        }
        else if (param.StepCount > 1 && param.StepCount <= 12)
        {
            // Diskretes Modell (Filtertyp, Qualität) – Dropdown statt Slider.
            var combo = new ComboBox { Height = 24, VerticalAlignment = VerticalAlignment.Center };
            for (var step = 0; step <= param.StepCount; step++) combo.Items.Add(step.ToString());
            combo.SelectedIndex = (int)Math.Clamp(Math.Round(param.NormalizedValue * param.StepCount), 0, param.StepCount);
            combo.SelectionChanged += (_, _) =>
            {
                if (updating || combo.SelectedIndex < 0) return;
                param.NormalizedValue = (double)combo.SelectedIndex / param.StepCount;
                valueText.Text = param.DisplayValue;
                UpdateState();
            };
            updaters.Add(() =>
            {
                updating = true;
                combo.SelectedIndex = (int)Math.Clamp(Math.Round(param.NormalizedValue * param.StepCount), 0, param.StepCount);
                valueText.Text = param.DisplayValue;
                updating = false;
            });
            control = combo;
        }
        else
        {
            var slider = new Slider
            {
                Minimum = 0,
                Maximum = 1,
                Height = 24,
                VerticalAlignment = VerticalAlignment.Center,
                Value = param.NormalizedValue
            };
            slider.ValueChanged += (_, _) =>
            {
                if (updating) return;
                param.NormalizedValue = slider.Value;
                valueText.Text = param.DisplayValue;
                UpdateState();
            };
            updaters.Add(() =>
            {
                updating = true;
                slider.Value = param.NormalizedValue;
                valueText.Text = param.DisplayValue;
                updating = false;
            });
            control = slider;
        }

        Grid.SetColumn(label, 0);
        Grid.SetColumn(control, 1);
        Grid.SetColumn(valueText, 2);
        row.Children.Add(label);
        row.Children.Add(control);
        row.Children.Add(valueText);
        panel.Children.Add(row);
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
