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
    private bool ConfirmCloseAllDocuments()
    {
        foreach (var candidate in openDocuments.ToList())
        {
            if (multitrack.Tracks.Any(track => track.Clips.Any(clip => ReferenceEquals(clip.Source, candidate))) || projectWorkspace.RetainsSource(candidate)) continue;
            if (!candidate.IsModified) continue;
            var prompt = ShowSavePrompt(candidate.DisplayName);
            if (prompt == SavePromptResult.Cancel) return false;
            if (prompt == SavePromptResult.Save)
            {
                ActivateDocument(candidate);
                if (!SaveCurrent()) return false;
            }
        }
        foreach (var candidate in openDocuments) ResolveDocumentRecovery(candidate);
        return true;
    }

    private bool ConfirmDocumentClose(AudioDocument documentToClose)
    {
        if (ReferenceEquals(clipEditSession?.WorkingDocument, documentToClose))
        { HintText.Content = UiLocalization.GetResource("Ui_ChooseBackMultitrackDiscard"); return false; }
        if (recorder.IsRecording && ReferenceEquals(documentToClose, recordingTargetDocument))
        {
            HintText.Content = UiLocalization.GetResource("Ui_TheRecordingTargetDocument");
            return false;
        }
        if (documentToClose.IsModified && !projectManagedDocuments.Contains(documentToClose))
        {
            var prompt = ShowSavePrompt(documentToClose.DisplayName);
            if (prompt == SavePromptResult.Cancel) return false;
            if (prompt == SavePromptResult.Save)
            {
                ActivateDocument(documentToClose);
                if (!SaveCurrent()) return false;
            }
        }
        return true;
    }
    private bool RequestCloseDocument(AudioDocument documentToClose, bool removeProjectClips = false, bool alreadyConfirmed = false)
    {
        if (!alreadyConfirmed && !ConfirmDocumentClose(documentToClose)) return false;
        var index = openDocuments.IndexOf(documentToClose);
        if (index < 0) return true;
        ResolveDocumentRecovery(documentToClose);
        StopPlayback();
        if (removeProjectClips && multitrack.RemoveSource(documentToClose) > 0)
        {
            if (selectedTrack is not null && !multitrack.Tracks.Contains(selectedTrack)) selectedTrack = multitrack.Tracks.FirstOrDefault();
            multitrackDirty = true;
            RefreshMultitrack();
        }
        openDocuments.RemoveAt(index);
        Sequencer.ClearCopiedSource(documentToClose);
        var isUsedInMultitrack = multitrack?.Tracks.Any(t => t.Clips.Any(c => ReferenceEquals(c.Source, documentToClose))) == true;
        if (isUsedInMultitrack || projectWorkspace.RetainsSource(documentToClose))
            projectWorkspace.RetireDocument(documentToClose);
        else
        {
            documentToClose.Dispose();
        }
        if (openDocuments.Count == 0)
        {
            document = null;
            Waveform.SetAudio(Array.Empty<float>(), 1, 44100);
            RefreshDocumentTabs();
            StartText.Content = UiLocalization.GetResource("Selection_StartEmpty");
            EndText.Content = UiLocalization.GetResource("Selection_EndEmpty");
            SelectionText.Content = UiLocalization.GetResource("Selection_DurationEmpty");
            SampleText.Content = UiLocalization.GetResource("Selection_SamplesEmpty");
            RefreshDocumentInfo();
            RefreshFileList();
            UpdateUndoRedoState();
        }
        else
        {
            var nextIndex = Math.Clamp(index, 0, openDocuments.Count - 1);
            ActivateDocument(openDocuments[nextIndex]);
        }
        return true;
    }

    private void Document_PeakCacheReady(object? sender, EventArgs e)
    {
        if (sender is not AudioDocument source) return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (ReferenceEquals(document, source)) Waveform.SetPeakCache(source.PeakCache);
        }));
    }

    private void Document_SpectrogramReady(object? sender, EventArgs e)
    {
        if (sender is not AudioDocument source) return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (ReferenceEquals(document, source)) Waveform.SetSpectrogram(source.Spectrogram);
        }));
    }

    private void Save_Click(object sender, RoutedEventArgs e) => SaveCurrent();

    private void ToolbarSave_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(ToolbarSaveAsync, nameof(ToolbarSave_Click), this);

    private async Task ToolbarSaveAsync()
    {
        if (clipEditSession is not null)
        { if (await ResolveClipSessionAsync(true, true)) await SaveProjectAsync(false); return; }
        if (MultitrackPanel.Visibility == Visibility.Visible)
            await SaveProjectAsync(false);
        else
            SaveCurrent();
    }

    private void ResolveDocumentRecovery(AudioDocument savedOrClosed) =>
        UiAsyncRunner.FireAndForget(() => ResolveDocumentRecoveryAsync(savedOrClosed), nameof(ResolveDocumentRecovery), this);

    private async Task ResolveDocumentRecoveryAsync(AudioDocument savedOrClosed)
    {
        if (!documentRecoveryIds.Remove(savedOrClosed, out var identity)) return;
        try { await ProjectRecovery.ResolveAsync(identity, CancellationToken.None); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        { HintText.Content = UiLocalization.Format("MainWindow_Recovery_Incomplete", exception.Message); }
    }

    private bool SaveCurrent()
    {
        if (document is null)
        {
            HintText.Content = UiLocalization.GetResource("MainWindow_NoFileLoaded");
            return false;
        }
        var extension = Path.GetExtension(document.SourcePath);
        if (!string.IsNullOrWhiteSpace(document.SourcePath) &&
            string.Equals(extension, ".wav", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                document.SaveInSourceWaveFormat(document.SourcePath);
                document.MarkSaved();
                ResolveDocumentRecovery(document);
                RefreshFileList();
                HintText.Content = UiLocalization.Format("MainWindow_File_SavedPath", document.SourcePath);
                return true;
            }
            catch (Exception exception)
            {
                AppDialog.ShowError(this, UiLocalization.Format("MainWindow_SaveFailed", exception.Message));
                return false;
            }
        }
        if (string.IsNullOrWhiteSpace(document.SourcePath) && !string.IsNullOrWhiteSpace(appSettings.WavesDirectory))
        {
            try
            {
                Directory.CreateDirectory(appSettings.WavesDirectory);
                // Generated names may contain an extension before a suffix ("loop.wav – Teil 2").
                // GetFileNameWithoutExtension would collapse all such parts to "loop".
                var name = StandaloneSaveNaming.WaveBaseName(document.DisplayName);
                var target = Path.Combine(appSettings.WavesDirectory, SanitizeFileName(name) + ".wav");
                if (File.Exists(target)) return SaveAsCurrent();
                document.SaveAsWave(target, 24);
                document.UpdateSourcePath(target);
                document.MarkSaved();
                ResolveDocumentRecovery(document);
                RecordRecentAudio(target);
                RefreshFileList();
                HintText.Content = UiLocalization.Format("MainWindow_File_SavedPath", target);
                return true;
            }
            catch (Exception exception)
            {
                AppDialog.ShowError(this, UiLocalization.Format("MainWindow_SaveFailed", exception.Message));
                return false;
            }
        }
        return SaveAsCurrent();
    }

    private void SaveAs_Click(object sender, RoutedEventArgs e) => SaveAsCurrent();

    private bool SaveAsCurrent()
    {
        if (document is null)
        {
            HintText.Content = UiLocalization.GetResource("MainWindow_NoFileLoaded");
            return false;
        }
        var editedSuffix = UiLocalization.GetResource("MainWindow_EditedWav");
#if BETA_PROFILE && !COMPRESSED_AUDIO
        var dialog = new SaveFileDialog { Filter = "WAV 16-Bit PCM|*.wav|WAV 24-Bit PCM|*.wav|WAV 32-Bit Float|*.wav", FilterIndex = 2, FileName = $"{Path.GetFileNameWithoutExtension(document.DisplayName)}{editedSuffix}" };
#else
        var dialog = new SaveFileDialog { Filter = "WAV 16-Bit PCM|*.wav|WAV 24-Bit PCM|*.wav|WAV 32-Bit Float|*.wav|MP3 192 kBit/s|*.mp3|MP3 320 kBit/s|*.mp3|FLAC|*.flac|OGG Vorbis|*.ogg|Opus|*.opus", FilterIndex = 2, FileName = $"{Path.GetFileNameWithoutExtension(document.DisplayName)}{editedSuffix}" };
#endif
        if (Directory.Exists(appSettings.WavesDirectory)) dialog.InitialDirectory = appSettings.WavesDirectory;
        AddLibraryPlaces(dialog);
        if (dialog.ShowDialog(this) != true) return false;
        try
        {
            switch (dialog.FilterIndex)
            {
                case 4: document.SaveAsMp3(dialog.FileName, 192); break;
                case 5: document.SaveAsMp3(dialog.FileName, 320); break;
                case 6: document.SaveAsFlac(dialog.FileName); break;
                case 7: document.SaveAsOgg(dialog.FileName); break;
                case 8: document.SaveAsOpus(dialog.FileName); break;
                default:
                    var bits = dialog.FilterIndex switch { 1 => 16, 3 => 32, _ => 24 };
                    document.SaveAsWave(dialog.FileName, bits);
                    break;
            }
            document.UpdateSourcePath(dialog.FileName);
            document.MarkSaved();
            ResolveDocumentRecovery(document);
            RefreshFileList();
            HintText.Content = UiLocalization.Format("MainWindow_File_SavedName", Path.GetFileName(dialog.FileName));
            return true;
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, UiLocalization.Format("MainWindow_TheFileCouldNot_2", exception.Message));
            return false;
        }
    }

    private void Export_Click(object sender, RoutedEventArgs e) => ExportCurrent();

    private void ExportCurrent() =>
        UiAsyncRunner.FireAndForget(ExportCurrentAsync, nameof(ExportCurrent), this);

    private async Task ExportCurrentAsync()
    {
        if (document is null)
        {
            HintText.Content = UiLocalization.GetResource("MainWindow_NoFileLoaded");
            return;
        }
        var exportDocument = document;
        var selection = Waveform.GetSelection();
        var dialog = new ExportDialog(this, exportDocument, selection);
        if (dialog.ShowDialog() != true) return;
        // Snapshot WPF control values on their dispatcher before rendering off-thread.
        var format = dialog.Format;
        var exportSelection = dialog.ExportSelection;
        var targetPath = dialog.TargetPath;
        var bitRate = dialog.BitRate;
        var vbrQuality = dialog.VbrQuality;
        var bitsPerSample = dialog.BitsPerSample;
        var saveToLibrary = dialog.SaveToLibrary;
        StopPlayback();
        var workspace = Content as UIElement;
        if (workspace is not null) workspace.IsEnabled = false;
        HintText.Content = UiLocalization.GetResource("Ui_RenderingExport");
        try
        {
            await Task.Run(() =>
            {
                switch (format)
                {
                    case ExportFormat.Mp3:
                        if (exportSelection) exportDocument.SaveRangeAsMp3(targetPath, selection!.Value.StartSample, selection.Value.Length, bitRate);
                        else exportDocument.SaveAsMp3(targetPath, bitRate);
                        break;
                    case ExportFormat.Flac:
                        if (exportSelection) exportDocument.SaveRangeAsFlac(targetPath, selection!.Value.StartSample, selection.Value.Length);
                        else exportDocument.SaveAsFlac(targetPath);
                        break;
                    case ExportFormat.Ogg:
                        if (exportSelection) exportDocument.SaveRangeAsOgg(targetPath, selection!.Value.StartSample, selection.Value.Length, vbrQuality);
                        else exportDocument.SaveAsOgg(targetPath, vbrQuality);
                        break;
                    case ExportFormat.Opus:
                        if (exportSelection) exportDocument.SaveRangeAsOpus(targetPath, selection!.Value.StartSample, selection.Value.Length, vbrQuality);
                        else exportDocument.SaveAsOpus(targetPath, vbrQuality);
                        break;
                    default:
                        if (exportSelection) exportDocument.SaveRangeAsWave(targetPath, selection!.Value.StartSample, selection.Value.Length, bitsPerSample);
                        else exportDocument.SaveAsWave(targetPath, bitsPerSample);
                        break;
                }
            });
            HintText.Content = UiLocalization.Format("MainWindow_File_ExportedName", Path.GetFileName(targetPath));
            if (saveToLibrary) HintText.Content = await SaveToLibraryAsync(targetPath);
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, UiLocalization.Format("MainWindow_ExportFailed", exception.Message));
            HintText.Content = UiLocalization.GetResource("Ui_ExportFailed");
        }
        finally { if (workspace is not null) workspace.IsEnabled = true; }
    }


}
