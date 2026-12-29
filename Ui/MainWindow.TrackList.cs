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
    private void AddTrack_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(AddTrackAsync, nameof(AddTrack_Click), this);

    private async Task AddTrackAsync()
    {
        if (!ProjectIoAvailable() || !await EnsureImportProjectAsync()) return;
        projectWorkspace.ExecuteProject(new("add_track"));
        selectedTrack = multitrack.Tracks.Last();
        RefreshMultitrack();
        Sequencer.SelectTrack(selectedTrack);
        HintText.Content = UiLocalization.GetResource("Ui_NewEmptyTrackCreated");
    }

    private void ApplyBpm_Click(object sender, RoutedEventArgs e)
    {
        if (!double.TryParse(BpmText.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var bpm))
        { HintText.Content = UiLocalization.GetResource("Ui_PleaseEnterBPMAs"); return; }
        try
        {
            if (Math.Abs(multitrack.Bpm - bpm) < 0.0001) return;
            StopPlayback();
            multitrack.SetBpm(bpm);
            multitrackDirty = true;
            BpmText.Text = multitrack.Bpm.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
            RefreshMultitrack();
            HintText.Content = UiLocalization.Format("MainWindow_Grid_BpmSet", multitrack.Bpm);
        }
        catch (ArgumentOutOfRangeException) { HintText.Content = UiLocalization.GetResource("Ui_BPMMustBetween30"); }
    }

    private void Bpm_LostFocus(object sender, RoutedEventArgs e) => ApplyBpm_Click(sender, e);

    private void Bpm_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        e.Handled = true;
        ApplyBpm_Click(sender, new RoutedEventArgs());
    }

    private void TrackLane_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent("WaveBench.AudioDocument") ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void TrackLane_Drop(object sender, DragEventArgs e)
    {
        if (sender is not Canvas lane || lane.DataContext is not MultitrackTrack track || e.Data.GetData("WaveBench.AudioDocument") is not AudioDocument source) return;
        const double pixelsPerBeat = 80;
        var beat = Math.Round(Math.Max(0, e.GetPosition(lane).X / pixelsPerBeat));
        multitrack.PutClipOnBeat(track, source, beat);
        selectedTrack = track;
        RefreshMultitrack();
        HintText.Content = UiLocalization.Format("MainWindow_Clip_PlacedOnTrack", source.DisplayName, track.Name, beat + 1);
        e.Handled = true;
    }

    private void RemoveTrack_Click(object sender, RoutedEventArgs e)
    {
        if (selectedTrack is null) { HintText.Content = UiLocalization.GetResource("Ui_PleaseClickTrackFirst"); return; }
        multitrack.Remove(selectedTrack);
        selectedTrack = multitrack.Tracks.LastOrDefault();
        RefreshMultitrack();
    }

    private void TrackMute_Click(object sender, RoutedEventArgs e) { if (sender is FrameworkElement { DataContext: MultitrackTrack track }) { selectedTrack = track; RefreshMultitrack(); } }
    private void TrackSolo_Click(object sender, RoutedEventArgs e) { if (sender is FrameworkElement { DataContext: MultitrackTrack track }) { selectedTrack = track; RefreshMultitrack(); } }
    private void TrackGain_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) { if (sender is FrameworkElement { DataContext: MultitrackTrack track }) { track.Gain = e.NewValue; selectedTrack = track; } }
    private void TrackPan_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) { if (sender is FrameworkElement { DataContext: MultitrackTrack track }) { track.Pan = e.NewValue; selectedTrack = track; } }
    private void Track_Selected(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: MultitrackTrack track })
        {
            selectedTrack = track;
            HintText.Content = UiLocalization.Format("MainWindow_Track_Selected", track.Name);
        }
    }

}
