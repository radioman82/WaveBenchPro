using System;

namespace WellenEditor;

/// <summary>
/// Owns audio recording engine state and target document/track routing for active takes.
/// </summary>
internal sealed class RecordingSessionController
{
    public RecordingEngine Recorder { get; } = new();
    public AudioDeviceMonitor? HardwareMonitor { get; set; }
    public bool RecordingStopPending { get; set; }
    public bool CloseAfterRecording { get; set; }
    public AudioDocument? TargetDocument { get; set; }
    public int TargetFrame { get; set; }
    public Guid? ProjectId { get; set; }
    public Guid? TrackId { get; set; }
    public long ProjectFrame { get; set; }

    public void SetEditTarget(AudioDocument target, int insertFrame)
    {
        TargetDocument = target;
        TargetFrame = Math.Max(0, insertFrame);
        ProjectId = null;
        TrackId = null;
        ProjectFrame = 0;
    }

    public void SetProjectTarget(Guid projectId, Guid trackId, long projectFrame)
    {
        TargetDocument = null;
        TargetFrame = 0;
        ProjectId = projectId;
        TrackId = trackId;
        ProjectFrame = Math.Max(0, projectFrame);
    }

    public void ClearTargets()
    {
        TargetDocument = null;
        TargetFrame = 0;
        ProjectId = null;
        TrackId = null;
        ProjectFrame = 0;
    }
}