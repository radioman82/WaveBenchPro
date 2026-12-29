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

internal sealed partial class VstPluginDialog
{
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
            BuildInstrumentToolbar(topStack, patternSection, toolbar, footerActions, programSnapshot);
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
            Text = UiLocalization.GetResource("VstPluginDialog_LoadFailedDebugHeader"),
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
}
