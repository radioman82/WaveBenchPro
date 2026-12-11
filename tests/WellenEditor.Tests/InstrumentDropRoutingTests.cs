using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NAudio.Vst3;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class InstrumentDropRoutingTests
{
    private static Vst3InstrumentDescriptor Synth() => new("Test synth", "Tests", "not-loaded.vst3",
        new Vst3ClassInfo("00000000-0000-0000-0000-000000000098", "Test synth", "Audio Module Class", "Instrument|Synth", "Tests", "1", "3.7"), "Instrument|Synth");
    private static void OnSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); } catch (Exception exception) { error = exception; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }
    private static void Layout(SequencerView view)
    { view.Measure(new Size(900, 600)); view.Arrange(new Rect(0, 0, 900, 600)); view.UpdateLayout(); }

    [Fact]
    public void PreviewDropOnEmptySequencerRoutesDescriptorWithoutChildTimelineTarget() => OnSta(() =>
    {
        var view = new SequencerView(); view.SetProject(new MultitrackProject()); Layout(view);
        Vst3InstrumentDescriptor? actual = null; Guid? target = Guid.NewGuid();
        view.InstrumentDropped += (descriptor, id) => { actual = descriptor; target = id; };
        var expected = Synth(); var data = new DataObject("WaveBench.Vst3Instrument", expected);
        var constructor = typeof(DragEventArgs).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(constructor => constructor.GetParameters().Length == 5);
        var args = (DragEventArgs)constructor.Invoke(new object[] { data, DragDropKeyStates.LeftMouseButton, DragDropEffects.Copy, view, new Point(50, 350) });
        args.RoutedEvent = DragDrop.PreviewDropEvent; view.RaiseEvent(args);
        Assert.True(args.Handled); Assert.Same(expected, actual); Assert.Null(target);
    });

    [Fact]
    public void PopulatedAudioTargetRejectsInstrumentWithoutRaisingInsertion() => OnSta(() =>
    {
        using var audio = AudioDocument.FromSamples(new float[100], 1, 44100);
        var project = new MultitrackProject(); project.Add(audio);
        var view = new SequencerView(); view.SetProject(project); Layout(view);
        var calls = 0; view.InstrumentDropped += (_, _) => calls++;
        Assert.False(view.CanDropInstrument(new Point(40, 70)));
        Assert.False(view.DropInstrument(Synth(), new Point(40, 70))); Assert.Equal(0, calls);
        Assert.True(view.DropInstrument(Synth(), new Point(40, 450))); Assert.Equal(1, calls);
    });

    [Fact]
    public void InstrumentHeaderDropKeepsExactTrackIdentity() => OnSta(() =>
    {
        var project = new MultitrackProject(); for (var index = 0; index < 3; index++) project.AddEmptyTrack();
        project.Tracks[1].Instrument = Synth();
        var view = new SequencerView(); view.SetProject(project); Layout(view);
        Guid? target = null; view.InstrumentDropped += (_, id) => target = id;
        Assert.True(view.DropInstrument(Synth(), new Point(30, 180)));
        Assert.Equal(project.Tracks[1].Id, target);
    });
}
