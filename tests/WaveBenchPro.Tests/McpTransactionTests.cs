using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using NAudio.Vst3;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class McpTransactionTests
{
    private static AudioDocument MakeDoc(string name = "clip.wav", int frames = 44100) =>
        AudioDocument.FromSamples(new float[frames * 2], 2, 44100, name);

    private static Vst3InstrumentDescriptor MakeInstrument(string name = "TestSynth") =>
        new(name, "Vendor", $"{name}.vst3",
            new Vst3ClassInfo(name, name, "Audio Module Class", "Instrument", "Vendor", "1.0.0", "VST 3.7"),
            "Instrument");

    [Fact]
    public void PlaceClip_InvalidInputs_RejectWithoutMutatingProjectOrHistory()
    {
        using var workspace = new ProjectWorkspace();
        var doc = MakeDoc();

        Action unknownTrack = () => workspace.ExecuteProject(new("place_clip", Guid.NewGuid(),
            Payload: new ProjectWorkspace.PlaceClipPayload(doc, 0)));
        unknownTrack.Should().Throw<KeyNotFoundException>();

        Action negativeStart = () => workspace.ExecuteProject(new("place_clip", null,
            Payload: new ProjectWorkspace.PlaceClipPayload(doc, -1)));
        negativeStart.Should().Throw<ArgumentOutOfRangeException>();

        Action badScale = () => workspace.ExecuteProject(new("place_clip", null,
            Payload: new ProjectWorkspace.PlaceClipPayload(doc, 0, DurationScale: double.NaN)));
        badScale.Should().Throw<ArgumentOutOfRangeException>();

        Action badGain = () => workspace.ExecuteProject(new("place_clip", null,
            Payload: new ProjectWorkspace.PlaceClipPayload(doc, 0, GainDb: 99)));
        badGain.Should().Throw<ArgumentOutOfRangeException>();

        workspace.Project.Tracks.Should().BeEmpty();
        workspace.CanUndo.Should().BeFalse();
        workspace.IsDirty.Should().BeFalse();
    }

    [Fact]
    public void PlaceClipsBatch_RejectsEntireBatchWhenAnyClipInvalid()
    {
        using var workspace = new ProjectWorkspace();
        workspace.ExecuteProject(new("add_track", Payload: new ProjectWorkspace.AddTrackPayload("Drums", 1.0, 0.0)));
        var track = workspace.Project.Tracks.Single();
        var good = MakeDoc("kick.wav");
        var bad = MakeDoc("hat.wav");

        Action act = () => workspace.ExecuteProject(new("place_clips_batch", track.Id,
            Payload: new ProjectWorkspace.PlaceClipsBatchPayload(new[]
            {
                new ProjectWorkspace.PlaceClipPayload(good, 0),
                new ProjectWorkspace.PlaceClipPayload(bad, -10)
            })));

        act.Should().Throw<ArgumentOutOfRangeException>();
        track.Clips.Should().BeEmpty("validation must reject invalid batches before mutating any clip");
    }

    [Fact]
    public void TransactionalMutations_SupportAtomicUndoRedo()
    {
        using var workspace = new ProjectWorkspace();
        var kick = MakeDoc("kick.wav", 12000);
        var snare = MakeDoc("snare.wav", 12000);
        var synth = MakeInstrument("LeadV");

        // 1. place_clips_batch creates track and places 2 clips as ONE undo step
        workspace.ExecuteProject(new("place_clips_batch", null,
            Payload: new ProjectWorkspace.PlaceClipsBatchPayload(new[]
            {
                new ProjectWorkspace.PlaceClipPayload(kick, 0, GainDb: -1.5, FadeOutMs: 12),
                new ProjectWorkspace.PlaceClipPayload(snare, 22050, GainDb: -3.0, FadeOutMs: 20)
            }, TrackName: "Drums")));
        var trackId = workspace.Project.Tracks.Single().Id;
        workspace.Project.Tracks.Single().Clips.Should().HaveCount(2);

        // 2. apply_instrument_preset sets descriptor/state atomically
        workspace.ExecuteProject(new("apply_instrument_preset", trackId,
            Payload: new ProjectWorkspace.ApplyInstrumentPresetPayload(synth, new byte[] { 1, 2, 3 }, 136)));
        workspace.Project.Tracks.Single().Instrument!.Name.Should().Be("LeadV");
        workspace.Project.Tracks.Single().InstrumentState.Should().Equal(1, 2, 3);
        workspace.Project.Tracks.Single().InstrumentBpm.Should().Be(136);

        // Undo preset
        workspace.Undo();
        workspace.Project.Tracks.Single().Instrument.Should().BeNull();
        workspace.Project.Tracks.Single().Clips.Should().HaveCount(2);

        // Undo entire batch in one step
        workspace.Undo();
        workspace.Project.Tracks.Should().BeEmpty();

        // Redo both steps
        workspace.Redo();
        workspace.Project.Tracks.Single().Clips.Should().HaveCount(2);
        workspace.Redo();
        workspace.Project.Tracks.Single().Instrument!.Name.Should().Be("LeadV");
    }

    [Fact]
    public void ApplyInstrumentPreset_RejectsUnknownTrack()
    {
        using var workspace = new ProjectWorkspace();
        Action act = () => workspace.ExecuteProject(new("apply_instrument_preset", Guid.NewGuid(),
            Payload: new ProjectWorkspace.ApplyInstrumentPresetPayload(MakeInstrument(), null, 120)));

        act.Should().Throw<KeyNotFoundException>();
        workspace.CanUndo.Should().BeFalse();
    }

    [Fact]
    public async Task SaveFailure_PreservesProjectStateAndDirtyFlag()
    {
        using var workspace = new ProjectWorkspace();
        workspace.ExecuteProject(new("place_clip", null,
            Payload: new ProjectWorkspace.PlaceClipPayload(MakeDoc("bass.wav"), 0, TrackName: "Bass")));
        workspace.IsDirty.Should().BeTrue();

        var invalidDir = Path.Combine(Path.GetTempPath(), $"wb-nonexistent-{Guid.NewGuid():N}.wbproj");
        // Creating a directory at target path forces SaveAsync to fail without touching project state.
        Directory.CreateDirectory(invalidDir);
        try
        {
            Func<Task> save = () => workspace.SaveAsync(invalidDir, ProjectSaveMode.Reference, CancellationToken.None);
            await save.Should().ThrowAsync<Exception>();

            workspace.IsBusy.Should().BeFalse();
            workspace.IsDirty.Should().BeTrue();
            workspace.Project.Tracks.Should().ContainSingle().Which.Name.Should().Be("Bass");
            workspace.Project.Tracks.Single().Clips.Should().ContainSingle();
        }
        finally
        {
            Directory.Delete(invalidDir, recursive: true);
        }
    }
}
