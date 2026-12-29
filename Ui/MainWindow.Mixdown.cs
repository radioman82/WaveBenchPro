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
    private readonly MixdownService mixdownService = new();

    private bool CheckProjectMediaBeforeExport()
    {
        var issues = ProjectStorage.ValidateProjectMedia(multitrack);
        if (issues.Count == 0) return true;
        var summary = string.Join("\n", issues.Take(8).Select(i => UiLocalization.Format("MainWindow_Dialog_MediaIssueLine", i.TrackName, i.ClipIndex, i.ClipName, i.Reason)));
        var more = issues.Count > 8 ? UiLocalization.Format("MainWindow_Dialog_MediaIssueMore", issues.Count - 8) : "";
        MessageBox.Show(this, UiLocalization.Format("MainWindow_Dialog_ExportBlocked", summary, more), "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Warning);
        HintText.Content = UiLocalization.GetResource("Ui_ExportStoppedDueMissing");
        return false;
    }

    private void Mixdown_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(MixdownAsync, nameof(Mixdown_Click), this);

    private async Task MixdownAsync()
    {
        if (preparingMultitrack) return;
        if (!CheckProjectMediaBeforeExport()) return;
        StopPlayback();
        var workspace = Content as UIElement;
        if (workspace is not null) workspace.IsEnabled = false;
        HintText.Content = UiLocalization.GetResource("Ui_RenderingMultitrackMixdown");
        try
        {
            var result = await MixdownService.RenderInMemoryAsync(() => multitrack.RenderMixdown());
            if (result.Status == MixdownStatus.Succeeded && result.Value is not null)
            {
                var mix = AudioDocument.FromSamples(result.Value, 2, multitrack.SampleRate, "Mixdown.wav");
                openDocuments.Add(mix);
                ActivateDocument(mix);
                await EditViewAsync();
                HintText.Content = UiLocalization.GetResource("Ui_MixdownCreatedOriginalTracks");
            }
            else if (result.Status == MixdownStatus.Failed)
            {
                AppDialog.ShowError(this, UiLocalization.Format("MainWindow_MixdownFailed", result.ErrorMessage, (result.CleanupError is null ? "" : $"\n\n{result.CleanupError}")), "Mixdown");
            }
        }
        finally { if (workspace is not null) workspace.IsEnabled = true; }
    }

    private void StreamingMixdown_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(StreamingMixdownAsync, nameof(StreamingMixdown_Click), this);

    private async Task StreamingMixdownAsync()
    {
        if (preparingMultitrack) return;
        if (!CheckProjectMediaBeforeExport()) return;
        var filter = "WAV-Audio (*.wav)|*.wav";
#if !BETA_PROFILE || COMPRESSED_AUDIO
        filter += "|MP3-Audio (*.mp3)|*.mp3|FLAC-Audio (*.flac)|*.flac|OGG Vorbis (*.ogg)|*.ogg|Opus (*.opus)|*.opus";
#endif
        var dialog = new SaveFileDialog { Filter = filter, FileName = "Mixdown.wav", AddExtension = true };
        if (dialog.ShowDialog(this) != true) return;
        StopPlayback();
        using var cancellation = new CancellationTokenSource();
        var bar = new ProgressBar { Minimum = 0, Maximum = 100, Height = 18, Margin = new Thickness(16) };
        var cancel = new Button { Content = UiLocalization.GetResource("Common_Cancel"), Width = 110, Margin = new Thickness(16) };
        var panel = new StackPanel();
        panel.Children.Add(bar);
        panel.Children.Add(cancel);
        var progressWindow = new Window { Title = UiLocalization.GetResource("MainWindow_Mixdown_ProgressTitle"), Owner = this, Width = 360, Height = 150, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, Content = panel };
        cancel.Click += (_, _) => { cancel.IsEnabled = false; cancellation.Cancel(); };
        var finished = false;
        progressWindow.Closing += (_, args) => { if (!finished) { args.Cancel = true; cancellation.Cancel(); cancel.IsEnabled = false; } };
        var workspace = Content as UIElement;
        if (workspace is not null) workspace.IsEnabled = false;
        preparingMultitrack = true;
        progressWindow.Show();
        var progress = new Progress<double>(value => bar.Value = value * 100);
        try
        {
            var result = await mixdownService.RenderStreamingAsync(
                dialog.FileName,
                (wavePath, ct, prog) => Task.Run(() => BlockMixdownRenderer.WriteWave(multitrack, wavePath, ct, prog), ct),
                (wavePath, destPath, targetExt, ct) => Task.Run(() =>
                {
                    using var mixDoc = AudioDocument.Load(wavePath);
                    switch (targetExt)
                    {
                        case ".mp3": mixDoc.SaveAsMp3(destPath); break;
                        case ".flac": mixDoc.SaveAsFlac(destPath); break;
                        case ".ogg": mixDoc.SaveAsOgg(destPath); break;
                        case ".opus": mixDoc.SaveAsOpus(destPath); break;
                        default: throw new NotSupportedException($"Format '{targetExt}' wird nicht unterstützt.");
                    }
                }, ct),
                progress,
                cancellation.Token);

            switch (result.Status)
            {
                case MixdownStatus.Succeeded:
                    HintText.Content = UiLocalization.Format("MainWindow_Mixdown_SavedFormat", result.FormatLabel);
                    break;
                case MixdownStatus.Cancelled:
                    HintText.Content = UiLocalization.GetResource("Ui_MixdownCancelled");
                    if (result.CleanupError is not null)
                        AppDialog.ShowWarning(this, result.CleanupError, "Mixdown");
                    break;
                default:
                    AppDialog.ShowError(this, UiLocalization.Format("MainWindow_MixdownFailed", result.ErrorMessage, (result.CleanupError is null ? "" : $"\n\n{result.CleanupError}")), "Mixdown");
                    break;
            }
        }
        finally
        {
            finished = true;
            progressWindow.Close();
            preparingMultitrack = false;
            if (workspace is not null) workspace.IsEnabled = true;
        }
    }

}
