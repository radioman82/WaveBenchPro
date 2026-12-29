using Microsoft.Win32;
using NAudio.CoreAudioApi;
using NAudio.Midi;
using NAudio.Vst3;
using NAudio.Wave;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace WaveBenchPro;

public partial class MainWindow
{
    private void SequencerHorizontalIn_Click(object sender, RoutedEventArgs e) => Sequencer.ZoomHorizontal(1.25);
    private void SequencerHorizontalOut_Click(object sender, RoutedEventArgs e) => Sequencer.ZoomHorizontal(1 / 1.25);
    private void SequencerVerticalIn_Click(object sender, RoutedEventArgs e) => Sequencer.ZoomVertical(1.25);
    private void SequencerVerticalOut_Click(object sender, RoutedEventArgs e) => Sequencer.ZoomVertical(1 / 1.25);

    private void JumpToStart_Click(object sender, RoutedEventArgs e) => JumpToBoundary(false);
    private void JumpToEnd_Click(object sender, RoutedEventArgs e) => JumpToBoundary(true);

    private void JumpToBoundary(bool end)
    {
        if (!ProjectIoAvailable()) return;
        StopPlayback();
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            var frame = end ? multitrack.TimelineFrames : 0;
            Sequencer.PositionSeconds = frame / (double)multitrack.SampleRate;
            multitrack.CursorPosition = frame;
            multitrackDirty = true;
        }
        else if (document is not null)
        {
            Waveform.SetCursor(end ? document.FrameCount : 0);
        }
        UpdateSelectionText();
        HintText.Content = UiLocalization.GetResource(end ? "Ui_CursorAtEnd" : "Ui_CursorAtStart");
    }

}