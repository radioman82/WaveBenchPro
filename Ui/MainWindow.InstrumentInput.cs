using System.Windows;
using System.Windows.Controls;

namespace WaveBenchPro;

public partial class MainWindow
{
    internal int? SelectedLiveMidiInput => (LiveMidiCombo.SelectedItem as ComboBoxItem)?.Tag as int?;

    internal void SelectLiveMidiInput(int? device)
    {
        var item = LiveMidiCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(item => Equals(item.Tag, device));
        LiveMidiCombo.SelectedItem = item ?? LiveMidiCombo.Items.OfType<ComboBoxItem>().LastOrDefault();
    }

    private bool EnsureRecordingMidiInput()
    {
        var inputs = LiveMidiCombo.Items.OfType<ComboBoxItem>().Where(item => item.Tag is int).Select(item => (int)item.Tag).ToArray();
        var ok = recordingViewModel.EnsureRecordingMidiInput(
            SelectedLiveMidiInput,
            inputs,
            deviceId => SelectLiveMidiInput(deviceId),
            UiLocalization.GetResource("Recording_NoMidiInputFound"),
            UiLocalization.GetResource("Recording_SelectMidiInputFirst"),
            out var openDropDown);
        if (openDropDown) LiveMidiCombo.IsDropDownOpen = true;
        return ok;
    }

    private void RefreshMidiInputs_Click(object sender, RoutedEventArgs e)
    {
        if (isMidiTrackRecording || midiFinalizing) return;
        var previous = SelectedLiveMidiInput;
        RefreshLiveMidiDevices();
        SelectLiveMidiInput(previous);
    }
}