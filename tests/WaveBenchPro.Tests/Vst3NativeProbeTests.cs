using System.IO;
using System.Text.Json;
using NAudio.Midi;
using NAudio.Vst3;
using WaveBenchPro;
using Xunit;

namespace WaveBenchProTests;

public sealed class Vst3NativeProbeTests
{
    [Fact]
    [Trait("Category", "Hardware")]
    public void OptInNativeStateAndLiveMidiWithoutDeviceOrWindow()
    {
        var output = Environment.GetEnvironmentVariable("WAVEBENCH_VST3_PROBE");
        Assert.False(string.IsNullOrEmpty(output), "Set WAVEBENCH_VST3_PROBE (Category=Hardware opt-in probe) to run this test.");
        using var control = new AudioControlThread();
        control.Invoke(() =>
        {
            var name = Environment.GetEnvironmentVariable("WAVEBENCH_VST3_INSTRUMENT");
            Assert.False(string.IsNullOrWhiteSpace(name), "Für die native Prüfung ein installiertes Instrument angeben.");
            var descriptor = Vst3InstrumentCatalog.LoadCache().First(d => d.DisplayName.Equals(name, StringComparison.OrdinalIgnoreCase));
            using var session = Vst3MultiOutRenderer.OpenSession(descriptor.Path, descriptor.ClassInfo.ClassId);
            var preset = Environment.GetEnvironmentVariable("WAVEBENCH_VST3_PRESET");
            if (!string.IsNullOrEmpty(preset))
            {
                var contents = Vst3Preset.Read(preset);
                Assert.Equal(descriptor.ClassInfo.ClassId.Replace("-", "").ToLowerInvariant(), contents.ClassId.Replace("-", "").ToLowerInvariant());
                session.LoadState(Vst3MultiOutRenderer.EncodeState(contents.ComponentState, contents.ControllerState ?? Array.Empty<byte>()));
            }
            var state = session.SaveState();
            var decoded = Vst3MultiOutRenderer.DecodeState(state);
            Assert.NotEmpty(decoded.Component);
            session.LoadState(state);
            float peak = 0;
            using (var live = session.CreateLiveInstrument(44100, 120) as IDisposable)
            {
                var instrument = (NAudio.Midi.IMidiInstrument)live!;
                var buffer = new float[256];
                instrument.ProcessMidiEvent(new NoteOnEvent(0, 1, 60, 100, 0));
                for (int i = 0; i < 128; i++)
                {
                    instrument.Read(buffer);
                    Assert.All(buffer, sample => Assert.True(float.IsFinite(sample)));
                    peak = Math.Max(peak, buffer.Max(Math.Abs));
                }
                instrument.ProcessMidiEvent(new NoteEvent(0, 1, MidiCommandCode.NoteOff, 60, 0));
                for (int i = 0; i < 32; i++) instrument.Read(buffer);
                instrument.AllSoundOff(); instrument.Read(buffer);
            }
            // A second instance must be able to restore the saved sound, like the live track.
            using var reopened = Vst3MultiOutRenderer.OpenSession(descriptor.Path, descriptor.ClassInfo.ClassId);
            reopened.LoadState(state);
            Assert.NotEmpty(Vst3MultiOutRenderer.DecodeState(reopened.SaveState()).Component);
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "vst3-native.json"), JsonSerializer.Serialize(new
            { instrument = descriptor.DisplayName, outputs = session.OutBusCount, midi_inputs = session.EventInBusCount,
                component_bytes = decoded.Component.Length, controller_bytes = decoded.Controller.Length,
                preset_provided = !string.IsNullOrEmpty(preset), peak, audio_device_opened = false, window_opened = false }));
            if (!string.IsNullOrEmpty(preset)) Assert.True(peak > 1e-6f, "Geladenes Instrument-Preset bleibt auf MIDI stumm.");
        });
    }
}
