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
    private void Welcome_Click(object sender, RoutedEventArgs e) => _ = ShowWelcomeDialogAsync();

    private async Task ShowWelcomeDialogAsync()
    {
        var dialog = new WelcomeWindow(
            this,
            appSettings.HideWelcomeOnStartup,
            lang => SetUiLanguage(lang),
            () => AudioHardware_Click(this, new RoutedEventArgs()));
        dialog.ShowDialog();
        if (dialog.DontShowAgain != appSettings.HideWelcomeOnStartup)
        {
            var fresh = AppSettings.Load();
            fresh.HideWelcomeOnStartup = dialog.DontShowAgain;
            fresh.Save();
            appSettings = fresh;
        }
        switch (dialog.SelectedAction)
        {
            case WelcomeAction.OpenAudioFile:
                EditView_Click(this, new RoutedEventArgs());
                Open_Click(this, new RoutedEventArgs());
                break;
            case WelcomeAction.NewMultitrackProject:
                NewProject_Click(this, new RoutedEventArgs());
                break;
            case WelcomeAction.OpenProject:
                OpenProject_Click(this, new RoutedEventArgs());
                break;
            case WelcomeAction.OpenDemoProject:
                try
                {
                    var demoPath = await DemoProjectBuilder.CreateOrLoadDemoProjectAsync();
                    await OpenProjectPathAsync(demoPath);
                    MultitrackView_Click(this, new RoutedEventArgs());
                    HintText.Content = UiLocalization.GetResource("MainWindow_DemoProjectLoadedPress");
                }
                catch (Exception ex)
                {
                    AppDialog.ShowWarning(this, ex.Message, UiLocalization.GetResource("MainWindow_DemoProject"));
                }
                break;
        }
    }

    private bool DisposeRecorderForClose()
    {
        try
        {
            recorder.Dispose();
            return true;
        }
        catch (Exception error)
        {
            // A confirmed stop permits normal application exit with the native driver
            // still owned by the process. An unconfirmed stop must keep the window live.
            var canClose = recorder.CanCloseWithRetainedCapture && !recorder.IsFinalizationPending;
            var message = canClose
                ? UiLocalization.GetResource("MainWindow_Dialog_DriverStoppedRetained")
                : UiLocalization.GetResource("MainWindow_Dialog_RecordingNotSafeToClose");
            MessageBox.Show(this, $"{message}\n\n{error.Message}", UiLocalization.GetResource("MainWindow_Dialog_RecordingTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return canClose;
        }
    }

    private async Task<T> RunProjectIoAsync<T>(Func<CancellationToken, Task<T>> operation)
    {
        using var cancellation = new CancellationTokenSource();
        var progress = new Window { Owner = this, Title = UiLocalization.GetResource("MainWindow_ProjectFile_Title"), Width = 390, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize };
        var content = new StackPanel { Margin = new Thickness(18) }; content.Children.Add(new TextBlock { Text = UiLocalization.GetResource("MainWindow_ProjectFile_Processing") });
        content.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 16, Margin = new Thickness(0, 12, 0, 12) });
        var cancel = new Button { Content = UiLocalization.GetResource("Common_Cancel") }; cancel.Click += (_, _) => { cancellation.Cancel(); cancel.IsEnabled = false; }; content.Children.Add(cancel); progress.Content = content;
        var finished = false; progress.Closing += (_, args) => { if (!finished) { cancellation.Cancel(); args.Cancel = true; cancel.IsEnabled = false; } };
        IsEnabled = false; projectProgressOwner = progress; progress.Show();
        try { return await operation(cancellation.Token); }
        finally { finished = true; projectProgressOwner = null; IsEnabled = true; progress.Close(); }
    }
    private SavePromptResult ShowSavePrompt(string displayName)
    {
        var dialog = new Window
        {
            Title = "WaveBench Pro",
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.WidthAndHeight,
            MinWidth = 360,
            ShowInTaskbar = false,
            Background = (Brush)FindResource("Surface"),
            Foreground = (Brush)FindResource("Text"),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13
        };
        var result = SavePromptResult.Cancel;
        var root = new StackPanel { Margin = new Thickness(18) };
        root.Children.Add(new TextBlock
        {
            Text = UiLocalization.Format("MainWindow_CloseWhatWouldYou", displayName),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 16)
        });
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var saveButton = new Button { Content = UiLocalization.GetResource("MainWindow_Save"), IsDefault = true, MinWidth = 100, FontSize = 13, Margin = new Thickness(0, 0, 8, 0) };
        var discardButton = new Button
        {
            Content = UiLocalization.GetResource("MainWindow_Close"),
            MinWidth = 100,
            FontSize = 13,
            Margin = new Thickness(0, 0, 8, 0),
            ToolTip = UiLocalization.GetResource("MainWindow_CloseWithoutSaving")
        };
        var cancelButton = new Button { Content = UiLocalization.GetResource("MainWindow_Cancel"), IsCancel = true, MinWidth = 100, FontSize = 13 };
        saveButton.Click += (_, _) => { result = SavePromptResult.Save; dialog.DialogResult = true; };
        discardButton.Click += (_, _) => { result = SavePromptResult.Discard; dialog.DialogResult = true; };
        cancelButton.Click += (_, _) => { result = SavePromptResult.Cancel; dialog.DialogResult = false; };
        buttons.Children.Add(saveButton);
        buttons.Children.Add(discardButton);
        buttons.Children.Add(cancelButton);
        root.Children.Add(buttons);
        dialog.Content = root;
        dialog.ShowDialog();
        return result;
    }

    private string? PromptMarkerName(string defaultName) =>
        PromptTextInput(
            UiLocalization.GetResource("MainWindow_AddMarker"),
            UiLocalization.GetResource("MainWindow_MarkerName"),
            defaultName);

    private string? PromptTextInput(string title, string label, string defaultText)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 340,
            Height = 145,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text")
        };
        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 6) });
        var box = new TextBox { Text = defaultText, Margin = new Thickness(0, 0, 0, 10) };
        box.SelectAll();
        panel.Children.Add(box);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = "OK", Width = 75, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = UiLocalization.GetResource("MainWindow_Cancel"), Width = 85, IsCancel = true };
        ok.Click += (_, _) => { dialog.DialogResult = true; dialog.Close(); };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        dialog.Content = panel;
        box.Focus();
        return dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(box.Text) ? box.Text.Trim() : null;
    }
    private void AudioHardware_Click(object sender, RoutedEventArgs e)
    {
        if (recorder.IsRecording || recordingStopPending || preparingMultitrack)
        { HintText.Content = UiLocalization.GetResource("Ui_PleaseStopRecordingPreparation"); return; }
        StopPlayback();
        if (hardwareLifetime.HasPending) return;
        var dialog = new AudioHardwareWindow { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            HintText.Content = UiLocalization.GetResource("Ui_AudioHardwareAssignmentSaved");
            HardwareStatusText.Text = UiLocalization.Format("MainWindow_Hardware_SelectedPendingRestart", AudioHardwareSettings.Output.Backend);
        }
    }
    private void HardwareChanged(AudioDeviceChange change)
    {
        if (recorder.IsRecording && recorder.HardwareStatus is { } input && AudioDeviceChangePolicy.RequiresStop(change, AudioHardwareSettings.Input, input, AudioDirection.Input))
        {
            AudioHardwareSettings.RequireReselection(AudioDirection.Input);
            recorder.DeviceLost(new IOException("Das Aufnahmegerät wurde entfernt oder sein Format geändert. Teilaufnahme sichern; Gerät erneut auswählen."));
        }
        var active = player as IAudioPlayback ?? previewPlayer as IAudioPlayback;
        if (active is not null && AudioDeviceChangePolicy.RequiresStop(change, AudioHardwareSettings.Output, active.Status, AudioDirection.Output))
        {
            AudioHardwareSettings.RequireReselection(AudioDirection.Output);
            StopPlayback();
            HardwareStatusText.Text = UiLocalization.GetResource("MainWindow_Hardware_DeviceChanged");
        }
    }
    private void MasterEffects_Click(object sender, RoutedEventArgs e)
    {
        if (!ProjectIoAvailable() || clipEditSession is not null) return;
        var restoreLive = liveTrackPreview is not null;
        var restartBlock = blockPlayback is not null;
        var restartCursor = Sequencer.PositionSeconds;
        if (isPlaying || preparingMultitrack) StopEffectsPreview();
        var dialog = new TrackEffectsWindow(this, multitrack,
            () => { multitrackDirty = true; multitrackMixer?.UpdateMasterEffects(multitrack); RestartBlockPlayback(); Sequencer.SetProject(multitrack); },
            () => { if (!isPlaying) PlayMultitrack_Click(this, new RoutedEventArgs()); },
            StopEffectsPreview, vstEffects, plugin =>
            {
                if (plugin is null) { StopPreview(); return; }
                var selection = Sequencer.GetPlaybackRange();
                var start = selection?.Start ?? CurrentInsertFrame;
                StopEffectsPreview();
                StartLiveVstPreview(plugin, MasterEffectPreview.Render(multitrack, start, selection?.Count), multitrack.SampleRate);
                Sequencer.PositionSeconds = start / (double)multitrack.SampleRate;
            });
        dialog.ShowDialog();
        Sequencer.SetProject(multitrack);
        if (restartBlock) _ = PlayBlockMultitrackAsync((long)(restartCursor * multitrack.SampleRate));
        else if (restoreLive && !isPlaying) ArmLiveTrackInstrument();
    }

    private void InstallMcpClient_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem item || item.Tag is not string tag || !Enum.TryParse<WaveBenchPro.Mcp.McpClientTarget>(tag, out var target))
            return;
        try
        {
            var preview = WaveBenchPro.Mcp.McpClientInstaller.PreviewInstall(target);
            var confirm = AppDialog.ConfirmYesNo(this,
                UiLocalization.Format("MainWindow_ConfigureWaveBenchProMCP", preview.ClientName, preview.ConfigPath, preview.CommandLine),
                UiLocalization.GetResource("MainWindow_ConfigureAIMCPServer"));
            if (confirm != MessageBoxResult.Yes) return;

            var result = WaveBenchPro.Mcp.McpClientInstaller.Install(target);
            HintText.Content = UiLocalization.Format("MainWindow_Mcp_Configured", result.ClientName, result.ConfigPath);
            AppDialog.ShowInfo(this,
                UiLocalization.Format("MainWindow_WaveBenchProMCPServer", result.ClientName, result.ConfigPath, result.CommandLine),
                UiLocalization.GetResource("MainWindow_AIMCPServer"));
        }
        catch (Exception ex)
        {
            AppDialog.ShowError(this, UiLocalization.Format("MainWindow_MCPSetupFailed", ex.Message), UiLocalization.GetResource("MainWindow_AIMCPServer"));
        }
    }

    private void McpServerDialog_Click(object sender, RoutedEventArgs e)
    {
        var window = new McpServerWindow { Owner = this };
        window.ShowDialog();
    }
}
