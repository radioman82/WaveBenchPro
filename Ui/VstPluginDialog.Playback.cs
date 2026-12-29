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
}
