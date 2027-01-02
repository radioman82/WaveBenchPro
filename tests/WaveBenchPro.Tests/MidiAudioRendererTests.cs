using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using WaveBenchPro;
using Xunit;

namespace WaveBenchProTests;

public sealed class MidiAudioRendererTests
{
    [Fact]
    public void AudioDocumentLoad_RendersMidiFileToNormalizedStereoAudio()
    {
        var path = Path.Combine(Path.GetTempPath(), $"wavebench_midi_{Guid.NewGuid():N}.mid");
        try
        {
            var notes = new List<MidiNoteEvent>
            {
                new(60, 0.9f, 0.0, 0.5),
                new(64, 0.8f, 0.5, 0.5),
                new(67, 0.85f, 1.0, 0.5),
                new(72, 0.9f, 1.5, 0.5),
            };
            MidiFileCodec.Write(path, notes, bpm: 120.0);

            using var doc = AudioDocument.Load(path);

            doc.Channels.Should().Be(2);
            doc.SampleRate.Should().Be(MidiAudioRenderer.DefaultSampleRate);
            doc.DisplayName.Should().Be(Path.GetFileName(path));
            doc.Duration.TotalSeconds.Should().BeInRange(2.3, 2.7);
            doc.FrameCount.Should().BeGreaterThan(44100 * 2);

            float peak = doc.Samples.Max(MathF.Abs);
            peak.Should().BeInRange(0.85f, 0.92f);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void AudioDocumentLoad_SupportsMidiExtensionAndPercussionAndTempoChange()
    {
        var path = Path.Combine(Path.GetTempPath(), $"wavebench_midi_ext_{Guid.NewGuid():N}.MIDI");
        try
        {
            // Minimal Format 1 MIDI: Track 0 tempo (120 BPM -> 60 BPM at tick 480), Track 1 melody + Ch9 kick
            byte[] track0 =
            [
                0x00, 0xFF, 0x51, 0x03, 0x07, 0xA1, 0x20, // tick 0: 500,000 us (120 BPM)
                0x83, 0x60, 0xFF, 0x51, 0x03, 0x0F, 0x42, 0x40, // tick 480: 1,000,000 us (60 BPM)
                0x00, 0xFF, 0x2F, 0x00
            ];
            byte[] track1 =
            [
                0x00, 0xC0, 0x04, // Program 4 on Ch 0
                0x00, 0x90, 0x3C, 0x64, // Note On C4 at tick 0
                0x00, 0x99, 0x24, 0x70, // Kick on Ch 9 at tick 0
                0x83, 0x60, 0x80, 0x3C, 0x00, // Note Off C4 at tick 480 (0.5s)
                0x00, 0x89, 0x24, 0x00,
                0x00, 0x90, 0x40, 0x64, // Note On E4 at tick 480 (0.5s)
                0x83, 0x60, 0x80, 0x40, 0x00, // Note Off E4 at tick 960 (0.5s + 1.0s = 1.5s)
                0x00, 0xFF, 0x2F, 0x00
            ];

            using (var ms = new MemoryStream())
            {
                ms.Write("MThd"u8);
                ms.Write([0x00, 0x00, 0x00, 0x06, 0x00, 0x01, 0x00, 0x02, 0x01, 0xE0]); // Format 1, 2 tracks, 480 ppqn
                ms.Write("MTrk"u8);
                ms.Write([0x00, 0x00, 0x00, (byte)track0.Length]);
                ms.Write(track0);
                ms.Write("MTrk"u8);
                ms.Write([0x00, 0x00, 0x00, (byte)track1.Length]);
                ms.Write(track1);
                File.WriteAllBytes(path, ms.ToArray());
            }

            using var doc = AudioDocument.Load(path);

            // 0.5s (120 BPM) + 1.0s (60 BPM) + 0.5s tail = ~2.0s
            doc.Duration.TotalSeconds.Should().BeInRange(1.9, 2.2);
            doc.Samples.Max(MathF.Abs).Should().BeGreaterThan(0.8f);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void RenderBytes_ThrowsOnInvalidHeaderOrEmptyMidi()
    {
        Action invalidHeader = () => MidiAudioRenderer.RenderBytes([1, 2, 3, 4], out _, out _);
        invalidHeader.Should().Throw<InvalidDataException>();

        byte[] emptyMidi =
        [
            (byte)'M', (byte)'T', (byte)'h', (byte)'d',
            0x00, 0x00, 0x00, 0x06, 0x00, 0x00, 0x00, 0x01, 0x01, 0xE0,
            (byte)'M', (byte)'T', (byte)'r', (byte)'k',
            0x00, 0x00, 0x00, 0x04,
            0x00, 0xFF, 0x2F, 0x00
        ];
        Action empty = () => MidiAudioRenderer.RenderBytes(emptyMidi, out _, out _);
        empty.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void IsMidiFile_RecognizesMidAndMidiCaseInsensitively()
    {
        MidiAudioRenderer.IsMidiFile("song.mid").Should().BeTrue();
        MidiAudioRenderer.IsMidiFile("SONG.MIDI").Should().BeTrue();
        MidiAudioRenderer.IsMidiFile("song.wav").Should().BeFalse();
        MidiAudioRenderer.IsMidiFile(null).Should().BeFalse();
    }

    [Fact]
    public void RenderTracks_SplitsMultiTrackMidiAndSupportsProjectImportAndInstrumentSwap()
    {
        // Format 1 MIDI with Track 0 (tempo 128 BPM), Track 1 ("Melodie", Ch 0), Track 2 ("Akkorde", Ch 1)
        byte[] track0 =
        [
            0x00, 0xFF, 0x51, 0x03, 0x07, 0x27, 0x0E, // 468,750 us = 128 BPM
            0x00, 0xFF, 0x2F, 0x00
        ];
        byte[] track1 =
        [
            0x00, 0xFF, 0x03, 0x07, (byte)'M', (byte)'e', (byte)'l', (byte)'o', (byte)'d', (byte)'i', (byte)'e',
            0x00, 0x90, 0x48, 0x64,
            0x83, 0x60, 0x80, 0x48, 0x00,
            0x00, 0xFF, 0x2F, 0x00
        ];
        byte[] track2 =
        [
            0x00, 0xFF, 0x03, 0x07, (byte)'A', (byte)'k', (byte)'k', (byte)'o', (byte)'r', (byte)'d', (byte)'e',
            0x00, 0x91, 0x3C, 0x50,
            0x00, 0x91, 0x40, 0x50,
            0x83, 0x60, 0x81, 0x3C, 0x00,
            0x00, 0x81, 0x40, 0x00,
            0x00, 0xFF, 0x2F, 0x00
        ];

        byte[] midiBytes;
        using (var ms = new MemoryStream())
        {
            ms.Write("MThd"u8);
            ms.Write([0x00, 0x00, 0x00, 0x06, 0x00, 0x01, 0x00, 0x03, 0x01, 0xE0]);
            foreach (var trk in new[] { track0, track1, track2 })
            {
                ms.Write("MTrk"u8);
                ms.Write([0x00, 0x00, 0x00, (byte)trk.Length]);
                ms.Write(trk);
            }
            midiBytes = ms.ToArray();
        }

        var tracks = MidiAudioRenderer.RenderTracksBytes(midiBytes, "TestSong");
        tracks.Should().HaveCount(2);
        tracks[0].Name.Should().Be("Melodie");
        tracks[0].Notes.Should().HaveCount(1);
        tracks[0].Bpm.Should().BeApproximately(128.0, 0.05);
        tracks[1].Name.Should().Be("Akkorde");
        tracks[1].Notes.Should().HaveCount(2);

        // Verify CustomNotesJson round-trips cleanly through Vst3OfflineRenderer.ParseCustomNotes
        var parsedNotes = Vst3OfflineRenderer.ParseCustomNotes(tracks[1].CustomNotesJson, tracks[1].Bpm, out _);
        parsedNotes.Should().HaveCount(2);

        // Import into ProjectWorkspace as dedicated MIDI tracks
        var workspace = new ProjectWorkspace();
        var payloads = tracks.Select(t => new ProjectWorkspace.ImportedMidiTrackPayload(
            t.Name,
            AudioDocument.FromSamples(t.Samples, t.Channels, t.SampleRate, $"{t.Name}.wav"),
            t.CustomNotesJson,
            t.Bpm)).ToList();

        workspace.ExecuteProject(new("import_midi", Payload: new ProjectWorkspace.ImportMidiPayload(payloads, null, 0, tracks[0].Bpm)));

        workspace.Project.Bpm.Should().BeApproximately(128.0, 0.05);
        workspace.Project.Tracks.Should().HaveCount(2);
        var melodyTrack = workspace.Project.Tracks[0];
        melodyTrack.Name.Should().Be("Melodie");
        melodyTrack.HasMidiNotes.Should().BeTrue();
        melodyTrack.SupportsInstrumentSelection.Should().BeTrue();
        melodyTrack.IsInstrumentTrack.Should().BeFalse();
        melodyTrack.InstrumentPattern.Should().Be(InstrumentPattern.CustomNotes);

        // Assign a VST3 instrument to the MIDI track with new rendered audio
        var fakeClassInfo = new NAudio.Vst3.Vst3ClassInfo("00000000-0000-0000-0000-000000000001", "TestSynth", "Audio Module Class", "Instrument|Synth", "TestVendor", "1.0", "VST 3.7");
        var fakeVst = new Vst3InstrumentDescriptor("TestSynth", "TestVendor", "C:\\fake\\TestSynth.vst3", fakeClassInfo, "Instrument|Synth");
        using var vstAudio = AudioDocument.FromSamples(new float[] { 0.2f, 0.2f, 0.4f, 0.4f }, 2, 44100, "Melodie (TestSynth).wav");

        workspace.ExecuteProject(new("replace_instrument", TargetId: melodyTrack.Id,
            Payload: new ProjectWorkspace.AssignInstrumentPayload(fakeVst, vstAudio)));

        melodyTrack.IsInstrumentTrack.Should().BeTrue();
        melodyTrack.Instrument.Should().Be(fakeVst);
        melodyTrack.HasMidiNotes.Should().BeTrue();
        melodyTrack.Clips.Should().ContainSingle();
        melodyTrack.Clips[0].Source.Should().BeSameAs(vstAudio);

        // Undo cleanly restores built-in MIDI track state
        workspace.Undo();
        workspace.Project.Tracks[0].IsInstrumentTrack.Should().BeFalse();
        workspace.Project.Tracks[0].HasMidiNotes.Should().BeTrue();
    }
}
