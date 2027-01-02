using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using NAudio.Vst3;
using WaveBench.Mcp;
using WaveBenchPro;
using Xunit;

namespace WaveBenchProTests;

public sealed class AbcExpanderTests
{
    private const string SampleSchlagerAbc = """
X:1
T:Tausend Lichter dieser Nacht
M:4/4
L:1/8
Q:1/4=128
K:C

%SECTION:INTRO
"Am" e2 c2 A c e d- | "F" d c A2 z2 c d | "C" e2 g2 g e d c- | "G" c d B2 z4 |

%SECTION:VERSE1
"Am" z2 E A c B A G- | "F" G F F2 z2 E F | "C" G2 E G c B A G- | "G" G D D2 z4 |

%SECTION:PRECHORUS1
"F" z2 A c c A c d- | "G" d B G2 z2 B c | "Dm" d2 A d d c A d- | "G7" d2 z2 z2 c d |

%SECTION:CHORUS1
"C" e2 g2 g e d c- | "G" c d d2 z2 d e | "Am" e2 c2 c e g f- | "F" f e c2 z4 |

%SECTION:POSTCHORUS1
"Am" e c z c e g e f- | "F" f c z c f e d e- | "C" e g z g e d c d- | "G" d B G2 z4 |

%SECTION:VERSE2
"Am" z2 E A c c B G- | "F" G F F2 z2 E F | "C" G2 E G c B A G- | "G" G D D2 z4 |

%SECTION:PRECHORUS2
"F" z2 A c c A c d- | "G" d B G2 z2 B c | "Dm" d2 A d d c A d- | "G7" d B G2 z2 c d |

%SECTION:CHORUS2
"C" e2 g2 g e d c- | "G" c d d2 z2 d e | "Am" e2 c2 c e g f- | "F" f e c2 z4 |

%SECTION:BRIDGE
"Am" z2 c2 B2 A2 | "F" A4 z2 G F | "C" G4 z2 E G | "G" G4 z4 |
"F" z2 A2 c2 d2 | "G" d4 z2 d e | "A" e2 e2 A2 e2 | "A7" g2 e2 z2 d e |

%SECTION:CHORUS_MOD
[K:D] "D" f2 a2 a f e d- | "A" d e e2 z2 e f | "Bm" f2 d2 d f a g- | "G" g f d2 z4 |

%SECTION:OUTRO
"Bm" f d z d f a f g- | "G" g d z d g f e f- | "A" a e z e a g f e | "D" d4 z4 |
""";

    [Fact]
    public void AbcSongParser_ParsesPitchesAccidentalsKeyModulationChordsTiesAndSections()
    {
        const string abc = """
X:1
T:ParserTest
M:4/4
L:1/8
Q:1/4=130
K:C
%SECTION:VERSE1
"C/E" C,2 C2 c2 c'2 | "Gsus4" ^F F =F _B3/2 B/2 z2 |
%SECTION:UNKNOWN_TAG
"Am7" G6 G2- | [K:D] "D" G2 F2 c2 d2 |
""";

        var song = AbcSongParser.Parse(abc);
        song.Title.Should().Be("ParserTest");
        song.Bpm.Should().Be(130.0);
        song.Bars.Should().HaveCount(4);

        // Bar 0: C, (48), C (60), c (72), c' (84) + slash chord C/E (root=0, bass=4)
        song.Bars[0].Section.Should().Be(AbcSectionKind.Verse1);
        song.Bars[0].Notes.Select(n => n.MidiPitch).Should().Equal(48, 60, 72, 84);
        song.Bars[0].Chords[0].Chord.RootPitchClass.Should().Be(0);
        song.Bars[0].Chords[0].Chord.BassPitchClass.Should().Be(4);

        // Bar 1: ^F (66), F (bar accidental persists -> 66), =F (65), _B (70, 3/2 eighth = 360 ticks), B (bar accidental -> 70, 1/2 eighth = 120 ticks)
        song.Bars[1].Notes.Select(n => n.MidiPitch).Should().Equal(66, 66, 65, 70, 70);
        song.Bars[1].Notes[3].DurationTicks.Should().Be(360);
        song.Bars[1].Notes[4].DurationTicks.Should().Be(120);
        song.Bars[1].Chords[0].Chord.Intervals.Should().Equal(0, 5, 7);

        // Bar 2: unknown section falls back to Chorus; tie across barline G2- | G2 merges into 4 eighths (960 ticks)
        song.Bars[2].Section.Should().Be(AbcSectionKind.Chorus);
        var tiedNote = song.MergedMelodyNotes.Single(n => n.StartTick == song.Bars[2].StartTick + 6 * 240);
        tiedNote.MidiPitch.Should().Be(67);
        tiedNote.DurationTicks.Should().Be(4 * 240);

        // Bar 3: [K:D] makes F -> F#4 (66) and c -> C#5 (73)
        song.Bars[3].Notes.Select(n => n.MidiPitch).Should().Equal(67, 66, 73, 74);
    }

    [Fact]
    public void AbcSongParser_ToleratesShortBarsWithoutBreakingBarGrid()
    {
        const string abc = """
X:1
T:ShortBar
M:4/4
L:1/8
Q:1/4=120
K:C
"C" C2 E2 | "G" G4 z4 |
""";
        var song = AbcSongParser.Parse(abc);
        song.Bars.Should().HaveCount(2);
        song.Bars[0].StartTick.Should().Be(0);
        song.Bars[1].StartTick.Should().Be(1920);
    }

    [Theory]
    [InlineData(ArrangementExpander.StyleSchlagerUptempo)]
    [InlineData(ArrangementExpander.StyleEurodance90s)]
    public void ArrangementExpander_EnforcesMonophonyAndSectionDramaturgy(string style)
    {
        var song = AbcSongParser.Parse(SampleSchlagerAbc);
        var arr = ArrangementExpander.Expand(song, style);

        arr.Tracks.Select(t => t.Name).Should().Equal("Drums", "Bass", "Chords", "Pad", "Lead");
        arr.Tracks.Select(t => t.Channel).Should().Equal(9, 0, 1, 2, 3);
        arr.Bpm.Should().Be(128.0);

        // Strict monophony on Bass and Lead: zero overlapping notes!
        foreach (var monoName in new[] { "Bass", "Lead" })
        {
            var notes = arr.Tracks.Single(t => t.Name == monoName).Notes.OrderBy(n => n.StartTick).ToList();
            notes.Should().NotBeEmpty();
            for (int i = 0; i + 1 < notes.Count; i++)
            {
                (notes[i].StartTick + notes[i].DurationTicks).Should().BeLessThanOrEqualTo(
                    notes[i + 1].StartTick,
                    $"{monoName} must be strictly monophonic (overlap at index {i})");
            }
        }

        // VERSE1: NO Pad notes
        var verse1Bars = song.Bars.Where(b => b.Section == AbcSectionKind.Verse1).ToList();
        long v1Start = verse1Bars.First().StartTick;
        long v1End = verse1Bars.Last().StartTick + verse1Bars.Last().LengthTicks;
        var padTrack = arr.Tracks.Single(t => t.Name == "Pad");
        padTrack.Notes.Where(n => n.StartTick >= v1Start && n.StartTick < v1End).Should().BeEmpty();

        // BRIDGE first 6 bars: NO Drums
        var bridgeBars = song.Bars.Where(b => b.Section == AbcSectionKind.Bridge).ToList();
        long brQuietStart = bridgeBars[0].StartTick;
        long brQuietEnd = bridgeBars[5].StartTick + bridgeBars[5].LengthTicks;
        var drumsTrack = arr.Tracks.Single(t => t.Name == "Drums");
        drumsTrack.Notes.Where(n => n.StartTick >= brQuietStart && n.StartTick < brQuietEnd).Should().BeEmpty();
        // BRIDGE last 2 bars: Snare-roll crescendo present
        long brBuildStart = bridgeBars[6].StartTick;
        long brBuildEnd = bridgeBars[7].StartTick + bridgeBars[7].LengthTicks;
        drumsTrack.Notes.Where(n => n.StartTick >= brBuildStart && n.StartTick < brBuildEnd && n.Pitch == 38).Count().Should().BeGreaterThanOrEqualTo(12);

        // CHORUS_MOD Lead is +2 semitones above CHORUS1 Lead
        var ch1Start = song.Bars.First(b => b.Section == AbcSectionKind.Chorus1).StartTick;
        var chModStart = song.Bars.First(b => b.Section == AbcSectionKind.ChorusMod).StartTick;
        var leadTrack = arr.Tracks.Single(t => t.Name == "Lead");
        var ch1First = leadTrack.Notes.First(n => n.StartTick >= ch1Start);
        var chModFirst = leadTrack.Notes.First(n => n.StartTick >= chModStart);
        chModFirst.Pitch.Should().Be(ch1First.Pitch + 2);
    }

    [Fact]
    public async Task EndToEnd_AbcToMidiToTemplateImporterAndMcpPipeline()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"wb_abc_e2e_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var abcPath = Path.Combine(tempDir, "song.abc");
        var midiPath = Path.Combine(tempDir, "expanded.mid");
        var templatePath = Path.Combine(tempDir, "Template5.wbproj");
        var outProjPath = Path.Combine(tempDir, "FinalSong.wbproj");

        try
        {
            await File.WriteAllTextAsync(abcPath, SampleSchlagerAbc);

            // Build 5-track template project (Drums, Bass, Chords, Pad, Lead) with VSTi descriptors & effects
            var template = MultitrackProject.Restore(44100, 100.0, "Template5");
            string[] names = ["Drums", "Bass", "Chords", "Pad", "Lead"];
            for (int i = 0; i < names.Length; i++)
            {
                var trk = template.AddEmptyTrack();
                trk.Name = names[i];
                trk.Gain = 0.85 + i * 0.05;
                trk.Instrument = new Vst3InstrumentDescriptor(
                    $"{names[i]}Synth", "TestVendor", $@"C:\fake\{names[i]}.vst3",
                    new Vst3ClassInfo($"00000000-0000-0000-0000-{(i + 1).ToString().PadLeft(12, '0')}", $"{names[i]}Synth", "Audio Module Class", "Instrument|Synth", "TestVendor", "1.0", "VST 3.7"),
                    "Instrument|Synth");
                trk.InstrumentState = [(byte)(i + 1), (byte)(i + 10)];
                trk.SetEffects([new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.Compressor, new EffectSettings(), true)]);
            }
            await ProjectStorage.SaveAsync(templatePath, template, ProjectSaveMode.Reference, CancellationToken.None);

            // 1. Expand via MCP expand_abc_to_midi
            using var server = new McpServer();
            var expandResp = await server.HandleRequest(new JsonRpcRequest
            {
                Id = 1,
                Method = "tools/call",
                Params = JsonSerializer.SerializeToElement(new
                {
                    name = "expand_abc_to_midi",
                    arguments = new { abc_path = abcPath, output_midi_path = midiPath, style = "schlager_uptempo" }
                })
            });
            JsonSerializer.Serialize(expandResp.Result).Should().NotContain("\"isError\":true");
            File.Exists(midiPath).Should().BeTrue();

            // 2. Apply generated 5-track MIDI to 5-track template via MCP apply_midi_to_template
            var applyResp = await server.HandleRequest(new JsonRpcRequest
            {
                Id = 2,
                Method = "tools/call",
                Params = JsonSerializer.SerializeToElement(new
                {
                    name = "apply_midi_to_template",
                    arguments = new
                    {
                        template_project_path = templatePath,
                        midi_path = midiPath,
                        output_project_path = outProjPath
                    }
                })
            });
            JsonSerializer.Serialize(applyResp.Result).Should().NotContain("\"isError\":true");
            File.Exists(outProjPath).Should().BeTrue();

            // 3. Reload output project and verify all 5 tracks, BPM=128, preserved VSTis/presets/effects
            var reloaded = await ProjectStorage.LoadReferenceAsync(outProjPath, CancellationToken.None);
            try
            {
                reloaded.Project.Bpm.Should().BeApproximately(128.0, 0.05);
                reloaded.Project.Tracks.Should().HaveCount(5);
                foreach (var trk in reloaded.Project.Tracks)
                {
                    trk.HasMidiNotes.Should().BeTrue($"Track '{trk.Name}' should have imported MIDI notes");
                    trk.Clips.Should().ContainSingle();
                    trk.Clips[0].StartFrame.Should().Be(0);
                    trk.Effects.Should().ContainSingle(e => e.Kind == NativeEffectKind.Compressor && e.Enabled);
                    trk.InstrumentState.Should().NotBeNullOrEmpty();
                }
            }
            finally
            {
                foreach (var d in reloaded.Documents) d.Dispose();
            }
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }
}
