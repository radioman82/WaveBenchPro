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
    private int? lastRequestedProgramIndex;
    private Action<double>? syncBpmFromPlugin;

    private void AddPresetCombo(WrapPanel toolbar, ProgramSnapshot? programSnapshot)
    {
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
                    lastRequestedProgramIndex = progIdx;
                    UiAsyncRunner.FireAndForget(() => pluginAccess.Post(() =>
                    {
                        try { plugin!.AllNotesOff(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.ProgramChange.AllNotesOff"); }
                        if (plugin!.ProgramLists.Count > 0)
                        {
                            var pl = plugin.ProgramLists[0];
                            var progParam = plugin.Parameters.FirstOrDefault(p => p.Id == unchecked((uint)pl.Id));
                            if (progParam is not null && !progParam.IsReadOnly && pl.Programs.Count > 1)
                                progParam.NormalizedValue = Math.Clamp(progIdx / (double)(pl.Programs.Count - 1), 0.0, 1.0);
                        }
                        plugin!.SendProgramChange(progIdx, 0);
                        if (SelectedPattern == InstrumentPattern.PluginTransport &&
                            Vst3OfflineRenderer.TryReadPluginTempoBpm(plugin, out var pluginBpm))
                        {
                            _ = Dispatcher.InvokeAsync(() => syncBpmFromPlugin?.Invoke(pluginBpm));
                        }
                    }), "VstPresetChange", this);
                }
            };
            toolbar.Children.Add(presetLabel);
            toolbar.Children.Add(presetCombo);
        }
    }

    private void AddSavePresetButton(WrapPanel toolbar)
    {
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
                        {
                            var firstList = plugin!.ProgramLists.Count > 0 ? plugin.ProgramLists[0].Programs : null;
                            return VstProgramQuery.ResolveActiveProgramName(
                                firstList,
                                plugin.CurrentProgram,
                                () => plugin.SaveState(),
                                lastRequestedProgramIndex);
                        })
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
    }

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
        catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.UpdateStateAsync"); }
    }

}