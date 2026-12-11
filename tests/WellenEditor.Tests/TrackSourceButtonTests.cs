using System.IO;
using System.Windows;
using System.Windows.Controls;
using NAudio.Vst3;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class TrackSourceButtonTests
{
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        { yield return child; foreach (var item in Descendants(child)) yield return item; }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void SourceButtonAndArrowRespectActualTrackType(bool instrument, bool populatedAudio)
    {
        using var ui = new AudioControlThread();
        ui.Invoke(() =>
        {
            using var audio = AudioDocument.FromSamples(new float[100], 1, 44100);
            var project = new MultitrackProject();
            if (populatedAudio) project.Add(audio); else project.AddEmptyTrack();
            var track = project.Tracks[0]; track.Name = "VST sample.wav"; // A name must never turn audio into an instrument.
            if (instrument) track.Instrument = new Vst3InstrumentDescriptor("Test", "Tests", "not-loaded.vst3",
                new Vst3ClassInfo("00000000-0000-0000-0000-000000000098", "Test", "Audio Module Class", "Instrument|Synth", "Tests", "1", "3.7"), "Instrument|Synth");
            var view = new SequencerView(); view.SetProject(project); view.PositionSeconds = 1.5;
            var audioCalls = 0; var editorCalls = 0; var chooserCalls = 0;
            view.AudioInsertRequested += (id, frame) => { audioCalls++; Assert.Equal(track.Id, id); Assert.Equal(66150, frame); };
            view.InstrumentRequested += selected => { editorCalls++; Assert.Same(track, selected); };
            view.InstrumentChangeRequested += selected => { chooserCalls++; Assert.Same(track, selected); };
            var buttons = Descendants(view).OfType<Button>().ToArray();
            buttons.Single(button => Equals(button.Tag, instrument ? "instrument-editor" : "audio-source")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            buttons.Single(button => Equals(button.Tag, "track-source-choose")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(instrument ? 0 : 2, audioCalls);
            Assert.Equal(instrument ? 1 : 0, editorCalls); Assert.Equal(instrument ? 1 : 0, chooserCalls);
            Assert.Same(track, view.ActiveTrack);
            Assert.Equal(populatedAudio ? 1 : 0, track.Clips.Count);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SamplePickerUsesConfiguredFoldersAndNeverOffersProjectsOrPlugins(bool sampleFolderExists)
    {
        using var ui = new AudioControlThread();
        var root = Path.Combine(Path.GetTempPath(), "wb-sample-picker-" + Guid.NewGuid().ToString("N"));
        try
        {
            var samples = Path.Combine(root, "samples"); var waves = Path.Combine(root, "waves"); var recent = Path.Combine(root, "recent");
            Directory.CreateDirectory(waves); Directory.CreateDirectory(recent); if (sampleFolderExists) Directory.CreateDirectory(samples);
            ui.Invoke(() =>
            {
                var picker = AudioSamplePicker.Create(new AppSettings { SamplesDirectory = samples, WavesDirectory = waves, LastOpenedAudioDirectory = recent });
                Assert.Equal(sampleFolderExists ? samples : waves, picker.InitialDirectory);
                Assert.True(picker.Multiselect); Assert.Contains("*.wav", picker.Filter);
                Assert.DoesNotContain("wbproj", picker.Filter); Assert.DoesNotContain("vst", picker.Filter);
                Assert.Contains(picker.CustomPlaces, place => place.Path == waves);
                if (sampleFolderExists) Assert.Contains(picker.CustomPlaces, place => place.Path == samples);
            });
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
