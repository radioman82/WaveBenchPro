using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.Midi;
using NAudio.Vst3;
using NAudio.Wave;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class LiveInstrumentRecordingTests
{
    private sealed class Instrument(int channels = 2, float level = .25f, bool shaped = false) : IMidiInstrument
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(44100, channels);
        public bool Active;
        public bool Sustain;
        public int Panics;
        public long Frames;
        public Action? OnRead;
        public void ProcessMidiEvent(MidiEvent message)
        {
            if (message is ControlChangeEvent cc && (int)cc.Controller == 64) Sustain = cc.ControllerValue >= 64;
            if (message is NoteEvent note) Active = message.CommandCode == MidiCommandCode.NoteOn && note.Velocity > 0;
        }
        public void AllSoundOff() { Active = false; Panics++; }
        public int Read(Span<float> samples)
        {
            samples.Fill(Active ? level : 0);
            if (Active && shaped)
                for (var index = 0; index < samples.Length; index++)
                {
                    var frame = Frames + index / channels;
                    samples[index] = level * (.55f + .45f * MathF.Sin(2 * MathF.PI * frame / 22050)) * MathF.Sin(2 * MathF.PI * 220 * frame / 44100);
                }
            Frames += samples.Length / channels;
            var action = OnRead; OnRead = null; action?.Invoke();
            return samples.Length;
        }
        public int Read(float[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
    }

    private static string Root() => Path.Combine(Path.GetTempPath(), "wb-live-take-" + Guid.NewGuid().ToString("N"));
    private static MidiEvent On() => MidiEvent.FromRawMessage(0x00643c90);
    private static MidiEvent Off() => MidiEvent.FromRawMessage(0x00003c80);

    [Fact]
    public async Task RecordsExactlyTheLiveAudioAndPublishesPeaksBeforeStop()
    {
        var root = Root();
        try
        {
            var instrument = new Instrument();
            using var preview = new InteractiveVstPreview(instrument, Dispatcher.CurrentDispatcher);
            await using var take = new LiveInstrumentTake(44100, root);
            preview.StartAudioRecording(take); preview.SendMidi(On());
            var expected = new List<float>();
            foreach (var size in new[] { 2, 256, 1920, 500, 8192 })
            {
                var samples = new float[size]; preview.Read(samples); expected.AddRange(samples);
            }
            var min = new float[10]; var max = new float[10];
            Assert.True(SpinWait.SpinUntil(() => { take.ReadPeaks(0, take.FrameCount, min, max); return max.Max() > .2f; }, TimeSpan.FromSeconds(2)));
            Assert.True(preview.IsRecordingMidi); // Peaks already exist before stopping or offline rendering.
            preview.SendMidi(Off());
            var release = new float[256]; preview.Read(release); expected.AddRange(release);
            Assert.Same(take, preview.DetachAudioRecording());
            var notes = preview.StopMidiRecording();
            var note = Assert.Single(notes);
            Assert.Equal(0, note.StartSeconds);
            Assert.Equal((expected.Count - release.Length) / 2d / 44100, note.DurationSeconds, 10);
            using var document = await take.CompleteAsync("Live-Test.wav");
            Assert.NotNull(document); Assert.Equal(expected, document.Samples);
            Assert.Equal(expected.Count / 2, document.FrameCount);
            Assert.False(take.Overflowed); Assert.Null(take.Error);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void PanicReleasesHeldAndQueuedNotesAndAllowsPlayingAgain()
    {
        var instrument = new Instrument();
        using var preview = new InteractiveVstPreview(instrument, Dispatcher.CurrentDispatcher);
        preview.SendMidi(new ControlChangeEvent(0, 1, (MidiController)64, 127));
        preview.SendMidi(On()); preview.Read(new float[256]);
        preview.SendMidi(On());
        preview.Panic();
        var stopped = new float[256]; preview.Read(stopped);
        Assert.All(stopped, sample => Assert.Equal(0, sample));
        Assert.True(instrument.Panics > 0);
        Assert.False(instrument.Sustain);
        preview.SendMidi(On()); preview.Read(stopped);
        Assert.Contains(stopped, sample => sample > 0);
    }

    [Fact]
    public void SameInputSelectionDoesNotPanicOrReleaseHeldNotes()
    {
        var instrument = new Instrument();
        using var preview = new InteractiveVstPreview(instrument, Dispatcher.CurrentDispatcher);
        preview.SendMidi(On()); preview.Read(new float[256]);
        for (var index = 0; index < 20; index++) preview.SetInput(null);
        var next = new float[256]; preview.Read(next);
        Assert.All(next, sample => Assert.Equal(.25f, sample));
        Assert.Equal(0, instrument.Panics);
    }

    [Fact]
    public void EventsArrivingDuringPullAreAppliedAtNext128FrameBoundary()
    {
        var instrument = new Instrument();
        using var preview = new InteractiveVstPreview(instrument, Dispatcher.CurrentDispatcher);
        instrument.OnRead = () => preview.SendMidi(On());
        var samples = new float[2048]; preview.Read(samples);
        Assert.All(samples.Take(256), sample => Assert.Equal(0, sample));
        Assert.All(samples.Skip(256), sample => Assert.Equal(.25f, sample));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void OutputIsFrameAlignedStereoAndDoesNotHardClipSynthWaveform(int channels)
    {
        using var preview = new InteractiveVstPreview(new Instrument(channels, 1.1f), Dispatcher.CurrentDispatcher);
        preview.SendMidi(On());
        var samples = new float[1920]; preview.Read(samples);
        Assert.Equal(2, preview.WaveFormat.Channels);
        Assert.All(samples, sample => Assert.Equal(1.1f, sample));
    }

    [Fact]
    public void GainChangeIsRampedInsteadOfAnInstantDiscontinuity()
    {
        using var preview = new InteractiveVstPreview(new Instrument(level: .5f), Dispatcher.CurrentDispatcher);
        preview.SendMidi(On()); preview.Read(new float[512]);
        preview.Volume = 0;
        var samples = new float[1024]; preview.Read(samples);
        Assert.InRange(samples[0], .49f, .5f);
        for (var index = 2; index < samples.Length; index += 2) Assert.InRange(Math.Abs(samples[index] - samples[index - 2]), 0, .003f);
        Assert.Equal(0, samples[^1]);
    }

    [Fact]
    public async Task CaptureDoesNotAllocateInSteadyAudioCallback()
    {
        var root = Root();
        try
        {
            using var preview = new InteractiveVstPreview(new Instrument(), Dispatcher.CurrentDispatcher);
            await using var take = new LiveInstrumentTake(44100, root);
            preview.StartAudioRecording(take); preview.SendMidi(On());
            var samples = new float[256];
            for (var index = 0; index < 10; index++) preview.Read(samples);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var index = 0; index < 64; index++) preview.Read(samples);
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            preview.DetachAudioRecording(); preview.StopMidiRecording();
            Assert.Equal(0, bytes);
            using var document = await take.CompleteAsync("Reserved.wav");
            Assert.False(take.Overflowed);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task UnadoptedNonemptyTakeIsRetainedForRecovery()
    {
        var root = Root();
        try
        {
            var take = new LiveInstrumentTake(44100, root);
            take.Append(new float[512]);
            await take.DisposeAsync();
            using var reader = new WaveFileReader(take.Path);
            Assert.Equal(512 * sizeof(float), reader.Length);
        }
        finally { Directory.Delete(root, true); }
    }

    private sealed class BlockingSink : IRecordingSink
    {
        private readonly IRecordingSink sink;
        private readonly ManualResetEventSlim entered, release;
        internal BlockingSink(string path, WaveFormat format, ManualResetEventSlim entered, ManualResetEventSlim release)
        { sink = new WaveFileRecordingSink(path, format); this.entered = entered; this.release = release; }
        public void Write(byte[] buffer, int offset, int count)
        { entered.Set(); if (!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException(); sink.Write(buffer, offset, count); }
        public void Dispose() => sink.Dispose();
    }

    [Fact]
    public async Task BlockedDiskNeverBlocksLiveAudioAndIncompleteTakeRemainsRecoverable()
    {
        var root = Root();
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        try
        {
            using var preview = new InteractiveVstPreview(new Instrument(), Dispatcher.CurrentDispatcher);
            await using var take = new LiveInstrumentTake(44100, root, queuePackets: 1,
                sinkFactory: (path, format) => new BlockingSink(path, format, entered, release));
            preview.StartAudioRecording(take); preview.SendMidi(On());
            var samples = new float[256]; preview.Read(samples);
            Assert.True(entered.Wait(TimeSpan.FromSeconds(2)));
            // The writer is still blocked. Reads must complete and remain audible even when capture overflows.
            for (var index = 0; index < 10; index++) preview.Read(samples);
            Assert.True(take.Overflowed); Assert.All(samples, sample => Assert.Equal(.25f, sample));
            preview.DetachAudioRecording(); preview.StopMidiRecording(); release.Set();
            await Assert.ThrowsAsync<IOException>(() => take.CompleteAsync("Partial.wav"));
            Assert.True(File.Exists(take.Path));
            Assert.False(entered.IsSet && !release.IsSet);
        }
        finally { release.Set(); Directory.Delete(root, true); }
    }

    [Fact]
    public async Task LiveWaveformIsDrawnBeforeStopWithoutMutatingProjectOrRebuildingTracks()
    {
        var root = Root();
        try
        {
            using var preview = new InteractiveVstPreview(new Instrument(shaped: true), Dispatcher.CurrentDispatcher);
            await using var take = new LiveInstrumentTake(44100, root);
            preview.StartAudioRecording(take); preview.SendMidi(On());
            var samples = new float[1024];
            for (var index = 0; index < 100; index++) preview.Read(samples);
            var min = new float[2]; var max = new float[2];
            Assert.True(SpinWait.SpinUntil(() => { take.ReadPeaks(0, take.FrameCount, min, max); return max.Max() > .2f; }, TimeSpan.FromSeconds(2)));
            using var ui = new AudioControlThread();
            ui.Invoke(() =>
            {
                using var workspace = new ProjectWorkspace();
                var project = workspace.Project;
                project.HorizontalZoom = 128;
                var track = project.AddEmptyTrack(); track.Name = "VSTi – laufende Liveaufnahme"; workspace.MarkClean();
                var view = new SequencerView(); view.SetProject(project);
                view.Measure(new Size(1100, 420)); view.Arrange(new Rect(0, 0, 1100, 420)); view.UpdateLayout();
                view.BeginRecordingPreview(track.Id, 0, take);
                view.UpdateRecordingPreview(40000);
                view.PositionSeconds = 40000d / 44100;
                view.UpdateLayout();
                Assert.Equal(40000, view.RecordingPreviewFrames); Assert.Empty(track.Clips); Assert.False(workspace.IsDirty);
                var image = new RenderTargetBitmap(1100, 420, 96, 96, PixelFormats.Pbgra32);
                image.Render(view);
                var pixels = new byte[1100 * 420 * 4]; image.CopyPixels(pixels, 1100 * 4, 0);
                // Live overlay uses Salmon, unlike the dark background and blue track controls.
                Assert.True(Enumerable.Range(0, pixels.Length / 4).Count(i => i % 1100 > 240 && i / 1100 is > 35 and < 85 &&
                    pixels[i * 4 + 2] > 230 && pixels[i * 4 + 1] is > 100 and < 150 && pixels[i * 4] is > 90 and < 140) > 300);
                var output = Environment.GetEnvironmentVariable("WAVEBENCH_LIVE_PREVIEW_PNG");
                if (!string.IsNullOrEmpty(output))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
                    var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
                    using var file = File.Create(output); encoder.Save(file);
                }
                view.EndRecordingPreview(); Assert.Equal(0, view.RecordingPreviewFrames);
            });
            preview.DetachAudioRecording(); preview.StopMidiRecording();
            using var document = await take.CompleteAsync("Visual.wav");
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void LiveMixerAndMeterBypassReadAheadAndHonorCursorBeyondBackingEnd()
    {
        using var preview = new InteractiveVstPreview(new Instrument(), Dispatcher.CurrentDispatcher);
        var mixer = new MultitrackWaveProvider(new MultitrackProject(), liveOverlay: preview, extendForRecording: true);
        mixer.ConfigurePlayback(100001, 1, loop: false);
        using var meter = new MeteringWaveProvider(mixer);
        Assert.False(HardwareReadAhead.NeedsWorker(mixer)); Assert.False(HardwareReadAhead.NeedsWorker(meter));
        mixer.Read(new byte[128 * 8]);
        Assert.Equal(100129, mixer.AudibleFrame(0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ArmedInstrumentOnlyContinuesPastLastClipWhenLoopIsEnabled(bool loop)
    {
        using var audio = AudioDocument.FromSamples(new float[1000 * 2], 2, 44100);
        using var preview = new InteractiveVstPreview(new Instrument(), Dispatcher.CurrentDispatcher);
        var project = new MultitrackProject(); project.Add(audio);
        var mixer = new MultitrackWaveProvider(project, liveOverlay: preview);
        mixer.ConfigurePlayback(0, 1000, loop);
        var buffer = new byte[1500 * 8];
        Assert.Equal((loop ? 1500 : 1000) * 8, mixer.Read(buffer));
        Assert.Equal(loop ? 500 : 1000, mixer.AudibleFrame(0));
        Assert.Equal(loop ? buffer.Length : 0, mixer.Read(buffer));
        if (!loop) Assert.Equal(0, mixer.Read(buffer)); // EOF remains stopped; no implicit restart.
    }

    [Fact]
    public void RecordingContinuesBeyondExistingClipsButEmptyPlaybackDoesNotRunForever()
    {
        using var audio = AudioDocument.FromSamples(new float[1000 * 2], 2, 44100);
        using var preview = new InteractiveVstPreview(new Instrument(), Dispatcher.CurrentDispatcher);
        var project = new MultitrackProject(); project.Add(audio);
        var recording = new MultitrackWaveProvider(project, liveOverlay: preview, extendForRecording: true);
        var buffer = new byte[1500 * 8];
        Assert.Equal(buffer.Length, recording.Read(buffer)); Assert.Equal(1500, recording.AudibleFrame(0));
        var empty = new MultitrackWaveProvider(new MultitrackProject(), liveOverlay: preview);
        Assert.Equal(0, empty.Read(buffer)); Assert.Equal(0, empty.AudibleFrame(0));
    }

    [Fact]
    public void RecordingStopResetsImportPositionWithoutMovingRecordedClip()
    {
        using var recorded = AudioDocument.FromSamples(new float[1000 * 2], 2, 44100, "VSTi-Aufnahme.wav");
        using var imported = AudioDocument.FromSamples(new float[2000 * 2], 2, 44100, "Neue WAV.wav");
        using var ui = new AudioControlThread();
        ui.Invoke(() =>
        {
            using var workspace = new ProjectWorkspace();
            var project = new MultitrackProject(); project.Add(recorded);
            project.Tracks[0].Clips[0].StartFrame = 12345;
            workspace.SetProject(project);
            workspace.MarkClean();
            var view = new SequencerView(); view.SetProject(project);
            view.PositionSeconds = 8; project.CursorPosition = 8 * 44100;
            view.ResetCursorToStart();
            Assert.Equal(0, view.PositionSeconds); Assert.Equal(0, project.CursorPosition);
            Assert.False(workspace.IsDirty); Assert.False(workspace.CanUndo);
            var insertAt = (long)Math.Round(view.PositionSeconds * project.SampleRate);
            workspace.ExecuteProject(new("import_audio", Payload:
                new ProjectWorkspace.ImportAudioPayload(new[] { imported }, null, insertAt)));
            Assert.Equal(0, project.Tracks[1].Clips[0].StartFrame);
            Assert.Equal(12345, project.Tracks[0].Clips[0].StartFrame);
            Assert.Same(recorded, project.Tracks[0].Clips[0].Source);
        });
    }

    [Fact]
    public void NormalPlaybackAlsoReachesEofThroughLowLatencyOutputResampler()
    {
        using var audio = AudioDocument.FromSamples(new float[1000 * 2], 2, 44100);
        using var preview = new InteractiveVstPreview(new Instrument(), Dispatcher.CurrentDispatcher);
        var project = new MultitrackProject(); project.Add(audio);
        var mixer = new MultitrackWaveProvider(project, liveOverlay: preview);
        using var meter = new MeteringWaveProvider(mixer);
        var output = LiveOutputFormat.Adapt(meter, WaveFormat.CreateIeeeFloatWaveFormat(48000, 2),
            new AudioDeviceConfiguration { BufferMilliseconds = 10, PreferEventSync = true });
        var buffer = new byte[480 * 8];
        var bytes = 0;
        for (var index = 0; index < 10; index++) bytes += output.Read(buffer);
        Assert.InRange(bytes, 1000 * 8, 1600 * 8);
        Assert.Equal(0, output.Read(buffer)); Assert.Equal(1000, mixer.AudibleFrame(0));
    }

    [Fact]
    public void SharedLiveOutputMatchesEngineRateWithoutChangingRecordingRateOrExplicitSettings()
    {
        using var preview = new InteractiveVstPreview(new Instrument(), Dispatcher.CurrentDispatcher);
        var config = new AudioDeviceConfiguration { BufferMilliseconds = 10, PreferEventSync = true };
        var engine = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        var output = LiveOutputFormat.Adapt(preview, engine, config);
        Assert.Equal(48000, output.WaveFormat.SampleRate); Assert.Equal(44100, preview.WaveFormat.SampleRate);
        preview.SendMidi(On()); var buffer = new byte[480 * 8]; Assert.Equal(buffer.Length, output.Read(buffer));
        Assert.Contains(MemoryMarshal.Cast<byte, float>(buffer).ToArray(), sample => sample > .1f);
        Assert.Same(preview, LiveOutputFormat.Adapt(preview, engine, config with { Backend = AudioBackendKind.Asio }));
        Assert.Same(preview, LiveOutputFormat.Adapt(preview, engine, config with { SampleRate = 44100 }));
        Assert.Same(preview, LiveOutputFormat.Adapt(preview, engine, config with { BufferMilliseconds = 50 }));
    }

    [Fact]
    public async Task InstrumentTakeCommitsAudioMidiPresetAndExactNonGridPositionAsOneUndoStep()
    {
        var root = Root(); Directory.CreateDirectory(root);
        try
        {
            using var backing = AudioDocument.FromSamples(new float[200], 2, 44100, "Backing.wav");
            using var captured = AudioDocument.FromSamples(new[] { .1f, -.1f, .2f, -.2f }, 2, 44100, "Take.wav"); captured.MarkModified();
            using var workspace = new ProjectWorkspace();
            var project = new MultitrackProject(); project.Add(backing);
            var track = project.AddEmptyTrack();
            track.Instrument = new Vst3InstrumentDescriptor("TestSynth", "Tests", "not-installed-live.vst3",
                new Vst3ClassInfo("00000000-0000-0000-0000-000000000097", "TestSynth", "Audio Module Class", "Instrument|Synth", "Tests", "1.0", "3.7"), "Instrument|Synth");
            track.InstrumentState = new byte[] { 1 }; workspace.SetProject(project);
            const string notes = "[{\"Pitch\":60,\"Velocity\":0.7,\"StartSeconds\":0.1,\"DurationSeconds\":0.3}]";
            workspace.ExecuteProject(new("record_instrument_take", TargetId: track.Id,
                Payload: new ProjectWorkspace.InstrumentTakePayload(captured, 12345, notes, new byte[] { 2 })));
            Assert.Equal(12345, track.Clips[0].StartFrame); Assert.Same(captured, track.Clips[0].Source);
            workspace.Undo(); Assert.Empty(workspace.Project.Tracks[1].Clips);
            Assert.Equal(new byte[] { 1 }, workspace.Project.Tracks[1].InstrumentState); Assert.False(workspace.CanUndo);
            workspace.Redo(); Assert.Equal(notes, workspace.Project.Tracks[1].InstrumentCustomNotes);
            var file = Path.Combine(root, "recorded.wbproj"); await workspace.SaveAsync(file, ProjectSaveMode.Portable, CancellationToken.None);
            var loaded = await ProjectStorage.LoadReferenceAsync(file, CancellationToken.None);
            try
            {
                Assert.Equal(captured.Samples, loaded.Project.Tracks[1].Clips[0].Source.Samples);
                Assert.Equal(12345, loaded.Project.Tracks[1].Clips[0].StartFrame);
                Assert.Equal(notes, loaded.Project.Tracks[1].InstrumentCustomNotes);
                Assert.Equal(new byte[] { 2 }, loaded.Project.Tracks[1].InstrumentState);
                Assert.Single(loaded.Project.Tracks[0].Clips);
            }
            finally { foreach (var doc in loaded.Documents) doc.Dispose(); }
        }
        finally { Directory.Delete(root, true); }
    }
}
