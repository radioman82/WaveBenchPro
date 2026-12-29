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
        var track = tracksViewModel.AddTrack(projectWorkspace, UiLocalization.GetResource("Ui_NewEmptyTrackCreated"));
        RefreshMultitrack();
        Sequencer.SelectTrack(track);
    }

    private void ApplyBpm_Click(object sender, RoutedEventArgs e)
    {
        var status = tracksViewModel.TryApplyBpm(
            multitrack,
            BpmText.Text,
            System.Globalization.CultureInfo.CurrentCulture,
            StopPlayback,
            out var formattedBpm,
            UiLocalization.GetResource("Ui_PleaseEnterBPMAs"),
            UiLocalization.GetResource("Ui_BPMMustBetween30"),
            bpm => UiLocalization.Format("MainWindow_Grid_BpmSet", bpm));
        if (status != BpmApplyStatus.Applied) return;
        multitrackDirty = true;
        BpmText.Text = formattedBpm;
        RefreshMultitrack();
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
        if (tracksViewModel.RemoveSelectedTrack(multitrack, UiLocalization.GetResource("Ui_PleaseClickTrackFirst")))
            RefreshMultitrack();
    }

    private void TrackMute_Click(object sender, RoutedEventArgs e) { if (sender is FrameworkElement { DataContext: MultitrackTrack track }) { tracksViewModel.SelectTrack(track); RefreshMultitrack(); } }
    private void TrackSolo_Click(object sender, RoutedEventArgs e) { if (sender is FrameworkElement { DataContext: MultitrackTrack track }) { tracksViewModel.SelectTrack(track); RefreshMultitrack(); } }
    private void TrackGain_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) { if (sender is FrameworkElement { DataContext: MultitrackTrack track }) tracksViewModel.SetTrackGain(track, e.NewValue); }
    private void TrackPan_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) { if (sender is FrameworkElement { DataContext: MultitrackTrack track }) tracksViewModel.SetTrackPan(track, e.NewValue); }
    private void Track_Selected(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: MultitrackTrack track })
            tracksViewModel.SelectTrack(track, name => UiLocalization.Format("MainWindow_Track_Selected", name));
    }

}