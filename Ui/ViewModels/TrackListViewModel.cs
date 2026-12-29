using System.Globalization;

namespace WaveBenchPro;

internal enum BpmApplyStatus
{
    Applied,
    Unchanged,
    InvalidFormat,
    OutOfRange
}

/// <summary>
/// Presentation logic and observable selection state for multitrack lanes and BPM validation.
/// Free of WPF control/window/dialog dependencies for direct unit testing.
/// </summary>
internal sealed class TrackListViewModel : ObservableObject
{
    private readonly IStatusReporter statusReporter;
    private MultitrackTrack? selectedTrack;

    internal TrackListViewModel(IStatusReporter statusReporter)
    {
        this.statusReporter = statusReporter ?? throw new ArgumentNullException(nameof(statusReporter));
    }

    public MultitrackTrack? SelectedTrack
    {
        get => selectedTrack;
        set
        {
            if (ReferenceEquals(selectedTrack, value)) return;
            selectedTrack = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedTrack));
        }
    }

    public bool HasSelectedTrack => selectedTrack is not null;

    public void SelectTrack(MultitrackTrack? track, Func<string, string>? formatSelectedHint = null)
    {
        SelectedTrack = track;
        if (track is not null && formatSelectedHint is not null)
            statusReporter.ReportHint(formatSelectedHint(track.Name));
    }

    public MultitrackTrack? EnsureSelectedTrackValid(MultitrackProject project)
    {
        if (selectedTrack is not null && !project.Tracks.Contains(selectedTrack))
            SelectedTrack = project.Tracks.FirstOrDefault();
        return selectedTrack;
    }

    public MultitrackTrack AddTrack(ProjectWorkspace workspace, string addedHint)
    {
        workspace.ExecuteProject(new("add_track"));
        var track = workspace.Project.Tracks.Last();
        SelectedTrack = track;
        statusReporter.ReportHint(addedHint);
        return track;
    }

    public bool RemoveSelectedTrack(MultitrackProject project, string selectTrackFirstHint)
    {
        if (selectedTrack is null)
        {
            statusReporter.ReportHint(selectTrackFirstHint);
            return false;
        }
        project.Remove(selectedTrack);
        SelectedTrack = project.Tracks.LastOrDefault();
        return true;
    }

    public void SetTrackGain(MultitrackTrack track, double gain)
    {
        track.Gain = gain;
        SelectedTrack = track;
    }

    public void SetTrackPan(MultitrackTrack track, double pan)
    {
        track.Pan = pan;
        SelectedTrack = track;
    }

    public BpmApplyStatus TryApplyBpm(
        MultitrackProject project,
        string? rawText,
        CultureInfo culture,
        Action stopPlayback,
        out string formattedBpm,
        string invalidFormatHint,
        string outOfRangeHint,
        Func<double, string> appliedHint)
    {
        formattedBpm = project.Bpm.ToString("0.##", culture);
        if (!double.TryParse(rawText, NumberStyles.Float, culture, out var bpm))
        {
            statusReporter.ReportHint(invalidFormatHint);
            return BpmApplyStatus.InvalidFormat;
        }

        if (Math.Abs(project.Bpm - bpm) < 0.0001)
            return BpmApplyStatus.Unchanged;

        try
        {
            stopPlayback();
            project.SetBpm(bpm);
            formattedBpm = project.Bpm.ToString("0.##", culture);
            statusReporter.ReportHint(appliedHint(project.Bpm));
            return BpmApplyStatus.Applied;
        }
        catch (ArgumentOutOfRangeException)
        {
            statusReporter.ReportHint(outOfRangeHint);
            return BpmApplyStatus.OutOfRange;
        }
    }
}