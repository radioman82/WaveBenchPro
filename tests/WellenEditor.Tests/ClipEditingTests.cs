using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class ClipEditingTests
{
    [Fact]
    public async Task LoadedInstrumentAudioCanSplitWithoutLosingInstrumentMidiOrSound()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "wb-instrument-split-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(root);
        try
        {
            var input = Environment.GetEnvironmentVariable("WAVEBENCH_SPLIT_PROJECT");
            Vst3InstrumentDescriptor? fixtureInstrument = null;
            if (string.IsNullOrEmpty(input))
            {
                input = System.IO.Path.Combine(root, "input.wbproj");
                using var source = AudioDocument.FromSamples(Enumerable.Range(0, 4000).Select(i => .2f * MathF.Sin(i * .1f)).ToArray(), 1, 48000);
                var fixture = new MultitrackProject(); fixture.Add(source);
                var track = fixture.Tracks[0];
                track.Name = "Rendered TestSynth";
                track.Instrument = new Vst3InstrumentDescriptor("TestSynth", "Test", "missing.vst3",
                    new NAudio.Vst3.Vst3ClassInfo("00000000-0000-0000-0000-000000000099", "TestSynth", "Audio Module Class", "Instrument|Synth", "Test", "1.0", "3.7"), "Instrument|Synth");
                fixtureInstrument = track.Instrument;
                track.InstrumentState = [1, 2, 3]; track.InstrumentPattern = InstrumentPattern.Bassline120Bpm;
                track.InstrumentCustomNotes = "C3/0/1"; track.InstrumentBpm = 120;
                await ProjectStorage.SaveReferenceAsync(input, fixture, CancellationToken.None);
            }
            var manifest = System.IO.File.ReadAllBytes(input);
            var loaded = await ProjectStorage.LoadReferenceAsync(input, CancellationToken.None);
            // Fixture availability is simulated without touching the user's VST cache.
            if (fixtureInstrument is not null) loaded.Project.Tracks[0].Instrument = fixtureInstrument;
            var created = new List<AudioDocument>();
            try
            {
                var project = loaded.Project; var before = project.RenderMixdown();
                var instruments = project.Tracks.Where(t => t.IsInstrumentTrack && t.Clips.Count > 0).ToArray();
                Assert.NotEmpty(instruments);
                var states = instruments.Select(t => (t.Id, Instrument: t.Instrument!, State: t.InstrumentState?.ToArray(), t.InstrumentPattern, t.InstrumentCustomNotes, t.InstrumentBpm)).ToArray();
                using var workspace = new ProjectWorkspace(); workspace.SetProject(project);
                using var control = new AudioControlThread();
                control.Invoke(() =>
                {
                    var view = new SequencerView(); view.SetProject(project); view.DocumentCreated += created.Add;
                    foreach (var track in instruments)
                    {
                        var clip = track.Clips[0]; var originalCount = track.Clips.Count;
                        view.SelectTrack(track, clip);
                        view.PositionSeconds = (clip.StartFrame + clip.Source.FrameCount * clip.DurationScale * project.SampleRate / clip.Source.SampleRate / 2) / project.SampleRate;
                        var command = view.CreateSplitCommand(track, clip);
                        Assert.True(command.IsEnabled); Assert.Contains("Gerenderten", command.Header.ToString());
                        command.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
                        Assert.Equal(originalCount + 1, track.Clips.Count);
                    }
                });
                workspace.MarkDirty();
                var after = project.RenderMixdown(); Assert.Equal(before.Length, after.Length);
                for (var i = 0; i < before.Length; i++) Assert.InRange(Math.Abs(before[i] - after[i]), 0, 1e-6f);
                workspace.Undo(); Assert.Equal(before, workspace.Project.RenderMixdown());
                workspace.Redo();
                var output = System.IO.Path.Combine(root, "split.wbproj");
                await ProjectStorage.SaveReferenceAsync(output, workspace.Project, CancellationToken.None);
                var reopened = await ProjectStorage.LoadReferenceAsync(output, CancellationToken.None);
                using var saved = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(output));
                try
                {
                    foreach (var state in states)
                    {
                        var track = reopened.Project.Tracks.Single(t => t.Id == state.Id);
                        var savedTrack = saved.RootElement.GetProperty("tracks").EnumerateArray().Single(t => t.GetProperty("id").GetGuid() == state.Id);
                        Assert.Equal(state.Instrument.ClassInfo.ClassId, savedTrack.GetProperty("instrument").GetProperty("classId").GetString());
                        if (fixtureInstrument is null) Assert.NotNull(track.Instrument);
                        Assert.Equal(state.State, track.InstrumentState); Assert.Equal(state.InstrumentPattern, track.InstrumentPattern);
                        Assert.Equal(state.InstrumentCustomNotes, track.InstrumentCustomNotes); Assert.Equal(state.InstrumentBpm, track.InstrumentBpm);
                    }
                    Assert.Equal(after, reopened.Project.RenderMixdown());
                }
                finally { foreach (var doc in reopened.Documents) doc.Dispose(); }
                Assert.Equal(manifest, System.IO.File.ReadAllBytes(input));
            }
            finally { foreach (var doc in created.Concat(loaded.Documents)) doc.Dispose(); }
        }
        finally { System.IO.Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void StandaloneSplitKeepsChannelsAndLeavesSharedProjectSourceUnchanged(int channels)
    {
        var samples = Enumerable.Range(0, 1000 * channels).Select(i => .2f * MathF.Sin(i * .1f)).ToArray();
        using var source = AudioDocument.FromSamples(samples, channels, 48000);
        var project = new MultitrackProject(); project.Add(source);
        var clip = project.Tracks[0].Clips[0]; var expected = project.RenderMixdown();
        var parts = DocumentSplit.CopyAtCursor(source, 300);
        using var left = parts.Left; using var right = parts.Right;
        Assert.Equal(300, left.FrameCount); Assert.Equal(700, right.FrameCount);
        Assert.Equal(channels, left.Channels); Assert.Equal(channels, right.Channels);
        Assert.Equal(samples, left.Samples.Concat(right.Samples).ToArray());
        Assert.Same(clip, project.Tracks[0].Clips[0]); Assert.Same(source, clip.Source);
        Assert.Equal(expected, project.RenderMixdown()); Assert.Equal(1000, source.FrameCount);
        Assert.True(left.IsModified); Assert.True(right.IsModified);
        Assert.Throws<ArgumentOutOfRangeException>(() => DocumentSplit.CopyAtCursor(source, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => DocumentSplit.CopyAtCursor(source, 1000));
    }

    [Fact]
    public void TrackSplitCommandUsesCursorWithoutRequiringRightClickOnClip()
    {
        using var source = AudioDocument.FromSamples(new float[1000], 1, 44100);
        using var control = new AudioControlThread();
        control.Invoke(() =>
        {
            var project = new MultitrackProject(); project.Add(source); project.Add(source);
            var view = new SequencerView(); view.SetProject(project);
            var track = project.Tracks[0]; view.SelectTrack(track);
            view.PositionSeconds = 500d / 44100;
            var command = view.CreateSplitCommand(track);
            Assert.True(command.IsEnabled);
            var created = new List<AudioDocument>(); view.DocumentCreated += created.Add;
            try
            {
                command.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
                Assert.Equal(2, track.Clips.Count); Assert.Single(project.Tracks[1].Clips);
                Assert.Equal(500, track.Clips[1].StartFrame);
                Assert.NotNull(view.ActiveClip);
                view.PositionSeconds = 0;
                var disabled = view.CreateSplitCommand(track);
                Assert.False(disabled.IsEnabled);
                Assert.Contains("innerhalb", disabled.ToolTip.ToString());
                Assert.True(System.Windows.Controls.ToolTipService.GetShowOnDisabled(disabled));
                Assert.False(view.CreateSplitCommand(project.AddEmptyTrack()).IsEnabled);
            }
            finally { foreach (var doc in created) doc.Dispose(); }
        });
    }

    [Fact]
    public void SelectingTrackAndClipDoesNotModifyOtherAudioAndClearsStaleSelection()
    {
        using var source = AudioDocument.FromSamples(new float[1000], 1, 44100);
        using var control = new AudioControlThread();
        control.Invoke(() =>
        {
            var project = new MultitrackProject(); project.Add(source); project.Add(source);
            var view = new SequencerView(); view.SetProject(project);
            var track = project.Tracks[1]; var clip = track.Clips[0];
            view.SelectTrack(track, clip);
            Assert.Same(track, view.ActiveTrack); Assert.Same(clip, view.ActiveClip);
            Assert.Single(project.Tracks[0].Clips); Assert.Single(project.Tracks[1].Clips);
            view.SetProject(project);
            Assert.Same(clip, view.ActiveClip);
            view.SelectTrack(project.Tracks[0]);
            Assert.Same(project.Tracks[0], view.ActiveTrack); Assert.Null(view.ActiveClip);
            Assert.Throws<InvalidOperationException>(() => view.SelectTrack(project.Tracks[0], clip));
            view.SelectTrack(track, clip); project.Remove(track); view.SetProject(project);
            Assert.Null(view.ActiveTrack); Assert.Null(view.ActiveClip);
            view.SetProject(new MultitrackProject());
            Assert.Null(view.ActiveTrack);
        });
    }

    [Theory]
    [InlineData(0, 1000)]
    [InlineData(250, 750)]
    [InlineData(0, 500)]
    [InlineData(500, 1000)]
    public void RemovingRangeKeepsOutsideAudioPositionsAndOtherSources(int from, int to)
    {
        using var source = AudioDocument.FromSamples(Enumerable.Range(0, 1000).Select(i => .3f * MathF.Sin(i * .1f)).ToArray(), 1, 44100);
        using var other = AudioDocument.FromSamples(new float[2000], 1, 44100);
        var project = new MultitrackProject(); project.Add(source); project.Add(other);
        var track = project.Tracks[0];
        track.Clips[0].FadeInMs = 5; track.Clips[0].FadeOutMs = 7; track.Clips[0].GainDb = -3;
        var unaffected = project.Tracks[1].Clips[0]; unaffected.StartFrame = 100;
        var before = project.RenderMixdown();
        var result = ClipEditing.RemoveRange(track, from, to);
        try
        {
            var after = project.RenderMixdown();
            Assert.Equal(1, result.AffectedClips);
            Assert.Same(unaffected, project.Tracks[1].Clips[0]);
            Assert.Equal(100, unaffected.StartFrame);
            Assert.Equal(before.Length, after.Length);
            for (var i = 0; i < after.Length; i++)
                Assert.InRange(Math.Abs(after[i] - (i / 2 >= from && i / 2 < to ? 0 : before[i])), 0, 1e-6f);
            Assert.Equal(1000, source.FrameCount);
        }
        finally { foreach (var document in result.Documents) document.Dispose(); }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    public void SplitPreservesDryAudioAndDoesNotApplyTrackEffectsTwice(double stretch)
    {
        using var source = AudioDocument.FromSamples(Enumerable.Range(0, 8000).Select(i => .4f * MathF.Sin(i * .15f)).ToArray(), 1, 48000);
        var project = new MultitrackProject(); project.Add(source);
        var track = project.Tracks[0]; var original = track.Clips[0];
        original.StartFrame = 11; original.DurationScale = stretch;
        original.GainDb = -3; original.FadeInMs = 100; original.FadeOutMs = 110;
        original.Name = "Gesang"; original.ColorHex = "#6799D7";
        track.SetEffects(new[] { new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.Gain, new EffectSettings { GainDb = -6 }) });
        var before = project.RenderMixdown();
        var parts = ClipEditing.Split(track, original, 3011);
        try
        {
            var after = project.RenderMixdown();
            Assert.Equal(before.Length, after.Length);
            for (var i = 0; i < before.Length; i++) Assert.InRange(Math.Abs(before[i] - after[i]), 0, 1e-6f);
            Assert.Equal(2, track.Clips.Count);
            Assert.Equal(11, track.Clips[0].StartFrame);
            Assert.Equal(3011, track.Clips[1].StartFrame);
            Assert.All(track.Clips, clip => Assert.Equal("#6799D7", clip.ColorHex));
            Assert.DoesNotContain(track.Clips, clip => ReferenceEquals(clip.Source, source));
            Assert.Equal(8000, source.FrameCount);
        }
        finally { parts.Left.Dispose(); parts.Right.Dispose(); }
    }

    [Fact]
    public void DuplicatedClipRetainsParametersAndGetsIndependentIdentity()
    {
        using var source = AudioDocument.FromSamples(new float[100], 1, 44100);
        var original = new MultitrackClip(source, 10) { Name = "Original", ColorHex = "#4CBFB0", GainDb = -5, FadeInMs = 12, FadeOutMs = 8, DurationScale = 1.2 };
        var copy = original.CopyAt(112);
        Assert.NotEqual(original.Id, copy.Id);
        Assert.Same(original.Source, copy.Source);
        Assert.Equal(112, copy.StartFrame);
        Assert.Equal(original.Name, copy.Name); Assert.Equal(original.ColorHex, copy.ColorHex);
        Assert.Equal(original.DurationScale, copy.DurationScale);
        Assert.Equal(original.GainDb, copy.GainDb);
        Assert.Equal(original.FadeInMs, copy.FadeInMs); Assert.Equal(original.FadeOutMs, copy.FadeOutMs);
    }
}
