using System.Windows;
using System.Windows.Input;

namespace WellenEditor;

internal enum EditingViewKind
{
    EditView,
    MultitrackView
}

internal enum EditingCommandKind
{
    Undo,
    Redo,
    Cut,
    Copy,
    Paste,
    Delete,
    SelectAll,
    Save,
    SaveAs,
    Export
}

/// <summary>Expliziter Bearbeitungs-Kontext für einheitliche Befehlsprüfung und -ausführung.</summary>
internal sealed record EditingContextSnapshot(
    EditingViewKind ActiveView,
    AudioDocument? Document,
    Selection? AudioSelection,
    MultitrackProject Project,
    MultitrackTrack? SelectedTrack,
    MultitrackClip? SelectedClip,
    (long Start, long Count)? TimeRange,
    bool CanUndoAudio,
    bool CanRedoAudio,
    bool CanUndoProject,
    bool CanRedoProject,
    bool HasAudioClipboard,
    bool HasClipClipboard,
    bool IsRecordingOrPreparing)
{
    public bool CanExecute(EditingCommandKind command) => command switch
    {
        EditingCommandKind.Undo => ActiveView == EditingViewKind.MultitrackView ? CanUndoProject : CanUndoAudio,
        EditingCommandKind.Redo => ActiveView == EditingViewKind.MultitrackView ? CanRedoProject : CanRedoAudio,
        EditingCommandKind.Cut => ActiveView == EditingViewKind.MultitrackView
            ? SelectedClip is not null
            : Document is not null && AudioSelection is not null,
        EditingCommandKind.Copy => ActiveView == EditingViewKind.MultitrackView
            ? SelectedClip is not null
            : Document is not null && AudioSelection is not null,
        EditingCommandKind.Paste => ActiveView == EditingViewKind.MultitrackView
            ? HasClipClipboard && SelectedTrack is not null
            : Document is not null && HasAudioClipboard,
        EditingCommandKind.Delete => ActiveView == EditingViewKind.MultitrackView
            ? SelectedTrack is not null && (TimeRange is not null || SelectedClip is not null)
            : Document is not null && AudioSelection is not null,
        EditingCommandKind.SelectAll => ActiveView == EditingViewKind.MultitrackView
            ? Project.Tracks.Any(t => t.Clips.Count > 0)
            : Document is { FrameCount: > 0 },
        EditingCommandKind.Save or EditingCommandKind.SaveAs or EditingCommandKind.Export =>
            ActiveView == EditingViewKind.MultitrackView
                ? !IsRecordingOrPreparing
                : Document is not null && !IsRecordingOrPreparing,
        _ => false
    };
}

public partial class MainWindow
{
    internal AudioDocument? ActiveDocumentForTest { get => document; set => document = value; }
    internal List<AudioDocument> OpenDocumentsForTest => openDocuments;
    internal MultitrackProject ActiveProjectForTest => multitrack;
    internal ProjectWorkspace ProjectWorkspaceForTest => projectWorkspace;
    internal void RefreshMenuStateForTest() => RefreshMenuState();
    internal void RefreshFileListForTest() => RefreshFileList();

    private void RegisterEditingCommandBindings()
    {
        void Bind(ICommand command, EditingCommandKind kind)
        {
            CommandBindings.Add(new CommandBinding(
                command,
                (_, e) => { ExecuteEditingCommand(kind); e.Handled = true; },
                (_, e) => { e.CanExecute = CanExecuteEditingCommand(kind); e.Handled = true; }));
        }

        Bind(ApplicationCommands.Undo, EditingCommandKind.Undo);
        Bind(ApplicationCommands.Redo, EditingCommandKind.Redo);
        Bind(ApplicationCommands.Cut, EditingCommandKind.Cut);
        Bind(ApplicationCommands.Copy, EditingCommandKind.Copy);
        Bind(ApplicationCommands.Paste, EditingCommandKind.Paste);
        Bind(ApplicationCommands.Delete, EditingCommandKind.Delete);
        Bind(ApplicationCommands.SelectAll, EditingCommandKind.SelectAll);
        Bind(ApplicationCommands.Save, EditingCommandKind.Save);
        Bind(ApplicationCommands.SaveAs, EditingCommandKind.SaveAs);
    }

    internal EditingContextSnapshot CaptureEditingContext()
    {
        var view = MultitrackPanel?.Visibility == Visibility.Visible
            ? EditingViewKind.MultitrackView
            : EditingViewKind.EditView;
        var timeRange = Sequencer is not null && Sequencer.HasEditRangeSelection
            ? Sequencer.GetPlaybackRange()
            : null;
        return new EditingContextSnapshot(
            ActiveView: view,
            Document: document,
            AudioSelection: Waveform?.GetSelection(),
            Project: multitrack,
            SelectedTrack: selectedTrack,
            SelectedClip: Sequencer?.ActiveClip,
            TimeRange: timeRange,
            CanUndoAudio: document?.CanUndo == true,
            CanRedoAudio: document?.CanRedo == true,
            CanUndoProject: projectWorkspace.CanUndo,
            CanRedoProject: projectWorkspace.CanRedo,
            HasAudioClipboard: AudioClipboard.Current is not null,
            HasClipClipboard: Sequencer?.CanPasteClip == true,
            IsRecordingOrPreparing: recorder.IsRecording || recordingStopPending || preparingMultitrack || projectWorkspace.IsBusy);
    }

    internal bool CanExecuteEditingCommand(EditingCommandKind command) =>
        CaptureEditingContext().CanExecute(command);

    internal void ExecuteEditingCommand(EditingCommandKind command)
    {
        var ctx = CaptureEditingContext();
        switch (command)
        {
            case EditingCommandKind.Undo:
                Undo_Click(this, new RoutedEventArgs());
                break;
            case EditingCommandKind.Redo:
                Redo_Click(this, new RoutedEventArgs());
                break;
            case EditingCommandKind.Cut:
                if (ctx.ActiveView == EditingViewKind.MultitrackView)
                    Sequencer.CopySelectedClip(cut: true);
                else if (ctx.CanExecute(EditingCommandKind.Cut))
                {
                    CopySelection();
                    DeleteSelection();
                }
                break;
            case EditingCommandKind.Copy:
                CopySelection();
                break;
            case EditingCommandKind.Paste:
                Paste_Click(this, new RoutedEventArgs());
                break;
            case EditingCommandKind.Delete:
                DeleteSelection();
                break;
            case EditingCommandKind.SelectAll:
                SelectAllForContext();
                break;
            case EditingCommandKind.Save:
                if (ctx.ActiveView == EditingViewKind.MultitrackView) SaveProject_Click(this, new RoutedEventArgs());
                else SaveCurrent();
                break;
            case EditingCommandKind.SaveAs:
                if (ctx.ActiveView == EditingViewKind.MultitrackView) SaveProjectAs_Click(this, new RoutedEventArgs());
                else SaveAsCurrent();
                break;
            case EditingCommandKind.Export:
                if (ctx.ActiveView == EditingViewKind.MultitrackView) StreamingMixdown_Click(this, new RoutedEventArgs());
                else ExportCurrent();
                break;
        }
    }
}
