using System.Collections.Generic;
using Xunit;

namespace WaveBenchPro.Tests;

public class MidiTrackAnalyzerTests
{
    [Fact]
    public void EarlyNoteQuantization_MovesBeat396ToBar2Beat1()
    {
        var notes = new List<MidiBeatNote>
        {
            new(60, 3.96, 1.0)
        };

        var result = MidiTrackAnalyzer.Analyze("Lead", 124.0, notes, quantizeBeats: 0.25);

        Assert.Equal(1, result.TotalBars);
        var bar = Assert.Single(result.Bars);
        Assert.Equal(2, bar.Bar);
        var note = Assert.Single(bar.Notes);
        Assert.Equal(1.0, note.Beat);
        Assert.Equal("C4", note.Note);
    }

    [Fact]
    public void ChordRecognition_A4C5E5_ReturnsAmAsTopCandidate()
    {
        var notes = new List<MidiBeatNote>
        {
            new(69, 0.0, 1.0), // A4
            new(72, 1.0, 1.0), // C5
            new(76, 2.0, 1.0)  // E5
        };

        var result = MidiTrackAnalyzer.Analyze("Hook", 124.0, notes);

        var bar = Assert.Single(result.Bars);
        Assert.NotEmpty(bar.ChordCandidates);
        Assert.Equal("Am", bar.ChordCandidates[0].Chord);
        Assert.True(bar.ChordCandidates[0].Score >= 0.9);
    }

    [Fact]
    public void LyricistMetadata_ComputesSyllablesStressAndEndsWithPause()
    {
        var notesWithPause = new List<MidiBeatNote>
        {
            new(76, 0.0, 0.5), // beat 1.0 -> strong
            new(72, 1.0, 0.5), // beat 2.0 -> weak
            new(74, 2.0, 0.5)  // beat 3.0 -> strong, ends at 3.5 <= 4.25
        };

        var pauseResult = MidiTrackAnalyzer.Analyze("Melodie", 120.0, notesWithPause);
        var pauseBar = Assert.Single(pauseResult.Bars);
        Assert.Equal(3, pauseBar.SyllableCount);
        Assert.True(pauseBar.EndsWithPause);
        Assert.Equal("strong", pauseBar.Notes[0].Stress);
        Assert.Equal("weak", pauseBar.Notes[1].Stress);
        Assert.Equal("strong", pauseBar.Notes[2].Stress);

        var notesWithoutPause = new List<MidiBeatNote>
        {
            new(76, 0.0, 0.5),
            new(72, 3.0, 0.75) // beat 4.0, len 0.75 -> ends at 4.75 > 4.25
        };

        var noPauseResult = MidiTrackAnalyzer.Analyze("Melodie", 120.0, notesWithoutPause);
        var noPauseBar = Assert.Single(noPauseResult.Bars);
        Assert.False(noPauseBar.EndsWithPause);
    }

    [Fact]
    public void EmptyInput_ReturnsEmptyBarsWithoutException()
    {
        var result = MidiTrackAnalyzer.Analyze("Leer", 124.0, new List<MidiBeatNote>());

        Assert.Equal("Leer", result.TrackName);
        Assert.Equal(0, result.TotalBars);
        Assert.Empty(result.Bars);
    }
}
