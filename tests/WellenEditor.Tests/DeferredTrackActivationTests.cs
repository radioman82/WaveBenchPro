using System.Windows;
using System.Windows.Controls;
using NAudio.Vst3;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class DeferredTrackActivationTests
{
    [Fact]
    public void HeldPointerNeverStartsNativeLoadingAndReleaseRunsOnce()
    {
        using var ui = new AudioControlThread();
        ui.Invoke(() =>
        {
            var pressed = true;
            var calls = 0;
            using var activation = new DeferredTrackActivation(() => pressed);
            activation.Schedule(() => calls++);
            activation.RunPending(); activation.RunPending();
            Assert.Equal(0, calls);
            pressed = false;
            activation.RunPending(); activation.RunPending();
            Assert.Equal(1, calls);
        });
    }

    [Fact]
    public void RapidSelectionLoadsOnlyLatestTrackAndCancelPreventsStaleWork()
    {
        using var ui = new AudioControlThread();
        ui.Invoke(() =>
        {
            var result = "";
            using var activation = new DeferredTrackActivation(() => false);
            activation.Schedule(() => result += "old");
            activation.Schedule(() => result += "current");
            activation.RunPending();
            Assert.Equal("current", result);
            activation.Schedule(() => result += "stale");
            activation.Cancel(); activation.RunPending();
            Assert.Equal("current", result);
        });
    }

    [Fact]
    public void SingleVstiButtonClickSelectsCorrectTrackAndCancelsPendingLiveLoad()
    {
        using var ui = new AudioControlThread();
        ui.Invoke(() =>
        {
            var project = new MultitrackProject();
            var first = project.AddEmptyTrack();
            var second = project.AddEmptyTrack();
            var descriptor = new Vst3InstrumentDescriptor("Test", "Tests", "not-loaded.vst3",
                new Vst3ClassInfo("00000000-0000-0000-0000-000000000098", "Test", "Audio Module Class", "Instrument|Synth", "Tests", "1", "3.7"), "Instrument|Synth");
            first.Instrument = descriptor; second.Instrument = descriptor;
            var view = new SequencerView(); view.SetProject(project);
            var pressed = true;
            var nativeLoads = 0;
            var editorCalls = 0;
            MultitrackTrack? opened = null;
            using var activation = new DeferredTrackActivation(() => pressed);
            view.LiveTrackActivationRequested += track => activation.Schedule(() => nativeLoads++);
            view.InstrumentRequested += track =>
            {
                activation.Cancel();
                opened = track; editorCalls++;
                // A modal editor pumps the Dispatcher too: no queued selection may load here.
                activation.RunPending();
            };
            view.SelectTrack(first, activateLive: true);
            activation.RunPending();
            Assert.Equal(0, nativeLoads);
            var button = Descendants(view).OfType<Button>().Where(b => Equals(b.Tag, "instrument-editor")).ElementAt(1);
            pressed = false;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            activation.RunPending();
            Assert.Same(second, opened);
            Assert.Same(second, view.ActiveTrack);
            Assert.Equal(1, editorCalls);
            Assert.Equal(0, nativeLoads);
        });
    }

    [Fact]
    public void RealDispatcherTimerRunsWithoutBlockingSelectionCaller()
    {
        using var ui = new AudioControlThread();
        using var completed = new ManualResetEventSlim();
        DeferredTrackActivation? activation = null;
        ui.Invoke(() =>
        {
            activation = new DeferredTrackActivation(() => false);
            activation.Schedule(() => completed.Set());
            Assert.False(completed.IsSet);
        });
        try { Assert.True(completed.Wait(TimeSpan.FromSeconds(5))); }
        finally { ui.Invoke(() => activation!.Dispose()); }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }
}
