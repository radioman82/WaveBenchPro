using System.Diagnostics;
using System.IO;
using System.Text.Json;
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

/// <summary>Explicitly opt-in, short shared-mode hardware probe. Never runs an exclusive device or opens a plugin window.</summary>
public sealed class LiveVstiNativeProbeTests
{
    private sealed class TimedInstrument(IMidiInstrument source) : IMidiInstrument
    {
        private readonly long[] ticks = new long[100000];
        private int count;
        public WaveFormat WaveFormat => source.WaveFormat;
        public void ProcessMidiEvent(MidiEvent message) => source.ProcessMidiEvent(message);
        public void AllSoundOff() => source.AllSoundOff();
        public int Read(Span<float> samples)
        {
            var start = Stopwatch.GetTimestamp(); var read = source.Read(samples);
            var index = count; if (index < ticks.Length) { ticks[index] = Stopwatch.GetTimestamp() - start; count = index + 1; }
            return read;
        }
        internal double[] Milliseconds() => ticks.Take(count).Select(tick => tick * 1000d / Stopwatch.Frequency).Order().ToArray();
    }

    [Fact]
    public async Task OptInDx7SharedOutputRecordsLiveAudioMidiAndPeaks()
    {
        var root = Environment.GetEnvironmentVariable("WAVEBENCH_NATIVE_LIVE_PROBE");
        if (string.IsNullOrEmpty(root)) return;
        Directory.CreateDirectory(root);
        var config = AudioHardwareSettings.Output with { BufferMilliseconds = 10, PreferEventSync = true };
        Assert.Equal(AudioBackendKind.WasapiShared, config.Backend);
        var descriptor = Vst3InstrumentCatalog.LoadCache().First(d => d.Path.Contains("DX7", StringComparison.OrdinalIgnoreCase));
        using var control = new AudioControlThread();
        var plugin = control.Invoke(() =>
        {
            var module = Vst3ModulePool.GetOrLoad(descriptor.Path);
            return module.CreatePlugin(Vst3EffectCatalog.ResolveClassInfo(module, descriptor.ClassInfo.ClassId), 44100, 512);
        });
        try
        {
            var timed = new TimedInstrument(new Vst3MidiInstrument(plugin));
            using var preview = new InteractiveVstPreview(timed, Dispatcher.CurrentDispatcher);
            using var backing = AudioDocument.Load(@"D:\develop\WellenEditor\portable-wasapi\DHDL Demo.wav");
            var project = new MultitrackProject(); project.Add(backing);
            project.HorizontalZoom = 128;
            project.Tracks[0].Gain = .02;
            var track = project.AddEmptyTrack(); track.Name = "DX7 V – Live-MIDI-Abnahme"; track.Instrument = descriptor;
            track.Gain = .15; // Quiet probe; no change to the user's persisted output or Windows volume.
            preview.MonitorTrack = track; preview.MonitorProject = project;
            for (var index = 0; index < 32; index++) preview.Read(new float[256]);
            await using var take = new LiveInstrumentTake(44100, root);
            using var loopback = new WasapiRecordingCapture(config with { Backend = AudioBackendKind.WasapiLoopback, SampleRate = 0 });
            var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            long loopbackSamples = 0; float loopbackPeak = 0;
            Exception? captureError = null;
            var discontinuities = 0;
            var discontinuitiesAfterFirstPacket = 0;
            var discontinuitiesAfterWarmup = 0;
            long missingDeviceFrames = 0;
            var packets = 0;
            var captureEvents = new System.Collections.Concurrent.ConcurrentQueue<object>();
            long expectedPosition = -1;
            long firstPacketTicks = 0;
            loopback.PacketAvailable += (bytes, discontinuity, position) =>
            {
                var packet = Interlocked.Increment(ref packets);
                var now = Stopwatch.GetTimestamp();
                if (firstPacketTicks == 0) firstPacketTicks = now;
                if (discontinuity) captureEvents.Enqueue(new { packet, position, previous_end = expectedPosition,
                    gap_frames = expectedPosition >= 0 ? position - expectedPosition : 0 });
                if (expectedPosition >= 0 && position > expectedPosition) Interlocked.Add(ref missingDeviceFrames, position - expectedPosition);
                expectedPosition = position + bytes.Length / loopback.WaveFormat.BlockAlign;
                if (discontinuity)
                {
                    Interlocked.Increment(ref discontinuities);
                    if (Interlocked.Read(ref loopbackSamples) != 0) Interlocked.Increment(ref discontinuitiesAfterFirstPacket);
                    if ((now - firstPacketTicks) / (double)Stopwatch.Frequency >= .1) Interlocked.Increment(ref discontinuitiesAfterWarmup);
                }
                var samples = AudioFormatConverter.Decode(bytes.ToArray(), bytes.Length, loopback.WaveFormat);
                foreach (var sample in samples) loopbackPeak = Math.Max(loopbackPeak, Math.Abs(sample));
                Interlocked.Add(ref loopbackSamples, samples.Length);
            };
            loopback.RecordingStopped += (_, args) => { captureError = args.Exception; stopped.TrySetResult(); };
            using var player = AudioHardwareBackend.Default.CreatePlayback(config);
            var mixer = new MultitrackWaveProvider(project, liveOverlay: preview);
            using var meter = new MeteringWaveProvider(mixer);
            preview.StartAudioRecording(take);
            var view = control.Invoke(() =>
            {
                var sequence = new SequencerView(); sequence.SetProject(project);
                sequence.Measure(new Size(1100, 420)); sequence.Arrange(new Rect(0, 0, 1100, 420)); sequence.UpdateLayout();
                sequence.BeginRecordingPreview(track.Id, 0, take);
                return sequence;
            });
            player.Init(meter);
            var status = player.Status;
            var lowLatencyActive = (player as WasapiPlayback)?.LowLatencyActive;
            var lowLatencyReason = (player as WasapiPlayback)?.LowLatencyUnavailableReason;
            var uiTicks = 0;
            async Task LiveDelay(int milliseconds)
            {
                var clock = Stopwatch.StartNew();
                while (clock.ElapsedMilliseconds < milliseconds)
                {
                    control.Invoke(() =>
                    {
                        var frame = mixer.AudibleFrame((int)(44100 * player.AverageLatency.TotalSeconds));
                        view.UpdateRecordingPreview(frame); view.PositionSeconds = frame / 44100d; view.UpdateLayout();
                        uiTicks++;
                    });
                    await Task.Delay(16);
                }
            }
            loopback.StartRecording(); player.Play();
            try
            {
                await LiveDelay(150);
                preview.SendMidi(new NoteOnEvent(0, 1, 60, 75, 0));
                await LiveDelay(150);
                preview.SendMidi(new NoteOnEvent(0, 1, 64, 75, 0));
                await LiveDelay(150);
                preview.SendMidi(new NoteOnEvent(0, 1, 67, 75, 0));
                await LiveDelay(250);
                foreach (var pitch in new[] { 60, 64, 67 }) preview.SendMidi(new NoteEvent(0, 1, MidiCommandCode.NoteOff, pitch, 0));
                for (var index = 0; index < 32; index++)
                {
                    var pitch = 60 + index % 12;
                    preview.SendMidi(new NoteOnEvent(0, 1, pitch, 80, 0));
                    await LiveDelay(25);
                    preview.SendMidi(new NoteEvent(0, 1, MidiCommandCode.NoteOff, pitch, 0));
                }
                await LiveDelay(250);
                var min = new float[64]; var max = new float[64];
                take.ReadPeaks(0, take.FrameCount, min, max);
                Assert.True(preview.IsRecordingMidi); Assert.True(max.Max() > .001f);
                control.Invoke(() =>
                {
                    Assert.True(view.RecordingPreviewFrames > 44100);
                    var image = new RenderTargetBitmap(1100, 420, 96, 96, PixelFormats.Pbgra32); image.Render(view);
                    var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
                    using var file = File.Create(Path.Combine(root, "DX7-Live-Wellenform-headless.png")); encoder.Save(file);
                });
            }
            finally { player.Stop(); player.Dispose(); loopback.StopRecording(); await stopped.Task.WaitAsync(TimeSpan.FromSeconds(3)); }
            preview.DetachAudioRecording();
            var notes = preview.StopMidiRecording();
            using var recorded = await take.CompleteAsync("DX7 V – tatsächlich gespieltes Liveaudio.wav");
            Assert.NotNull(recorded); Assert.Equal(35, notes.Count);
            Assert.Null(preview.LastError); Assert.Null(take.Error); Assert.False(take.Overflowed);
            Assert.Null(captureError); Assert.True(loopbackSamples > 44100); Assert.True(loopbackPeak > .0001);
            Assert.Null(player.SourceError); Assert.Equal(0, player.ReadAheadUnderruns);
            var state = control.Invoke(plugin.SaveState);
            using var workspace = new ProjectWorkspace(); workspace.SetProject(project);
            workspace.ExecuteProject(new("record_instrument_take", TargetId: track.Id,
                Payload: new ProjectWorkspace.InstrumentTakePayload(recorded, 0, JsonSerializer.Serialize(notes), state)));
            var projectPath = @"C:\Users\fred\Desktop\WaveBench Pro v0.4 Test\Projekte\Live-VSTi-Abnahme-20261209.wbproj";
            if (File.Exists(projectPath)) projectPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "Live-VSTi-Abnahme-20261209-" + Guid.NewGuid().ToString("N")[..8] + ".wbproj");
            await workspace.SaveAsync(projectPath, ProjectSaveMode.Portable, CancellationToken.None);
            var loaded = await ProjectStorage.LoadReferenceAsync(projectPath, CancellationToken.None);
            try
            {
                Assert.Equal(recorded.Samples, loaded.Project.Tracks[1].Clips[0].Source.Samples);
                Assert.Equal(track.InstrumentCustomNotes, loaded.Project.Tracks[1].InstrumentCustomNotes);
                Assert.Equal(state, loaded.Project.Tracks[1].InstrumentState);
                Assert.Single(loaded.Project.Tracks[0].Clips);
            }
            finally { foreach (var document in loaded.Documents) document.Dispose(); }
            var timings = timed.Milliseconds();
            var evidence = new { instrument = descriptor.Name, output = config, device = status,
                low_latency_active = lowLatencyActive, low_latency_reason = lowLatencyReason, live_waveform_ui_updates = uiTicks,
                notes = notes.Count, frames = take.FrameCount, audio_peak = recorded.Samples.Max(sample => Math.Abs(sample)),
                loopback_samples = loopbackSamples, loopback_peak = loopbackPeak, capture_discontinuities = discontinuities,
                capture_discontinuities_after_first_packet = discontinuitiesAfterFirstPacket, capture_events = captureEvents.ToArray(), read_ahead_underruns = player.ReadAheadUnderruns,
                capture_discontinuities_after_warmup = discontinuitiesAfterWarmup, positive_device_position_delta_sum = missingDeviceFrames,
                render_p99_ms = timings[(int)((timings.Length - 1) * .99)], render_max_ms = timings[^1],
                read_samples = timings.Length, project = projectPath, waveform_available_before_stop = true };
            await File.WriteAllTextAsync(Path.Combine(root, "native-shared-probe.json"), JsonSerializer.Serialize(evidence, new JsonSerializerOptions { WriteIndented = true }));
            // Loopback can flag startup silence/first render and device clocks need not start at zero.
            // Device-position deltas remain diagnostics: this WDM driver jumps counters without data-loss flags.
            // Require no capture discontinuities after the initial 100 ms, before the first note is played.
            Assert.Equal(0, discontinuitiesAfterWarmup);
        }
        finally { control.Invoke(plugin.Dispose); }
    }
}
