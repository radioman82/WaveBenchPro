using System.IO;
using NAudio.Wave;
using Xunit;

namespace WellenEditor.Tests;

public sealed class ProjectStorageTests
{
    [Fact]
    public async Task ReferenceRoundTripPreservesSharedSourceAndRenderedAudio()
    {
        var directory = Path.Combine(Path.GetTempPath(), "wavebench-project-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var sourcePath = Path.Combine(directory, "source.wav");
        var projectPath = Path.Combine(directory, "project.wbproj");
        try
        {
            using (var writer = new WaveFileWriter(sourcePath, WaveFormat.CreateIeeeFloatWaveFormat(44100, 1)))
                writer.WriteSamples(Enumerable.Range(0, 500).Select(i => (float)Math.Sin(i * .1)).ToArray(), 0, 500);
            using var source = AudioDocument.Load(sourcePath);
            var project = MultitrackProject.Restore(44100, 130);
            var track = project.AddEmptyTrack();
            track.SetClip(source, 5); track.SetClip(source, 100);
            track.Clips[1].DurationScale = 1.25;
            track.Clips[1].Name = "Gesang rechts";
            track.Clips[1].ColorHex = "#6799D7";
            track.Clips[1].SourceBpm = 162.5;
            track.Clips[1].TargetBpm = 130;
            track.Clips[1].FollowProjectTempo = true;
            track.Gain = .7; track.Pan = -.2;
            track.SetEffects(new[] { new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.Gain, new EffectSettings { GainDb = -2 }) });
            var expected = project.RenderMixdown();
            await ProjectStorage.SaveReferenceAsync(projectPath, project, CancellationToken.None);
            var loaded = await ProjectStorage.LoadReferenceAsync(projectPath, CancellationToken.None);
            try
            {
                Assert.Single(loaded.Documents);
                Assert.Equal("Gesang rechts", loaded.Project.Tracks[0].Clips[1].Name);
                Assert.Equal("#6799D7", loaded.Project.Tracks[0].Clips[1].ColorHex);
                Assert.Equal(162.5, loaded.Project.Tracks[0].Clips[1].SourceBpm);
                Assert.Equal(130, loaded.Project.Tracks[0].Clips[1].TargetBpm);
                Assert.True(loaded.Project.Tracks[0].Clips[1].FollowProjectTempo);
                Assert.Same(loaded.Project.Tracks[0].Clips[0].Source, loaded.Project.Tracks[0].Clips[1].Source);
                Assert.Equal(expected, loaded.Project.RenderMixdown());
                Assert.Single(loaded.Project.Tracks[0].Effects);
            }
            finally { foreach (var document in loaded.Documents) document.Dispose(); }
            await File.AppendAllTextAsync(sourcePath, "changed");
            await Assert.ThrowsAsync<InvalidDataException>(() => ProjectStorage.LoadReferenceAsync(projectPath, CancellationToken.None));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task PortableSaveKeepsModifiedAudioAfterOriginalIsRemoved()
    {
        var directory = Path.Combine(Path.GetTempPath(), "wavebench-portable-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var sourcePath = Path.Combine(directory, "source.wav");
        var projectPath = Path.Combine(directory, "portable.wbproj");
        try
        {
            using (var writer = new WaveFileWriter(sourcePath, WaveFormat.CreateIeeeFloatWaveFormat(44100, 1))) writer.WriteSamples(new float[200], 0, 200);
            using var source = AudioDocument.Load(sourcePath);
            source.ReplaceFrames(0, Enumerable.Repeat(.25f, 20).ToArray(), 20);
            var project = new MultitrackProject(); project.Add(source);
            await ProjectStorage.SaveAsync(projectPath, project, ProjectSaveMode.Portable, CancellationToken.None);
            File.Delete(sourcePath);
            var loaded = await ProjectStorage.LoadReferenceAsync(projectPath, CancellationToken.None);
            try
            {
                Assert.Single(loaded.Documents);
                Assert.True(loaded.Project.Tracks[0].Clips[0].Source.IsModified == false);
                Assert.Equal("source.wav", loaded.Documents[0].DisplayName);
            }
            finally { foreach (var document in loaded.Documents) document.Dispose(); }
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task PortableLoadFallsBackToTrackNameWhenAssetFilenameIsCryptic()
    {
        var directory = Path.Combine(Path.GetTempPath(), "wavebench-portable-name-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var sourcePath = Path.Combine(directory, "wbp-" + new string('a', 64) + ".wav");
        var projectPath = Path.Combine(directory, "named.wbproj");
        try
        {
            using (var writer = new WaveFileWriter(sourcePath, WaveFormat.CreateIeeeFloatWaveFormat(44100, 1))) writer.WriteSamples(new float[200], 0, 200);
            using var source = AudioDocument.Load(sourcePath);
            var project = new MultitrackProject();
            var track = project.AddEmptyTrack();
            track.Name = "Lead Synth";
            track.SetClip(source, 0);
            await ProjectStorage.SaveAsync(projectPath, project, ProjectSaveMode.Portable, CancellationToken.None);
            var loaded = await ProjectStorage.LoadReferenceAsync(projectPath, CancellationToken.None);
            try
            {
                Assert.Single(loaded.Documents);
                Assert.Equal("Lead Synth", loaded.Documents[0].DisplayName);
            }
            finally { foreach (var document in loaded.Documents) document.Dispose(); }
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task ProjectMarkersPersistAcrossSaveAndLoadAndSupportNavigation()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"wb-markers-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var sourcePath = Path.Combine(directory, "beat.wav");
        var projectPath = Path.Combine(directory, "markers.wbproj");
        try
        {
            using (var writer = new WaveFileWriter(sourcePath, WaveFormat.CreateIeeeFloatWaveFormat(44100, 1)))
                writer.WriteSamples(new float[4410], 0, 4410);
            using var source = AudioDocument.Load(sourcePath);
            var project = new MultitrackProject();
            project.Add(source);
            project.AddMarker("Intro", 0);
            project.AddMarker("Chorus", 2205);
            project.AddMarker("Outro", 4000);

            Assert.Equal("Chorus", project.NextMarker(100)?.Name);
            Assert.Equal("Intro", project.PreviousMarker(1000)?.Name);

            await ProjectStorage.SaveAsync(projectPath, project, ProjectSaveMode.Portable, CancellationToken.None);
            var loaded = await ProjectStorage.LoadReferenceAsync(projectPath, CancellationToken.None);
            try
            {
                Assert.Equal(3, loaded.Project.Markers.Count);
                Assert.Equal(project.Markers.Select(m => m.Id), loaded.Project.Markers.Select(m => m.Id));
                Assert.Equal(new[] { ("Intro", 0L), ("Chorus", 2205L), ("Outro", 4000L) },
                    loaded.Project.Markers.Select(m => (m.Name, m.Frame)).ToArray());
            }
            finally { foreach (var doc in loaded.Documents) doc.Dispose(); }
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task ClipGainAndFadesPersistAndMatchPlaybackAndBlockMixdown()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"wb-clipfade-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var sourcePath = Path.Combine(directory, "tone.wav");
        var projectPath = Path.Combine(directory, "clipfade.wbproj");
        var mixPath = Path.Combine(directory, "mix.wav");
        try
        {
            var samples = Enumerable.Range(0, 4800).Select(_ => 0.8f).ToArray();
            using (var writer = new WaveFileWriter(sourcePath, WaveFormat.CreateIeeeFloatWaveFormat(48000, 1)))
                writer.WriteSamples(samples, 0, samples.Length);
            using var source = AudioDocument.Load(sourcePath);
            var project = new MultitrackProject();
            project.Add(source);
            var clip = project.Tracks[0].Clips[0];
            clip.GainDb = -6.0;
            clip.FadeInMs = 20.0;
            clip.FadeOutMs = 20.0;

            await ProjectStorage.SaveAsync(projectPath, project, ProjectSaveMode.Portable, CancellationToken.None);
            var loaded = await ProjectStorage.LoadReferenceAsync(projectPath, CancellationToken.None);
            try
            {
                var loadedClip = loaded.Project.Tracks[0].Clips[0];
                Assert.Equal(-6.0, loadedClip.GainDb, 3);
                Assert.Equal(20.0, loadedClip.FadeInMs, 3);
                Assert.Equal(20.0, loadedClip.FadeOutMs, 3);

                var pb = loaded.Project.RenderMixdown();
                // Start and end frames are faded to ~0, middle frame is attenuated by -6 dB (~0.40)
                Assert.InRange(MathF.Abs(pb[0]), 0f, 0.01f);
                Assert.InRange(MathF.Abs(pb[pb.Length / 2]), 0.38f, 0.42f);
                Assert.InRange(MathF.Abs(pb[^1]), 0f, 0.01f);

                BlockMixdownRenderer.WriteWave(loaded.Project, mixPath, CancellationToken.None);
                using var mixDoc = AudioDocument.Load(mixPath);
                Assert.InRange(MathF.Abs(mixDoc.Samples[0]), 0f, 0.01f);
                Assert.InRange(MathF.Abs(mixDoc.Samples[mixDoc.Samples.Length / 2]), 0.38f, 0.42f);
                Assert.InRange(MathF.Abs(mixDoc.Samples[^1]), 0f, 0.01f);
            }
            finally { foreach (var doc in loaded.Documents) doc.Dispose(); }
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task ProjectMetadataBatchConverterAndExtendedAnalysisWork()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"wb-phase4-{Guid.NewGuid():N}");
        var outDir = Path.Combine(directory, "out");
        Directory.CreateDirectory(directory);
        var wavPath = Path.Combine(directory, "biased.wav");
        var projectPath = Path.Combine(directory, "meta.wbproj");
        try
        {
            var samples = Enumerable.Range(0, 4410).Select(i => 0.25f + 0.2f * MathF.Sin(i * 0.1f)).ToArray();
            using (var doc = AudioDocument.FromSamples(samples, 1, 44100))
            {
                doc.SaveAsWave(wavPath);
                var analysis = AudioAnalysis.Analyze(doc);
                Assert.NotNull(analysis.LufsIntegrated);
                Assert.NotNull(analysis.TruePeakDbtp);
                Assert.True(analysis.TruePeakDbtp >= analysis.PeakDbfs - 0.1);
            }

            // Batch conversion with resample, DC offset removal, and normalize
            var batchRes = await BatchAudioConverter.ConvertFilesAsync(
                new[] { wavPath },
                new BatchConvertOptions(outDir, ".wav", TargetSampleRate: 48000, Normalize: true, RemoveDcOffset: true));
            Assert.Equal(1, batchRes.Succeeded);
            Assert.Equal(0, batchRes.Failed);
            using var converted = AudioDocument.Load(batchRes.OutputFiles[0]);
            Assert.Equal(48000, converted.SampleRate);
            var convAnalysis = AudioAnalysis.Analyze(converted);
            Assert.InRange(Math.Abs(convAnalysis.DcOffset), 0, 0.01);

            // Metadata persistence in .wbproj
            var project = new MultitrackProject();
            project.Add(converted);
            project.Metadata = new ProjectMetadata("Neon Skyline", "WaveBench", "Studio 04", "Italo-Disco", "Phase 4 Test");
            await ProjectStorage.SaveAsync(projectPath, project, ProjectSaveMode.Portable, CancellationToken.None);
            var loaded = await ProjectStorage.LoadReferenceAsync(projectPath, CancellationToken.None);
            try
            {
                Assert.Equal("Neon Skyline", loaded.Project.Metadata.Title);
                Assert.Equal("WaveBench", loaded.Project.Metadata.Artist);
                Assert.Equal("Italo-Disco", loaded.Project.Metadata.Genre);
            }
            finally { foreach (var d in loaded.Documents) d.Dispose(); }
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void AppSettingsSaveAndLoadRoundtripsDirectories()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"wb-settings-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "settings.json");
        try
        {
            var settings = new AppSettings
            {
                ProjectsDirectory = @"C:\Audio\Projekte",
                SamplesDirectory = @"C:\Audio\Samples",
                WavesDirectory = @"C:\Audio\Waves",
                LastOpenedAudioDirectory = @"C:\Audio\LastAudio",
                LastOpenedProjectDirectory = @"C:\Audio\LastProj"
            };
            settings.Save(file);

            var loaded = AppSettings.Load(file);
            Assert.Equal(@"C:\Audio\Projekte", loaded.ProjectsDirectory);
            Assert.Equal(@"C:\Audio\Samples", loaded.SamplesDirectory);
            Assert.Equal(@"C:\Audio\Waves", loaded.WavesDirectory);
            Assert.Equal(@"C:\Audio\LastAudio", loaded.LastOpenedAudioDirectory);
            Assert.Equal(@"C:\Audio\LastProj", loaded.LastOpenedProjectDirectory);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ProjectLibraryStartsEmptyAndPersistsMultipleDeduplicatedEntries()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"wb-project-library-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        var settingsPath = Path.Combine(dir, "settings.json");
        var first = Path.Combine(dir, "first.wbproj");
        var second = Path.Combine(dir, "second.wbproj");
        try
        {
            Assert.Empty(new AppSettings().ProjectLibrary);
            File.WriteAllText(first, "first"); File.WriteAllText(second, "second");
            var settings = new AppSettings();
            settings.AddProjects([first, second, first.ToUpperInvariant()]);
            Assert.Equal(2, settings.ProjectLibrary.Count);
            settings.Save(settingsPath);

            var restored = AppSettings.Load(settingsPath);
            Assert.Equal(new[] { Path.GetFullPath(first), Path.GetFullPath(second) }, restored.ProjectLibrary);
            restored.RemoveProject(first.ToUpperInvariant());
            Assert.Equal(new[] { Path.GetFullPath(second) }, restored.ProjectLibrary);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void RemovingProjectFromOrganizerPersistsAndReopeningRestoresVisibilityWithoutDeletingFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"wb-organizer-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        var settingsPath = Path.Combine(dir, "settings.json");
        var projectPath = Path.Combine(dir, "project.wbproj");
        try
        {
            File.WriteAllText(projectPath, "unchanged project content");
            var settings = new AppSettings();
            settings.HideProject(projectPath);
            settings.HideProject(projectPath.ToUpperInvariant());
            Assert.Single(settings.HiddenProjects);
            settings.Save(settingsPath);
            var restored = AppSettings.Load(settingsPath);
            Assert.True(restored.IsProjectHidden(projectPath));
            Assert.Equal("unchanged project content", File.ReadAllText(projectPath));
            restored.ShowProject(projectPath.ToUpperInvariant());
            restored.Save(settingsPath);
            Assert.False(AppSettings.Load(settingsPath).IsProjectHidden(projectPath));
            Assert.Equal("unchanged project content", File.ReadAllText(projectPath));
        }
        finally { Directory.Delete(dir, true); }
    }
}
