namespace WaveBenchPro;

/// <summary>
/// Presentation logic and observable state for audio recording engine routing and MIDI input selection.
/// Free of WPF control/window/dialog dependencies for direct unit testing.
/// </summary>
internal sealed class RecordingViewModel : ObservableObject
{
    private readonly RecordingSessionController controller;
    private readonly IStatusReporter statusReporter;

    internal RecordingViewModel(
        IStatusReporter statusReporter,
        RecordingSessionController? controller = null)
    {
        this.statusReporter = statusReporter ?? throw new ArgumentNullException(nameof(statusReporter));
        this.controller = controller ?? new RecordingSessionController();
    }

    public RecordingSessionController Controller => controller;

    public RecordingEngine Recorder => controller.Recorder;
    public AudioDeviceMonitor? HardwareMonitor { get => controller.HardwareMonitor; set => controller.HardwareMonitor = value; }

    public bool RecordingStopPending
    {
        get => controller.RecordingStopPending;
        set
        {
            if (controller.RecordingStopPending == value) return;
            controller.RecordingStopPending = value;
            OnPropertyChanged();
        }
    }

    public bool CloseAfterRecording
    {
        get => controller.CloseAfterRecording;
        set
        {
            if (controller.CloseAfterRecording == value) return;
            controller.CloseAfterRecording = value;
            OnPropertyChanged();
        }
    }

    public AudioDocument? TargetDocument
    {
        get => controller.TargetDocument;
        set
        {
            if (ReferenceEquals(controller.TargetDocument, value)) return;
            controller.TargetDocument = value;
            OnPropertyChanged();
        }
    }

    public int TargetFrame
    {
        get => controller.TargetFrame;
        set
        {
            if (controller.TargetFrame == value) return;
            controller.TargetFrame = value;
            OnPropertyChanged();
        }
    }

    public Guid? ProjectId
    {
        get => controller.ProjectId;
        set
        {
            if (controller.ProjectId == value) return;
            controller.ProjectId = value;
            OnPropertyChanged();
        }
    }

    public Guid? TrackId
    {
        get => controller.TrackId;
        set
        {
            if (controller.TrackId == value) return;
            controller.TrackId = value;
            OnPropertyChanged();
        }
    }

    public long ProjectFrame
    {
        get => controller.ProjectFrame;
        set
        {
            if (controller.ProjectFrame == value) return;
            controller.ProjectFrame = value;
            OnPropertyChanged();
        }
    }

    public void SetEditTarget(AudioDocument target, int insertFrame)
    {
        controller.SetEditTarget(target, insertFrame);
        NotifyTargetChanged();
    }

    public void SetProjectTarget(Guid projectId, Guid trackId, long projectFrame)
    {
        controller.SetProjectTarget(projectId, trackId, projectFrame);
        NotifyTargetChanged();
    }

    public void ClearTargets()
    {
        controller.ClearTargets();
        NotifyTargetChanged();
    }

    public bool EnsureRecordingMidiInput(
        int? selectedDeviceId,
        IReadOnlyList<int> availableDeviceIds,
        Action<int> selectDevice,
        string noDeviceHint,
        string selectDeviceFirstHint,
        out bool shouldOpenDropDown)
    {
        shouldOpenDropDown = false;
        if (selectedDeviceId.HasValue) return true;

        if (availableDeviceIds.Count == 1)
        {
            selectDevice(availableDeviceIds[0]);
            return true;
        }

        statusReporter.ReportHint(availableDeviceIds.Count == 0 ? noDeviceHint : selectDeviceFirstHint);
        shouldOpenDropDown = availableDeviceIds.Count > 1;
        return false;
    }

    private void NotifyTargetChanged()
    {
        OnPropertyChanged(nameof(TargetDocument));
        OnPropertyChanged(nameof(TargetFrame));
        OnPropertyChanged(nameof(ProjectId));
        OnPropertyChanged(nameof(TrackId));
        OnPropertyChanged(nameof(ProjectFrame));
    }
}