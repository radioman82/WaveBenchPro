using System.Windows;
using System.Windows.Controls;

namespace WellenEditor;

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
        if (SelectedLiveMidiInput.HasValue) return true;
        var inputs = LiveMidiCombo.Items.OfType<ComboBoxItem>().Where(item => item.Tag is int).ToArray();
        if (inputs.Length == 1)
        {
            // R is an explicit request to play/record this track, unlike inserting
            // a batch of instruments, which must never create native instances.
            SelectLiveMidiInput((int)inputs[0].Tag);
            return true;
        }
        HintText.Content = inputs.Length == 0
            ? "Kein MIDI-Eingang gefunden. Keyboard anschließen und Optionen → MIDI-Eingänge aktualisieren wählen."
            : "Zum Aufnehmen bitte den MIDI-Eingang oben auswählen und R erneut drücken.";
        if (inputs.Length > 1) LiveMidiCombo.IsDropDownOpen = true;
        return false;
    }

    private void RefreshMidiInputs_Click(object sender, RoutedEventArgs e)
    {
        if (isMidiTrackRecording || midiFinalizing) return;
        var previous = SelectedLiveMidiInput;
        RefreshLiveMidiDevices();
        SelectLiveMidiInput(previous);
    }
}
