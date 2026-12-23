using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NAudio.Vst3;
using WaveBenchPro;
using Xunit;

namespace WaveBenchProTests;

public sealed class TrackHeaderDeleteTests
{
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        { yield return child; foreach (var item in Descendants(child)) yield return item; }
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HeaderSelectionRequestsRemovalOfExactTrackWithoutMutatingBeforeConfirmation(bool instrument)
    {
        using var ui = new AudioControlThread(); ui.Invoke(() =>
        {
            var project = new MultitrackProject(); project.AddEmptyTrack(); var selected = project.AddEmptyTrack();
            if (instrument) selected.Instrument = new Vst3InstrumentDescriptor("Test", "Tests", "not-loaded.vst3",
                new Vst3ClassInfo("00000000-0000-0000-0000-000000000098", "Test", "Audio Module Class", "Instrument|Synth", "Tests", "1", "3.7"), "Instrument|Synth");
            selected.SetEffects(new[] { new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.Gain, new EffectSettings()) });
            var view = new SequencerView(); view.SetProject(project); view.SetPlaybackRangeBeats(1, 4);
            MultitrackTrack? requested = null; view.RemoveTrackRequested += track => requested = track;
            view.SelectTrackHeader(selected);
            Assert.True(view.IsTrackHeaderSelected); Assert.True(view.RequestSelectedTrackRemoval());
            Assert.Same(selected, requested); Assert.Equal(2, project.Tracks.Count); Assert.Null(view.ActiveClip);
            if (instrument)
                Assert.Same(Brushes.White, Descendants(view).OfType<Button>().Single(button => Equals(button.Tag, "instrument-editor")).Foreground);
            Assert.Contains(Descendants(view).OfType<Button>(), button => button.Content is string text && text.StartsWith("FX: ", StringComparison.Ordinal) && ReferenceEquals(button.Foreground, Brushes.White));
        });
    }

    [Fact]
    public void ClipAndProgrammaticTrackSelectionNeverRequestWholeTrackRemoval()
    {
        using var ui = new AudioControlThread(); ui.Invoke(() =>
        {
            using var audio = AudioDocument.FromSamples(new float[100], 1, 44100);
            var project = new MultitrackProject(); project.Add(audio); var track = project.Tracks[0];
            var other = project.AddEmptyTrack(); var view = new SequencerView(); view.SetProject(project);
            var calls = 0; view.RemoveTrackRequested += _ => calls++;
            view.SelectTrack(track); Assert.False(view.RequestSelectedTrackRemoval());
            view.SelectTrackHeader(track); view.SelectTrack(track, track.Clips[0]);
            Assert.False(view.IsTrackHeaderSelected); Assert.False(view.RequestSelectedTrackRemoval());
            view.SelectTrackHeader(track); view.SelectTrack(other);
            Assert.False(view.RequestSelectedTrackRemoval()); Assert.Equal(0, calls); Assert.Single(track.Clips);
        });
    }
}
