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
    private void NewProject_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => CreateNewProjectAsync(), nameof(NewProject_Click), this);

    private async Task<bool> CreateNewProjectAsync(bool keepOpenDocuments = false)
    {
        if (!ProjectIoAvailable()) return false;

        var targetDir = ProjectIoService.ResolveTargetDirectory(
            multitrackProjectPath, appSettings.ProjectsDirectory, AppContext.BaseDirectory, new PhysicalProjectFileSystem());
        var (defaultName, _) = projectsService.AllocateDefaultProjectName(targetDir, i => UiLocalization.Format("MainWindow_NewProject", i));

        var win = new Window
        {
            Title = UiLocalization.GetResource("MainWindow_CreateNewProject"),
            Width = 360,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text")
        };
        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(new TextBlock { Text = UiLocalization.GetResource("MainWindow_ProjectName"), Margin = new Thickness(0, 0, 0, 6) });
        var nameBox = new TextBox { Text = defaultName, MaxLength = 200, Margin = new Thickness(0, 0, 0, 12) };
        nameBox.SelectAll();
        panel.Children.Add(nameBox);
        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = UiLocalization.GetResource("MainWindow_Create"), Width = 95, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = UiLocalization.GetResource("MainWindow_Cancel"), Width = 85, IsCancel = true };
        ok.Click += (_, _) => { win.DialogResult = true; win.Close(); };
        btns.Children.Add(ok); btns.Children.Add(cancel);
        panel.Children.Add(btns);
        win.Content = panel;
        nameBox.Focus();
        win.Loaded += (_, _) => { nameBox.Focus(); nameBox.SelectAll(); };
        if (win.ShowDialog() != true) return false;

        var newPath = projectsService.AllocateUniqueProjectPath(targetDir, nameBox.Text, defaultName, SanitizeFileName);

        if (!keepOpenDocuments && !await ConfirmProjectDiscardAsync()) return false;
        if (!await StopForProjectAsync()) return false;
        var previousPath = multitrackProjectPath;

        var independentDocuments = keepOpenDocuments ? null : IndependentDocuments();
        var createResult = await RunProjectIoAsync(
            token => ProjectIoService.CreateAsync(ct => projectWorkspace.CreateAsync(newPath, ct), token));
        if (createResult.Status == ProjectIoStatus.Cancelled)
        {
            HintText.Content = UiLocalization.GetResource("Ui_ProjectCreationCancelledCurrent");
            return false;
        }
        if (createResult.Status == ProjectIoStatus.Failed)
        {
            AppDialog.ShowError(this, UiLocalization.Format("MainWindow_CouldNotCreateNew", createResult.ErrorMessage));
            return false;
        }
        projectsViewModel.AddSessionProject(previousPath);
        selectedTrack = null;
        if (independentDocuments is not null) ResetOpenDocumentsForProject(independentDocuments);
        loopPlaybackEnabled = false; LoopButton.IsChecked = false; loopStartFrame = 0; loopFrameCount = 0;
        RecordRecentProject(newPath);
        RefreshMultitrack();
        MultitrackView_Click(this, new RoutedEventArgs());
        RefreshEditingContext();
        HintText.Content = UiLocalization.Format("MainWindow_Project_NewCreated", multitrack.Name);
        return true;
    }

    private void OpenProject_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(OpenProjectAsync, nameof(OpenProject_Click), this);

    private async Task OpenProjectAsync()
    {
        if (!await ConfirmProjectDiscardAsync()) return;
        var dialog = new OpenFileDialog
        {
            Title = UiLocalization.GetResource("MainWindow_OpenProject"),
            Filter = UiLocalization.GetResource("MainWindow_WaveBenchProjectWbproj")
        };
        var initialProjDir = Directory.Exists(appSettings.LastOpenedProjectDirectory) ? appSettings.LastOpenedProjectDirectory
            : (Directory.Exists(appSettings.ProjectsDirectory) ? appSettings.ProjectsDirectory : null);
        if (initialProjDir is not null) dialog.InitialDirectory = initialProjDir;
        if (dialog.ShowDialog(this) != true) return;
        await OpenProjectPathAsync(dialog.FileName);
    }

    private void SaveProject_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => SaveProjectAsync(false), nameof(SaveProject_Click), this);
    private void SaveProjectAs_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => SaveProjectAsync(true), nameof(SaveProjectAs_Click), this);
    private void SaveProjectPortable_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => SaveProjectAsync(true, ProjectSaveMode.Portable), nameof(SaveProjectPortable_Click), this);
    private async Task<bool> SaveProjectAsync(bool saveAs, ProjectSaveMode? selectedMode = null)
    {
        if (clipEditSession is not null && !await ResolveClipSessionAsync(true, true)) return false;
        if (!ProjectIoAvailable()) return false;
        var path = multitrackProjectPath; var mode = selectedMode ?? projectWorkspace.Mode;
        if (!saveAs && !string.IsNullOrWhiteSpace(multitrackProjectPath) &&
            ProjectFileGuard.HasChangedExternally(multitrackProjectPath, _loadedProjectStamp))
        {
            var overwrite = AppDialog.ConfirmYesNo(
                this,
                UiLocalization.Format("ProjectFileGuard_ExternalChangeOverwrite", Path.GetFileName(multitrackProjectPath)),
                UiLocalization.GetResource("ProjectFileGuard_Title"));
            if (overwrite != MessageBoxResult.Yes) return false;
        }
        if (saveAs || string.IsNullOrWhiteSpace(multitrackProjectPath))
        {
            if (!saveAs && !string.IsNullOrWhiteSpace(appSettings.ProjectsDirectory))
            {
                Directory.CreateDirectory(appSettings.ProjectsDirectory);
                path = Path.Combine(appSettings.ProjectsDirectory, SanitizeFileName(multitrack.Name) + ".wbproj");
            }
            else
            {
                var initialDir = Directory.Exists(appSettings.ProjectsDirectory) ? appSettings.ProjectsDirectory
                    : (Directory.Exists(appSettings.LastOpenedProjectDirectory) ? appSettings.LastOpenedProjectDirectory
                       : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
                var isPortable = selectedMode == ProjectSaveMode.Portable || (selectedMode is null && projectWorkspace.Mode == ProjectSaveMode.Portable);
                var dialog = new ProjectSaveAsDialog(this, initialDir, multitrack.Name + ".wbproj", isPortable);
                if (dialog.ShowDialog() != true || dialog.SelectedPath is null) return false;
                path = dialog.SelectedPath;
            }
        }
        try
        {
            if (mode == ProjectSaveMode.Portable)
            {
                var bytes = ProjectIoService.EstimatePortableBytes(multitrack);
                if (bytes > 64L * 1024 * 1024 && AppDialog.ConfirmYesNo(this, UiLocalization.Format("MainWindow_ThePortableCopyRequires", bytes / 1048576d), UiLocalization.GetResource("MainWindow_PortableProject")) != MessageBoxResult.Yes) return false;
            }
            CaptureProjectView();
            HintText.Content = UiLocalization.GetResource("Ui_SavingProject");
            var saveResult = await RunProjectIoAsync(token => ProjectIoService.SaveAsync(ct => projectWorkspace.SaveAsync(path!, mode, ct), token));
            if (saveResult.Status == ProjectIoStatus.Cancelled) { HintText.Content = UiLocalization.GetResource("Ui_ProjectSaveCancelledPrevious"); return false; }
            if (saveResult.Status == ProjectIoStatus.Failed) { AppDialog.ShowError(this, UiLocalization.GetResource("MainWindow_ProjectCouldNotSaved") + saveResult.ErrorMessage, UiLocalization.GetResource("MainWindow_SaveProject")); return false; }
            RecordRecentProject(multitrackProjectPath);
            TrackLockedProject(multitrackProjectPath);
            RefreshEditingContext();
            HintText.Content = UiLocalization.GetResource("MainWindow_Project_SavedPrefix") + Path.GetFileName(multitrackProjectPath); return true;
        }
        catch (OperationCanceledException) { HintText.Content = UiLocalization.GetResource("Ui_ProjectSaveCancelledPrevious"); return false; }
        catch (Exception exception) { AppDialog.ShowError(this, UiLocalization.GetResource("MainWindow_ProjectCouldNotSaved") + exception.Message, UiLocalization.GetResource("MainWindow_SaveProject")); return false; }
    }

    private async Task<bool> ConfirmProjectDiscardAsync()
    {
        if (clipEditSession is not null && !await ResolveClipSessionAsync(true, false)) return false;
        if (!ProjectIoAvailable()) return false;
        if (!ProjectIoService.ShouldConfirmDiscard(multitrackDirty, multitrack.Tracks.Count, multitrackProjectPath)) return true;
        var answer = AppDialog.ConfirmYesNoCancel(this, UiLocalization.GetResource("MainWindow_TheMultitrackProjectHas"), UiLocalization.GetResource("MainWindow_Project"), MessageBoxImage.Warning);
        if (answer == MessageBoxResult.Cancel) return false;
        if (answer == MessageBoxResult.Yes) return await SaveProjectAsync(false) && !multitrackDirty;
        try { await ProjectRecovery.ResolveAsync(multitrack.Id, CancellationToken.None); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { HintText.Content = UiLocalization.GetResource("MainWindow_Recovery_CleanupDeferred") + exception.Message; }
        return true;
    }

    private bool ProjectIoAvailable()
    {
        if (!projectWorkspace.IsBusy && !recoverySaving && !recorder.IsRecording && !recorder.IsFinalizationPending && !hardwareLifetime.HasPending && !recordingStopPending && !preparingMultitrack && !isMidiTrackRecording && !midiFinalizing) return true;
        HintText.Content = UiLocalization.GetResource("Ui_PleaseFinishActiveProject"); return false;
    }
    private void CaptureProjectView()
    { Sequencer.CaptureProjectView(); multitrack.LoopPlaybackEnabled = loopPlaybackEnabled; multitrack.LoopStartFrame = loopStartFrame; multitrack.LoopFrameCount = loopFrameCount; }
    private void ResetOpenDocumentsForProject(IReadOnlyList<AudioDocument>? nextDocuments = null)
    {
        var active = documentsViewModel.ResetForProject(nextDocuments);
        if (active is null)
        {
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
            ActivateDocument(active);
            RefreshDocumentTabs();
            RefreshFileList();
        }
    }

    private void ActivateLoadedProject(ProjectStorage.LoadedProject loaded)
    {
        selectedTrack = multitrack.Tracks.FirstOrDefault(); loopPlaybackEnabled = multitrack.LoopPlaybackEnabled;
        loopStartFrame = multitrack.LoopStartFrame; loopFrameCount = multitrack.LoopFrameCount; LoopButton.IsChecked = loopPlaybackEnabled;
        ResetOpenDocumentsForProject(loaded.Documents);
        RefreshMultitrack(); MultitrackView_Click(this, new RoutedEventArgs()); Sequencer.ZoomToFit();
    }
    private Task<IReadOnlyDictionary<Guid, string>?> RelinkProjectSourcesAsync(IReadOnlyList<ProjectStorage.SourceIssue> issues, CancellationToken token)
        => Dispatcher.InvokeAsync(() =>
        {
            token.ThrowIfCancellationRequested(); var dialog = new ProjectRelinkDialog(projectProgressOwner ?? this, issues);
            return dialog.ShowDialog() == true ? dialog.Result : null;
        }).Task;
    private async Task OpenProjectPathAsync(string path)
    {
        if (!ProjectIoAvailable()) return;
        try
        {
            if (!await StopForProjectAsync()) return;
            var loaded = await RunProjectIoAsync(token => projectWorkspace.OpenAsync(path, RelinkProjectSourcesAsync, token));
            ActivateLoadedProject(loaded);
            TrackLockedProject(path);
            RecordRecentProject(path);
            var projDir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrWhiteSpace(projDir) && !string.Equals(appSettings.LastOpenedProjectDirectory, projDir, StringComparison.OrdinalIgnoreCase))
            {
                appSettings.LastOpenedProjectDirectory = projDir;
                appSettings.Save();
            }
            HintText.Content = loaded.Relinked ? "Projekt geöffnet; neue Quellenzuordnung bitte speichern." : "Projekt geöffnet.";
            if (loaded.Warnings.Count > 0) HintText.Content += " " + string.Join(" · ", loaded.Warnings);
        }
        catch (OperationCanceledException) { HintText.Content = UiLocalization.GetResource("Ui_ProjectOpenCancelledCurrent"); }
        catch (Exception exception) { AppDialog.ShowError(this, UiLocalization.GetResource("MainWindow_CouldNotOpenProject") + exception.Message); }
    }
    private ProjectFileGuard.FileStamp? _loadedProjectStamp;
    private string? _lockedProjectPath;
    private bool _externalReloadPromptOpen;

    private void TrackLockedProject(string? path)
    {
        if (!string.IsNullOrWhiteSpace(_lockedProjectPath) &&
            !string.Equals(_lockedProjectPath, path, StringComparison.OrdinalIgnoreCase))
        {
            ProjectFileGuard.ReleaseLock(_lockedProjectPath);
            _lockedProjectPath = null;
        }

        if (!string.IsNullOrWhiteSpace(path))
        {
            _lockedProjectPath = Path.GetFullPath(path);
            _loadedProjectStamp = ProjectFileGuard.GetStamp(_lockedProjectPath);
            ProjectFileGuard.AcquireLock(_lockedProjectPath, "gui");
        }
        else
        {
            _loadedProjectStamp = null;
        }
    }

    private void ReleaseLockedProject()
    {
        if (!string.IsNullOrWhiteSpace(_lockedProjectPath))
        {
            ProjectFileGuard.ReleaseLock(_lockedProjectPath);
            _lockedProjectPath = null;
        }
        _loadedProjectStamp = null;
    }

    private void CheckExternalProjectModification()
    {
        if (_externalReloadPromptOpen || string.IsNullOrWhiteSpace(multitrackProjectPath)) return;
        if (!ProjectFileGuard.HasChangedExternally(multitrackProjectPath, _loadedProjectStamp)) return;

        _externalReloadPromptOpen = true;
        try
        {
            var reload = AppDialog.ConfirmYesNo(
                this,
                UiLocalization.Format("ProjectFileGuard_ExternalChangeReload", Path.GetFileName(multitrackProjectPath)),
                UiLocalization.GetResource("ProjectFileGuard_Title"));
            if (reload == MessageBoxResult.Yes)
                UiAsyncRunner.FireAndForget(() => OpenProjectPathAsync(multitrackProjectPath!), nameof(CheckExternalProjectModification), this);
            else
                _loadedProjectStamp = ProjectFileGuard.GetStamp(multitrackProjectPath);
        }
        finally
        {
            _externalReloadPromptOpen = false;
        }
    }

    private void RecoverProject_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(OfferProjectRecoveryAsync, nameof(RecoverProject_Click), this);
    private async Task OfferProjectRecoveryAsync()
    {
        if (!ProjectIoAvailable()) return;
        try
        {
            var candidates = ProjectRecovery.Find(); if (candidates.Count == 0) return;
            var dialog = new ProjectRecoveryDialog(this, candidates); dialog.ShowDialog();
            if (dialog.Selected is not { } selected || dialog.Choice == RecoveryChoice.Later) return;
            if (dialog.Choice == RecoveryChoice.Discard) { await ProjectRecovery.ResolveAsync(selected.ProjectId, CancellationToken.None); return; }
            using var selectedLease = ProjectRecovery.Lease(selected);
            if (selected.IsStandalone)
            {
                var recovered = await RunProjectIoAsync(async token =>
                {
                    var recoveredProject = await ProjectStorage.LoadReferenceAsync(selected.ProjectPath, token);
                    try
                    {
                        if (recoveredProject.Documents.Count != 1) throw new InvalidDataException("Ungültige Einzeldatei-Wiederherstellung.");
                        return await AudioWorkingCopy.CreateAsync(recoveredProject.Documents[0], token);
                    }
                    finally { foreach (var source in recoveredProject.Documents) source.Dispose(); }
                });
                recovered.DetachFileIdentity("Wiederhergestellt – " + recovered.DisplayName);
                ActivateDocument(recovered); EditView_Click(this, new RoutedEventArgs());
                await ProjectRecovery.ResolveAsync(selected.ProjectId, CancellationToken.None);
                HintText.Content = UiLocalization.GetResource("Ui_SingleFileRecoveredPlease");
                return;
            }
            if (!await ConfirmProjectDiscardAsync()) return;
            if (!await StopForProjectAsync()) return;
            var loaded = await RunProjectIoAsync(token => projectWorkspace.RecoverAsync(selected, RelinkProjectSourcesAsync, token));
            ActivateLoadedProject(loaded); HintText.Content = UiLocalization.GetResource("Ui_ProjectRecoveredChangesNot");
        }
        catch (OperationCanceledException) { HintText.Content = UiLocalization.GetResource("Ui_RecoveryCancelled"); }
        catch (Exception exception) { MessageBox.Show(this, exception.Message, UiLocalization.GetResource("MainWindow_Dialog_ProjectRecoveryTitle"), MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    private async Task<bool> StopForProjectAsync()
    {
        StopPlayback();
        if (await Task.WhenAny(blockStopPending, Task.Delay(2500)) != blockStopPending || !await blockStopPending || hardwareLifetime.HasPending)
        { HintText.Content = UiLocalization.GetResource("Ui_AudioReleaseNotYet"); return false; }
        return true;
    }

}