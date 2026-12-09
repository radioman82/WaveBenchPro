using System.IO;
using System.Text.Json;
using System.Security.Cryptography;
using NAudio.Midi;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class InstrumentPresetNativeProbeTests
{
    [Fact]
    public void OptInRealHalionSoundSurvivesFavouriteAndNativeInstanceRoundtrip()
    {
        var root = Environment.GetEnvironmentVariable("WAVEBENCH_HALION_FAVORITES_PROBE");
        var project = Environment.GetEnvironmentVariable("WAVEBENCH_HALION_PROJECT");
        if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(project)) return;
        using var manifest = JsonDocument.Parse(File.ReadAllText(project));
        var track = manifest.RootElement.GetProperty("tracks").EnumerateArray().First(t =>
            t.TryGetProperty("instrument", out var instrument) && instrument.ValueKind == JsonValueKind.Object &&
            instrument.GetProperty("name").GetString()!.Contains("HALion", StringComparison.OrdinalIgnoreCase));
        var state = Convert.FromBase64String(track.GetProperty("instrumentStateBase64").GetString()!);
        var descriptor = Vst3InstrumentCatalog.LoadCache().First(d => d.Name.Contains("HALion", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(InstrumentPresetLibrary.NormalizeClassId(descriptor.ClassInfo.ClassId),
            InstrumentPresetLibrary.NormalizeClassId(track.GetProperty("instrument").GetProperty("classId").GetString()!));
        // An explicitly supplied library root can seed the operator's personal list.
        // Without it the probe uses only its private scratch directory.
        var libraryRoot = Environment.GetEnvironmentVariable("WAVEBENCH_PRESET_LIBRARY_ROOT")
            ?? Path.Combine(root, "scratch-" + Guid.NewGuid().ToString("N"));
        var library = new InstrumentPresetLibrary(descriptor.ClassInfo.ClassId, libraryRoot);
        var hash = Convert.ToHexString(SHA256.HashData(state));
        var entry = library.List().FirstOrDefault(e => e.Sha256 == hash)
            ?? library.Save("HALion – gespeicherter Testklang", state);
        var recovered = library.Load(entry.Id);
        Assert.Equal(state, recovered);
        using var ui = new AudioControlThread();
        float Measure(byte[] snapshot)
        {
            var session = ui.Invoke(() => Vst3MultiOutRenderer.OpenSession(descriptor.Path, descriptor.ClassInfo.ClassId));
            IMidiInstrument? live = null;
            try
            {
                ui.Invoke(() => session.LoadState(snapshot));
                Thread.Sleep(500); // Keep the control dispatcher free while sample loading completes.
                live = ui.Invoke(() => session.CreateLiveInstrument(44100, 120));
                var buffer = new float[256]; float peak = 0;
                for (int i = 0; i < 10; i++) { ui.Invoke(() => live.Read(buffer)); Thread.Sleep(10); }
                ui.Invoke(() => live.ProcessMidiEvent(new NoteOnEvent(0, 1, 60, 100, 0)));
                for (int i = 0; i < 128; i++)
                {
                    ui.Invoke(() => live.Read(buffer));
                    Assert.All(buffer, x => Assert.True(float.IsFinite(x)));
                    peak = Math.Max(peak, buffer.Max(Math.Abs));
                    if (i % 16 == 0) Thread.Sleep(10);
                }
                ui.Invoke(() => live.ProcessMidiEvent(new NoteEvent(0, 1, MidiCommandCode.NoteOff, 60, 0)));
                ui.Invoke(() => live.Read(buffer));
                return peak;
            }
            finally { ui.Invoke(() => { (live as IDisposable)?.Dispose(); session.Dispose(); }); }
        }
        var before = Measure(state); var after = Measure(recovered);
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "halion-favorites-native.json"), JsonSerializer.Serialize(new
        { before_peak = before, after_peak = after, state_bytes = state.Length, entry_id = entry.Id,
            entry_name = entry.Name, audio_device_opened = false, window_opened = false }));
        Assert.True(before > 1e-6f, "Der geladene Projektklang bleibt auf MIDI stumm.");
        Assert.True(after > 1e-6f, "Der aus der Klangliste geladene Sound bleibt auf MIDI stumm.");
    }
}
