namespace WaveBenchPro;

/// <summary>
/// Presentation logic and observable state for standalone audio documents, selection labels,
/// document info readout, and undo/redo button state. Free of WPF control/window dependencies.
/// </summary>
internal sealed class DocumentSessionViewModel : ObservableObject
{
    private readonly DocumentSessionController controller;
    private string startLabel = string.Empty;
    private string endLabel = string.Empty;
    private string durationLabel = string.Empty;
    private string sampleLabel = string.Empty;
    private string documentLengthText = string.Empty;
    private string documentFormatText = string.Empty;
    private string viewRangeText = "0:00.000 – 0:00.000";
    private bool canUndo;
    private bool canRedo;
    private string undoToolTip = string.Empty;
    private string redoToolTip = string.Empty;

    internal DocumentSessionViewModel(DocumentSessionController? controller = null)
    {
        this.controller = controller ?? new DocumentSessionController();
    }

    public DocumentSessionController Controller => controller;

    public AudioDocument? ActiveDocument
    {
        get => controller.ActiveDocument;
        set
        {
            if (ReferenceEquals(controller.ActiveDocument, value)) return;
            controller.ActiveDocument = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasActiveDocument));
        }
    }

    public List<AudioDocument> OpenDocuments => controller.OpenDocuments;

    public int NextUntitledNumber
    {
        get => controller.NextUntitledNumber;
        set
        {
            if (controller.NextUntitledNumber == value) return;
            controller.NextUntitledNumber = value;
            OnPropertyChanged();
        }
    }

    public Dictionary<AudioDocument, AudioDocument> IndependentCopies => controller.IndependentCopies;
    public Dictionary<AudioDocument, Guid> DocumentRecoveryIds => controller.DocumentRecoveryIds;
    public HashSet<AudioDocument> ClipWorkflowDocuments { get; } = new();
    public HashSet<AudioDocument> ProjectManagedDocuments { get; } = new();

    public bool HasActiveDocument => controller.ActiveDocument is not null;
    public bool HasOpenDocuments => controller.OpenDocuments.Count > 0;

    public string StartLabel { get => startLabel; private set => SetProperty(ref startLabel, value); }
    public string EndLabel { get => endLabel; private set => SetProperty(ref endLabel, value); }
    public string DurationLabel { get => durationLabel; private set => SetProperty(ref durationLabel, value); }
    public string SampleLabel { get => sampleLabel; private set => SetProperty(ref sampleLabel, value); }
    public string DocumentLengthText { get => documentLengthText; private set => SetProperty(ref documentLengthText, value); }
    public string DocumentFormatText { get => documentFormatText; private set => SetProperty(ref documentFormatText, value); }
    public string ViewRangeText { get => viewRangeText; private set => SetProperty(ref viewRangeText, value); }

    public bool CanUndo { get => canUndo; private set => SetProperty(ref canUndo, value); }
    public bool CanRedo { get => canRedo; private set => SetProperty(ref canRedo, value); }
    public string UndoToolTip { get => undoToolTip; private set => SetProperty(ref undoToolTip, value); }
    public string RedoToolTip { get => redoToolTip; private set => SetProperty(ref redoToolTip, value); }

    public string AllocateUntitledDisplayName(Func<int, string> formatName) =>
        formatName(controller.NextUntitledNumber++);

    public void AddDocument(AudioDocument doc, bool activate = true)
    {
        controller.AddDocument(doc, activate);
        OnPropertyChanged(nameof(HasOpenDocuments));
        if (activate)
        {
            OnPropertyChanged(nameof(ActiveDocument));
            OnPropertyChanged(nameof(HasActiveDocument));
        }
    }

    public bool RemoveDocument(AudioDocument doc)
    {
        var removed = controller.RemoveDocument(doc);
        OnPropertyChanged(nameof(ActiveDocument));
        OnPropertyChanged(nameof(HasActiveDocument));
        OnPropertyChanged(nameof(HasOpenDocuments));
        return removed;
    }

    public IReadOnlyList<AudioDocument> GetIndependentDocuments(AudioDocument? clipWorkingDocument) =>
        controller.GetIndependentDocuments(clipWorkingDocument);

    public AudioDocument? ResetForProject(IReadOnlyList<AudioDocument>? nextDocuments)
    {
        var keep = nextDocuments is { Count: > 0 }
            ? new HashSet<AudioDocument>(nextDocuments)
            : new HashSet<AudioDocument>();

        foreach (var oldDoc in controller.OpenDocuments)
        {
            if (!keep.Contains(oldDoc))
                oldDoc.Dispose();
        }
        controller.OpenDocuments.Clear();

        if (nextDocuments is not null)
        {
            foreach (var doc in nextDocuments)
            {
                if (!controller.OpenDocuments.Contains(doc))
                    controller.OpenDocuments.Add(doc);
            }
        }

        controller.ActiveDocument = controller.OpenDocuments.Count > 0 ? controller.OpenDocuments[0] : null;
        OnPropertyChanged(nameof(ActiveDocument));
        OnPropertyChanged(nameof(HasActiveDocument));
        OnPropertyChanged(nameof(HasOpenDocuments));
        return controller.ActiveDocument;
    }

    public void UpdateDocumentInfo(
        string emptyLengthText,
        string emptyFormatText,
        Func<string, string> formatLength,
        Func<TimeSpan, string> formatTime,
        Func<int, string> channelText)
    {
        var doc = controller.ActiveDocument;
        if (doc is null)
        {
            DocumentLengthText = emptyLengthText;
            DocumentFormatText = emptyFormatText;
            ViewRangeText = "0:00.000 – 0:00.000";
            return;
        }
        DocumentLengthText = formatLength(formatTime(doc.Duration));
        DocumentFormatText = $"{doc.SampleRate:N0} Hz · {channelText(doc.Channels)} · 32-bit float";
        ViewRangeText = $"0:00.000 – {formatTime(doc.Duration)}";
    }

    public void UpdateEditSelectionDisplay(
        Selection? selection,
        int cursorSample,
        string emptyStart,
        string emptyEnd,
        string emptyDuration,
        Func<string, string> formatSamplesNone,
        Func<string, string> formatStart,
        Func<string, string> formatEnd,
        Func<string, string> formatDuration,
        Func<TimeSpan, string> formatTime)
    {
        var doc = controller.ActiveDocument;
        if (doc is null || selection is not { } sel)
        {
            StartLabel = emptyStart;
            EndLabel = emptyEnd;
            DurationLabel = emptyDuration;
            SampleLabel = formatSamplesNone(cursorSample.ToString("N0"));
            return;
        }
        StartLabel = formatStart(formatTime(TimeSpan.FromSeconds(sel.StartSample / (double)doc.SampleRate)));
        EndLabel = formatEnd(formatTime(TimeSpan.FromSeconds(sel.EndSample / (double)doc.SampleRate)));
        DurationLabel = formatDuration(formatTime(TimeSpan.FromSeconds(sel.Length / (double)doc.SampleRate)));
        SampleLabel = $"Samples: {sel.StartSample:N0} – {sel.EndSample:N0} ({sel.Length:N0})";
    }

    public void UpdateMultitrackRangeDisplay(
        (long Start, long Count)? range,
        int sampleRate,
        double framesPerBeat,
        bool loopPlaybackEnabled,
        Func<int, int, string> formatLoopBar,
        string loopEntireSong,
        string loopOff,
        string emptyStart,
        string emptyEnd,
        string emptyDuration,
        Func<string, string> formatStart,
        Func<string, string> formatEnd,
        Func<string, string> formatDuration,
        Func<TimeSpan, string> formatTime)
    {
        if (range is { } r && sampleRate > 0)
        {
            StartLabel = formatStart(formatTime(TimeSpan.FromSeconds(r.Start / (double)sampleRate)));
            EndLabel = formatEnd(formatTime(TimeSpan.FromSeconds((r.Start + r.Count) / (double)sampleRate)));
            DurationLabel = formatDuration(formatTime(TimeSpan.FromSeconds(r.Count / (double)sampleRate)));
            var fpb = framesPerBeat > 0 ? framesPerBeat : 1.0;
            var startBeat = r.Start / fpb;
            var endBeat = (r.Start + r.Count) / fpb;
            var bStart = (int)(startBeat / 4) + 1;
            var bEnd = (int)Math.Ceiling(endBeat / 4);
            SampleLabel = formatLoopBar(bStart, bEnd);
            return;
        }

        StartLabel = emptyStart;
        EndLabel = emptyEnd;
        DurationLabel = emptyDuration;
        SampleLabel = loopPlaybackEnabled ? loopEntireSong : loopOff;
    }

    public void UpdateUndoRedoState(bool canUndoValue, bool canRedoValue, string undoTip, string redoTip)
    {
        CanUndo = canUndoValue;
        CanRedo = canRedoValue;
        UndoToolTip = undoTip;
        RedoToolTip = redoTip;
    }
}