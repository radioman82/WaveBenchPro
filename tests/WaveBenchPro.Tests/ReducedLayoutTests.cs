using System.IO;
using NAudio.Vst3;
using WaveBenchPro;
using Xunit;

namespace WaveBenchProTests;

public sealed class ReducedLayoutTests
{
    private static Vst3InstrumentDescriptor Synth(string name) => new(name, "Tests", "not-installed-layout.vst3",
        new Vst3ClassInfo("00000000-0000-0000-0000-000000000098", name, "Audio Module Class", "Instrument|Synth", "Tests", "1.0", "3.7"), "Instrument|Synth");

    [Fact]
    public void InstrumentReplacementPreservesNotesAudioAndEffectsAndRestoresOldStateOnUndo()
    {
        using var audio = AudioDocument.FromSamples(new float[100], 1, 44100);
        using var workspace = new ProjectWorkspace();
        var project = new MultitrackProject(); project.Add(audio); var track = project.Tracks[0];
        var original = Synth("Original"); var replacement = Synth("Replacement");
        track.Instrument = original; track.InstrumentCustomNotes = "C3/0/1"; track.InstrumentState = new byte[] { 1, 2, 3 };
        track.SetEffects(new[] { new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.Gain, new EffectSettings()) });
        var clipId = track.Clips[0].Id; var effectId = track.Effects[0].Id;
        workspace.SetProject(project);
        workspace.ExecuteProject(new("replace_instrument", TargetId: track.Id, Payload: new ProjectWorkspace.AssignInstrumentPayload(replacement)));
        Assert.Same(replacement, track.Instrument); Assert.Null(track.InstrumentState);
        Assert.Equal("C3/0/1", track.InstrumentCustomNotes); Assert.Equal(clipId, track.Clips[0].Id); Assert.Equal(effectId, track.Effects[0].Id);
        workspace.Undo(); Assert.Equal(original, workspace.Project.Tracks[0].Instrument);
        Assert.Equal(new byte[] { 1, 2, 3 }, workspace.Project.Tracks[0].InstrumentState);
        workspace.Redo(); Assert.Equal(replacement, workspace.Project.Tracks[0].Instrument);
    }

    [Fact]
    public void ReplacementCannotTargetAudioTrackOrUnknownTrack()
    {
        using var audio = AudioDocument.FromSamples(new float[100], 1, 44100);
        using var workspace = new ProjectWorkspace(); var project = new MultitrackProject(); project.Add(audio); var track = project.Tracks[0];
        workspace.SetProject(project);
        workspace.MarkClean();
        foreach (var target in new[] { track.Id, Guid.NewGuid() })
            Assert.Throws<InvalidOperationException>(() => workspace.ExecuteProject(new("replace_instrument", TargetId: target,
                Payload: new ProjectWorkspace.AssignInstrumentPayload(Synth("New")))));
        Assert.False(workspace.CanUndo); Assert.False(workspace.IsDirty); Assert.Null(track.Instrument);
    }

    [Fact]
    public void BrowserPreferencesRoundTripWithIndependentLibraryConfiguration()
    {
        var folder = Path.Combine(Path.GetTempPath(), "wb-layout-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(folder, "settings.json");
        try
        {
            var settings = new AppSettings { VstBrowserVisible = false, VstBrowserWidth = 338, LeftPanesWidth = 420, ProjectsDirectory = "project-path" };
            settings.Save(path); var loaded = AppSettings.Load(path);
            Assert.False(loaded.VstBrowserVisible); Assert.Equal(338, loaded.VstBrowserWidth); Assert.Equal(420, loaded.LeftPanesWidth); Assert.Equal("project-path", loaded.ProjectsDirectory);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
}
