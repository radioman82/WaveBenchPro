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
}
