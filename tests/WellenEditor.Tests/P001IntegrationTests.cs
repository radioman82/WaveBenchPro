using System.IO;
using NAudio.Vst3;
using Xunit;

namespace WellenEditor.Tests;

public sealed class P001IntegrationTests
{
    [Fact]
    public void ClipMenuStylesDoNotApplyMenuItemStyleToSeparators()
    {
        using var control = new AudioControlThread();
        control.Invoke(() =>
        {
            var view = new SequencerView();
            var style = new System.Windows.Style(typeof(System.Windows.Controls.MenuItem));
            view.Resources[typeof(System.Windows.Controls.MenuItem)] = style;
            var menu = new System.Windows.Controls.ContextMenu();
            menu.Items.Add(new System.Windows.Controls.MenuItem { Header = "Trennen" });
            menu.Items.Add(new System.Windows.Controls.Separator());
            menu.Items.Add(new System.Windows.Controls.MenuItem { Header = "Trimmen" });
            view.StyleContextMenu(menu);
            Assert.Null(menu.ItemContainerStyle);
            Assert.Same(style, menu.Resources[typeof(System.Windows.Controls.MenuItem)]);
            menu.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        });
    }

    private static AudioDocument Signal(int frames = 1000) => AudioDocument.FromSamples(
        Enumerable.Range(0, frames * 2).Select(i => .2f * MathF.Sin(i * .15f)).ToArray(), 2, 48000);
    private static string DirectoryPath() => Path.Combine(Path.GetTempPath(), "wb-p001-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task TrimBothEdgesIsReversibleAndUsesSameAudioInBlockExportAndPreparedPlayback()
    {
        var root = DirectoryPath(); Directory.CreateDirectory(root);
        using var source = Signal();
        using var workspace = new ProjectWorkspace(); workspace.Project.Add(source); workspace.Project.Tracks[0].Name = "Sprachspur"; workspace.MarkDirty();
        var track = workspace.Project.Tracks[0]; var original = track.Clips[0];
        try
        {
            workspace.Execute(new("trim", track.Id, original.Id, SourceOffset: 200, SourceLength: 500));
            Assert.Same(source, original.Source); Assert.Equal(1000, source.FrameCount);
            Assert.Equal(200, original.StartFrame); Assert.Equal(500, original.SourceFrameCount);
            workspace.Execute(new("duplicate", track.Id, original.Id));
            Assert.Equal(700, track.Clips[1].StartFrame);
            workspace.Undo(); track = workspace.Project.Tracks[0]; original = track.Clips[0];
            var prepared = MultitrackWaveProvider.PrepareClip(original, 48000);
            Assert.Equal(source.Samples.Skip(400).Take(1000).ToArray(), prepared);
            var path = Path.Combine(root, "trim.wbproj");
            await workspace.SaveAsync(path, ProjectSaveMode.Reference, CancellationToken.None);
            var loaded = await ProjectStorage.LoadReferenceAsync(path, CancellationToken.None);
            try
            {
                var clip = loaded.Project.Tracks[0].Clips[0];
                Assert.Equal(200, clip.SourceOffsetFrames); Assert.Equal(500, clip.SourceLengthFrames);
                var wave = Path.Combine(root, "mix.wav");
                BlockMixdownRenderer.WriteWave(loaded.Project, wave, CancellationToken.None);
                using var decoded = AudioDocument.Load(wave);
                Assert.Equal(loaded.Project.RenderMixdown(), decoded.Samples);
            }
            finally { foreach (var doc in loaded.Documents) doc.Dispose(); }
            workspace.Undo(); Assert.Equal(1000, workspace.Project.Tracks[0].Clips[0].SourceFrameCount);
            workspace.Redo(); Assert.Equal(500, workspace.Project.Tracks[0].Clips[0].SourceFrameCount);
            var trimmed = workspace.Project.Tracks[0].Clips[0];
            workspace.Execute(new("trim", workspace.Project.Tracks[0].Id, trimmed.Id, SourceOffset: 0, SourceLength: 1000));
            Assert.Equal(0, trimmed.StartFrame); Assert.Equal(1000, trimmed.SourceFrameCount);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task TrimmedClipSessionKeepsSourceWindowAndNoOpAfterUndoDoesNotChangeMedia()
    {
        using var source = Signal(); var project = new MultitrackProject(); project.Add(source);
        var track = project.Tracks[0]; var clip = track.Clips[0];
        ClipOperations.Execute(project, new("trim", track.Id, clip.Id, SourceOffset: 200, SourceLength: 600));
        using var session = await ClipEditSession.OpenAsync(project, track, clip, CancellationToken.None);
        Assert.Equal(600, session.WorkingDocument.FrameCount);
        Assert.Equal(source.Samples.Skip(400).Take(1200), session.WorkingDocument.Samples);
        session.WorkingDocument.Delete(new Selection(0, 100)); session.WorkingDocument.Undo();
        Assert.False(session.Apply(project)); Assert.Same(clip, track.Clips[0]);
        session.WorkingDocument.Delete(new Selection(0, 100));
        Assert.True(session.Apply(project));
        using var applied = session.WorkingDocument;
        Assert.Equal(0, track.Clips[0].SourceOffsetFrames); Assert.Null(track.Clips[0].SourceLengthFrames);
        Assert.Equal(500, track.Clips[0].SourceFrameCount); Assert.Equal(1000, source.FrameCount);
    }

    [Fact]
    public void CrossfadeTargetsOnlyPairAndUndoRestoresPositionsAndFades()
    {
        using var source = Signal(48000); using var workspace = new ProjectWorkspace();
        workspace.SetProject(MultitrackProject.Restore(48000, 120));
        var track = workspace.Project.AddEmptyTrack(); track.SetClip(source, 0); track.SetClip(source, 48000); track.SetClip(source, 200000); workspace.MarkDirty();
        var result = workspace.Execute(new("crossfade", track.Id, track.Clips[0].Id, FadeOutMs: 100));
        Assert.Equal("clip_pair", result.Scope); Assert.Equal(43200, track.Clips[1].StartFrame);
        Assert.Equal(200000, track.Clips[2].StartFrame);
        Assert.Equal(100, track.Clips[0].FadeOutMs); Assert.Equal(100, track.Clips[1].FadeInMs);
        workspace.Undo(); Assert.Equal(48000, workspace.Project.Tracks[0].Clips[1].StartFrame);
        Assert.Equal(0, workspace.Project.Tracks[0].Clips[0].FadeOutMs);
    }

    [Fact]
    public async Task MissingInstrumentIdentityPresetAndMidiSurviveRepeatedSaveWithoutPlugin()
    {
        var root = DirectoryPath(); Directory.CreateDirectory(root);
        using var source = Signal(); var project = new MultitrackProject(); project.Add(source);
        var track = project.Tracks[0]; track.Name = "Fehlendes Instrument";
        track.Instrument = new Vst3InstrumentDescriptor("Missing-P001", "Tests", "not-installed.vst3",
            new Vst3ClassInfo("00000000000000000000000000000099", "Missing-P001", "Audio Module Class", "Instrument|Synth", "Tests", "1", "3.7"), "Instrument|Synth");
        track.InstrumentState = [1, 2, 3]; track.InstrumentCustomNotes = "C3/0/1"; track.InstrumentBpm = 120;
        try
        {
            var a = Path.Combine(root, "a.wbproj"); var b = Path.Combine(root, "b.wbproj");
            await ProjectStorage.SaveReferenceAsync(a, project, CancellationToken.None);
            var loaded = await ProjectStorage.LoadReferenceAsync(a, CancellationToken.None);
            try
            {
                Assert.True(loaded.Project.Tracks[0].IsInstrumentTrack); Assert.Null(loaded.Project.Tracks[0].Instrument);
                Assert.Equal("Missing-P001", loaded.Project.Tracks[0].MissingInstrument!.Name);
                await ProjectStorage.SaveReferenceAsync(b, loaded.Project, CancellationToken.None);
            }
            finally { foreach (var doc in loaded.Documents) doc.Dispose(); }
            var reopened = await ProjectStorage.LoadReferenceAsync(b, CancellationToken.None);
            try
            {
                Assert.Equal("Missing-P001", reopened.Project.Tracks[0].MissingInstrument!.Name);
                Assert.Equal(new byte[] { 1, 2, 3 }, reopened.Project.Tracks[0].InstrumentState);
                Assert.Equal("C3/0/1", reopened.Project.Tracks[0].InstrumentCustomNotes);
                Assert.Equal(project.RenderMixdown(), reopened.Project.RenderMixdown());
            }
            finally { foreach (var doc in reopened.Documents) doc.Dispose(); }
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void RegeneratingInstrumentVersionDoesNotMultiplyFullRenderOverSplitFragments()
    {
        using var source = Signal(); using var rendered = Signal(1500);
        using var workspace = new ProjectWorkspace(); var track = workspace.Project.AddEmptyTrack(); track.SetClip(source, 100); track.SetClip(source, 800); workspace.MarkDirty();
        var result = InstrumentAudioVersions.Apply(workspace.Project, track, rendered, preserveOriginal: true); workspace.MarkDirty();
        Assert.Equal(2, track.Clips.Count); Assert.True(track.Muted); Assert.Single(result.Clips);
        Assert.Equal(100, result.Clips[0].StartFrame); Assert.Same(rendered, result.Clips[0].Source);
        workspace.Undo(); Assert.Single(workspace.Project.Tracks); Assert.False(workspace.Project.Tracks[0].Muted);
        InstrumentAudioVersions.Apply(workspace.Project, workspace.Project.Tracks[0], rendered, preserveOriginal: false);
        Assert.Single(workspace.Project.Tracks[0].Clips);
    }

    [Fact]
    public async Task StandaloneAndOpenClipRecoveryPreserveWorkingAudioWithoutChangingOriginalProject()
    {
        var root = DirectoryPath(); Directory.CreateDirectory(root);
        using var source = Signal(); var project = new MultitrackProject(); project.Add(source); project.Tracks[0].Name = "Original";
        try
        {
            using var copy = await AudioWorkingCopy.CreateAsync(source, CancellationToken.None);
            copy.DetachFileIdentity("Eigene Datei"); copy.Delete(new Selection(0, 100));
            await DocumentRecovery.SaveAsync(copy, Guid.NewGuid(), CancellationToken.None, root);
            var entry = Assert.Single(ProjectRecovery.Find(root)); Assert.True(entry.IsStandalone);
            var recovered = await ProjectStorage.LoadReferenceAsync(entry.ProjectPath, CancellationToken.None);
            try { Assert.True(AudioWorkingCopy.ContentEquals(copy, recovered.Documents[0])); }
            finally { foreach (var doc in recovered.Documents) doc.Dispose(); }
            using var session = await ClipEditSession.OpenAsync(project, project.Tracks[0], project.Tracks[0].Clips[0], CancellationToken.None);
            session.WorkingDocument.Delete(new Selection(0, 200));
            await ProjectRecovery.SaveAsync(session.RecoverySnapshot(project), null, CancellationToken.None, root);
            Assert.Equal(1000, project.Tracks[0].Clips[0].Source.FrameCount);
            var projectEntry = ProjectRecovery.Find(root).Single(e => !e.IsStandalone);
            var restored = await ProjectStorage.LoadReferenceAsync(projectEntry.ProjectPath, CancellationToken.None);
            try { Assert.Equal(800, restored.Project.Tracks[0].Clips[0].Source.FrameCount); }
            finally { foreach (var doc in restored.Documents) doc.Dispose(); }
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task RecoveryRejectsChangedTargetButKeepsBothVersionsRecoverable()
    {
        var root = DirectoryPath(); Directory.CreateDirectory(root);
        using var source = Signal(); var project = new MultitrackProject(); project.Add(source);
        project.Tracks[0].Name = "Konfliktspur";
        using var session = await ClipEditSession.OpenAsync(project, project.Tracks[0], project.Tracks[0].Clips[0], CancellationToken.None);
        session.WorkingDocument.Delete(new Selection(0, 100));
        project.Tracks[0].Clips[0].StartFrame = 300;
        Assert.Throws<InvalidOperationException>(() => session.RecoverySnapshot(project));
        Assert.Throws<InvalidOperationException>(() => session.Apply(project));
        Assert.Equal(900, session.WorkingDocument.FrameCount);
        Assert.Equal(1000, project.Tracks[0].Clips[0].Source.FrameCount);
        try
        {
            var identity = Guid.NewGuid();
            await DocumentRecovery.SaveAsync(session.WorkingDocument, identity, CancellationToken.None, root);
            await ProjectRecovery.SaveAsync(project, null, CancellationToken.None, root);
            Assert.Equal(2, ProjectRecovery.Find(root).Count);
            await ProjectRecovery.ResolveAsync(identity, CancellationToken.None, root);
            Assert.False(Assert.Single(ProjectRecovery.Find(root)).IsStandalone);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task McpAndGuiUseEquivalentTrimSplitUndoRedoAndPersistence()
    {
        var root = DirectoryPath(); Directory.CreateDirectory(root);
        using var source = Signal(4000);
        var project = new MultitrackProject(); project.Add(source); project.Tracks[0].Name = "Gemeinsame Quelle";
        project.Tracks[0].SetClip(source, 10000);
        var input = Path.Combine(root, "input.wbproj");
        var guiMedia = new List<AudioDocument>();
        try
        {
            await ProjectStorage.SaveReferenceAsync(input, project, CancellationToken.None);
            var loaded = await ProjectStorage.LoadReferenceAsync(input, CancellationToken.None);
            using var workspace = new ProjectWorkspace(); workspace.SetProject(loaded.Project);
            using var server = new global::WaveBench.Mcp.McpServer();
            async Task<System.Text.Json.JsonElement> Tool(string name, object arguments)
            {
                var options = new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase };
                var wire = System.Text.Json.JsonSerializer.Serialize(new { jsonrpc = "2.0", id = "1", method = "tools/call", @params = new { name, arguments } }, options);
                var request = System.Text.Json.JsonSerializer.Deserialize<global::WaveBench.Mcp.JsonRpcRequest>(wire, options)!;
                var response = await server.HandleRequest(request);
                using var result = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(response, options));
                return result.RootElement.GetProperty("result").Clone();
            }
            static void Successful(System.Text.Json.JsonElement result) => Assert.False(result.TryGetProperty("isError", out var error) && error.GetBoolean(), result.ToString());
            try
            {
                Successful(await Tool("open_project", new { path = input }));
                var track = workspace.Project.Tracks[0]; var clip = track.Clips[0];
                workspace.Execute(new("trim", track.Id, clip.Id, SourceOffset: 100, SourceLength: 3000));
                Successful(await Tool("edit_clip", new { track_index = 0, action = "trim", source_offset_frames = 100, source_length_frames = 3000 }));
                workspace.Execute(new("move", track.Id, clip.Id, Frame: 500));
                Successful(await Tool("edit_clip", new { track_index = 0, action = "move", start_frame = 500 }));
                guiMedia.AddRange(workspace.Execute(new("split", track.Id, clip.Id, Frame: 1700)).Documents);
                Successful(await Tool("edit_clip", new { track_index = 0, action = "split", split_frame = 1700 }));
                workspace.Undo(); Successful(await Tool("checkpoint_project", new { action = "undo" }));
                workspace.Redo(); Successful(await Tool("checkpoint_project", new { action = "redo" }));
                workspace.Undo(); Successful(await Tool("checkpoint_project", new { action = "undo" }));
                workspace.Redo(); Successful(await Tool("checkpoint_project", new { action = "redo" }));
                var output = Path.Combine(root, "mcp.wbproj");
                Successful(await Tool("save_project", new { file_path = output }));
                var mcp = await ProjectStorage.LoadReferenceAsync(output, CancellationToken.None);
                try
                {
                    Assert.Equal(workspace.Project.RenderMixdown(), mcp.Project.RenderMixdown());
                    Assert.Equal(workspace.Project.Tracks[0].Clips.Select(c => c.StartFrame), mcp.Project.Tracks[0].Clips.Select(c => c.StartFrame));
                    Assert.Equal(10000, mcp.Project.Tracks[0].Clips.Single(c => c.StartFrame == 10000).StartFrame);
                }
                finally { foreach (var doc in mcp.Documents) doc.Dispose(); }
                var selected = workspace.Project.Tracks[0].Clips[0];
                Assert.Throws<ArgumentOutOfRangeException>(() => workspace.Execute(new("trim", workspace.Project.Tracks[0].Id, selected.Id, SourceOffset: -1, SourceLength: 10)));
                var invalid = await Tool("edit_clip", new { track_index = 0, action = "trim", source_offset_frames = -1, source_length_frames = 10 });
                Assert.True(invalid.GetProperty("isError").GetBoolean());
                var invalidId = await Tool("edit_clip", new { track_index = 0, clip_id = "invalid", action = "delete" });
                Assert.True(invalidId.GetProperty("isError").GetBoolean());
            }
            finally { foreach (var doc in guiMedia.Concat(loaded.Documents)) doc.Dispose(); }
        }
        finally { Directory.Delete(root, true); }
    }
}
