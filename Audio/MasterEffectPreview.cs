using System.Runtime.InteropServices;

namespace WellenEditor;

internal static class MasterEffectPreview
{
    internal static float[] Render(MultitrackProject project, long startFrame, long? requestedFrames = null)
    {
        // The open editor owns the effect instance used by StartLiveVstPreview.
        // Feed it the track mix, not another copy of the master chain.
        var snapshot = project.Snapshot(); snapshot.SetMasterEffects(Array.Empty<TrackEffectSlot>());
        var provider = new MultitrackWaveProvider(snapshot);
        var start = Math.Clamp(startFrame, 0, provider.FrameCount);
        if (start >= provider.FrameCount) throw new InvalidOperationException("Am Cursor ist kein Audio zum Vorhören vorhanden. Bitte Cursor oder Auswahl auf einen Audioclip setzen.");
        var count = Math.Min(Math.Min(requestedFrames ?? provider.FrameCount, provider.FrameCount - start), checked(project.SampleRate * 30L));
        if (count <= 0) throw new InvalidOperationException("Bitte einen Bereich mit Audio zum Vorhören wählen.");
        provider.ConfigurePlayback(start, count, loop: false);
        var samples = new float[checked((int)count * 2)];
        var bytes = MemoryMarshal.AsBytes(samples.AsSpan()); var offset = 0;
        while (offset < bytes.Length)
        {
            var read = provider.Read(bytes.Slice(offset, Math.Min(bytes.Length - offset, 4096 * 8)));
            if (read == 0) break; offset += read;
        }
        return samples;
    }
}
