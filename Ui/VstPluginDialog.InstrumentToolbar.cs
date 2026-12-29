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
    private void BuildInstrumentToolbar(
        StackPanel topStack,
        FrameworkElement patternSection,
        WrapPanel toolbar,
        StackPanel footerActions,
        ProgramSnapshot? programSnapshot)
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
                        var res = MessageBox.Show(this, UiLocalization.GetResource("VstPluginDialog_MidiPreviewSilentConfirm"), "WaveBench Pro", MessageBoxButton.YesNo, MessageBoxImage.Warning);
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

            AddPresetCombo(toolbar, programSnapshot);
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
            AddSavePresetButton(toolbar);
            if (isEditingTrack) footerActions.Children.Add(new TextBlock
            {
                Text = UiLocalization.GetResource("VstPluginDialog_SoundPresetSavedTrack"),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Foreground,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12
            });
    }
}
