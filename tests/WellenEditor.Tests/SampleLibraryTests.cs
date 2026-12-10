using System.IO;
using System.Text.Json;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class SampleLibraryTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "wavebench-library-test-" + Guid.NewGuid().ToString("N"));
    private SampleLibrarySettings Settings() => new() { Enabled = true, LocalPath = Path.Combine(directory, "local"),
        SyncPath = Path.Combine(directory, "sync"), CachePath = Path.Combine(directory, "cache"), Destination = LibraryDestination.Both };
    public SampleLibraryTests() { Directory.CreateDirectory(Path.Combine(directory, "local")); Directory.CreateDirectory(Path.Combine(directory, "sync")); }
    public void Dispose() { try { Directory.Delete(directory, true); } catch { } }
    private string Wav(string name = "source.wav")
    {
        var path = Path.Combine(directory, name);
        using var doc = AudioDocument.FromSamples(Enumerable.Range(0, 4800).Select(i => (float)(.2 * Math.Sin(i * .05))).ToArray(), 1, 48000);
        doc.SaveAsWave(path, 24); return path;
    }

    [Fact]
    public async Task BothDestinationsAreHashIdenticalAndReopenFindsMetadata()
    {
        var settings = Settings(); var library = new SampleLibrary(settings); var source = Wav();
        var result = await library.SaveAsync(source, "kick", ["italo-disco"], 120, origin: "test", license: "synthetic");
        Assert.Equal(2, result.Targets.Count);
        Assert.Equal("saved_local", result.Targets[0].Status); Assert.Equal("provided_for_sync_unconfirmed", result.Targets[1].Status);
        Assert.All(result.Targets, t => Assert.Equal(SampleLibrary.Hash(source), SampleLibrary.Hash(t.Path!)));
        Assert.True(File.Exists(result.RecoveryPath));
        var path = Path.Combine(directory, "settings.json"); new AppSettings { SampleLibrary = settings }.Save(path);
        var reopened = new SampleLibrary(AppSettings.Load(path).SampleLibrary);
        Assert.Equal(2, reopened.Search("kick", "italo-disco", 119, 121).Count);
        Assert.Empty(reopened.Search(minBpm: 121));
    }

    [Fact]
    public async Task IdenticalTargetsAreNotWrittenTwiceAndDuplicatesHaveStableIds()
    {
        var settings = Settings(); settings.SyncPath = settings.LocalPath + Path.DirectorySeparatorChar;
        var library = new SampleLibrary(settings); var source = Wav();
        var first = await library.SaveAsync(source); var second = await library.SaveAsync(source);
        Assert.Equal(first.Sample.Id, second.Sample.Id);
        Assert.Equal("same_target", first.Targets[1].Status);
        Assert.Single(Directory.GetFiles(Path.Combine(settings.LocalPath, "Samples/Imported")));
    }

    [Fact]
    public async Task OfflineSyncReturnsPartialSuccessAndRetainsLocalRetryCopy()
    {
        var settings = Settings(); Directory.Delete(settings.SyncPath);
        var result = await new SampleLibrary(settings).SaveAsync(Wav());
        Assert.Equal("saved_local", result.Targets[0].Status); Assert.Equal("failed", result.Targets[1].Status);
        Assert.True(File.Exists(result.RecoveryPath)); Assert.NotNull(result.Targets[1].Error);
    }

    [Fact]
    public async Task ConflictingContentIsNeverOverwritten()
    {
        var settings = Settings(); var library = new SampleLibrary(settings); var source = Wav();
        var first = await library.SaveAsync(source); var target = first.Targets[1].Path!;
        File.WriteAllText(target, "conflict");
        var next = await library.SaveAsync(source);
        Assert.Equal("failed", next.Targets[1].Status); Assert.Equal("conflict", File.ReadAllText(target));
        Assert.Equal(SampleLibrary.Hash(source), SampleLibrary.Hash(next.RecoveryPath));
    }

    [Fact]
    public async Task HydrationVerifiesHashAndKeepsDurableMediaAfterCacheClearAndProviderDisappears()
    {
        var settings = Settings(); var library = new SampleLibrary(settings);
        var first = await library.SaveAsync(Wav());
        var local = await library.MaterializeAsync("sync", first.Sample.RelativePath, first.Sample.Sha256);
        Assert.StartsWith(Path.Combine(settings.LocalPath, "Available"), local);
        Directory.Delete(settings.SyncPath, true); library.ClearTransferCache();
        using var document = AudioDocument.Load(local);
        Assert.Equal(4800, document.FrameCount);
        Assert.Equal(first.Sample.Sha256, SampleLibrary.Hash(local));
        await Assert.ThrowsAsync<IOException>(() => library.MaterializeAsync("local", first.Sample.RelativePath, "wrong-hash"));
    }

    [Fact]
    public async Task PortableProjectIsIndependentOfLibraryAndCache()
    {
        var settings = Settings(); var library = new SampleLibrary(settings);
        var saved = await library.SaveAsync(Wav());
        var path = await library.MaterializeAsync("sync", saved.Sample.RelativePath, saved.Sample.Sha256);
        using var doc = AudioDocument.Load(path);
        var project = new MultitrackProject(); project.Add(doc);
        var portable = Path.Combine(directory, "portable", "test.wbproj");
        await ProjectStorage.SaveAsync(portable, project, ProjectSaveMode.Portable, CancellationToken.None);
        // Available media can remain open in the source project; test portability by renaming library sources after closing it.
        doc.Dispose(); Directory.Move(settings.LocalPath, settings.LocalPath + "-offline");
        Directory.Move(settings.SyncPath, settings.SyncPath + "-offline");
        var loaded = await ProjectStorage.LoadReferenceAsync(portable, CancellationToken.None);
        try { Assert.Single(loaded.Project.Tracks); Assert.Equal(4800, loaded.Documents.Single().FrameCount); }
        finally { foreach (var d in loaded.Documents) d.Dispose(); }
    }

    [Theory]
    [InlineData("../outside.wav")]
    [InlineData("sub/../../outside.wav")]
    [InlineData("C:\\private.wav")]
    [InlineData("file.wav:secret")]
    [InlineData("trailing./file.wav")]
    public void TraversalAndAlternateStreamsAreRejected(string path) =>
        Assert.Throws<ArgumentException>(() => SampleLibrary.SafePath(directory, path));

    [Fact]
    public async Task RebuildPreservesManualTagsAndFeedbackAcrossRestart()
    {
        var settings = Settings(); File.Copy(Wav(), Path.Combine(settings.LocalPath, "existing.wav"));
        var library = new SampleLibrary(settings); Assert.Equal(1, await library.RebuildAsync("local"));
        var sample = Assert.Single(library.Search()).Sample;
        await library.UpdateTagsAsync(sample.Id, "snare", ["synthpop"]);
        await library.FeedbackAsync("local", new(sample.Id, "synthpop", 5, "operator", "snare", DateTime.UtcNow));
        var reopened = new SampleLibrary(settings); await reopened.RebuildAsync("local");
        Assert.Single(reopened.Search("snare", "synthpop")); Assert.Single(reopened.ReadFeedback(sample.Id));
        Assert.All(library.KnowledgeWrites.Where(w => w.Root == "sync"), w => Assert.Equal("provided_for_sync_unconfirmed", w.Status));
        Assert.Single(Directory.GetFiles(Path.Combine(settings.SyncPath, "Knowledge/Experience")));
        Assert.Single(Directory.GetFiles(Path.Combine(settings.SyncPath, "Knowledge/Metadata")));
    }

    [Fact]
    public async Task CancelledCopyLeavesSourceAndNoPartialTarget()
    {
        var source = Wav(); var target = Path.Combine(directory, "target.wav");
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SampleLibrary.AtomicCopyAsync(source, target, null, token: cancel.Token));
        Assert.True(File.Exists(source)); Assert.False(File.Exists(target)); Assert.Empty(Directory.GetFiles(directory, "*.partial"));
    }

    [Fact]
    public async Task CacheCleanupSkipsActiveTransferAndNeverTouchesLibraryMedia()
    {
        var library = new SampleLibrary(Settings()); Directory.CreateDirectory(library.CacheRoot);
        var name = Guid.NewGuid().ToString("N") + ".partial"; var path = Path.Combine(library.CacheRoot, name);
        File.WriteAllText(path, "active");
        using (var lease = new FileStream(path + ".lease", FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            Assert.Equal(0, library.ClearTransferCache());
        Assert.Equal(1, library.ClearTransferCache()); Assert.False(File.Exists(path));
        var result = await library.SaveAsync(Wav()); library.ClearTransferCache(); Assert.True(File.Exists(result.RecoveryPath));
    }

    [Fact]
    public async Task InvalidWaveDoesNotEnterCatalogAndUnavailableOriginalStaysUnchanged()
    {
        var path = Path.Combine(directory, "bad.wav"); File.WriteAllText(path, "not audio");
        var library = new SampleLibrary(Settings());
        await Assert.ThrowsAnyAsync<Exception>(() => library.SaveAsync(path));
        Assert.Empty(library.Search()); Assert.Equal("not audio", File.ReadAllText(path));
    }

    [Fact]
    public async Task OfflineFeedbackRetainsLocalEventAndReportsSyncFailure()
    {
        var settings = Settings(); var library = new SampleLibrary(settings);
        var sample = await library.SaveAsync(Wav()); Directory.Delete(settings.SyncPath, true);
        await library.FeedbackAsync("local", new(sample.Sample.Id, "house", 3, "test", "kick", DateTime.UtcNow));
        Assert.Equal("saved_local", library.KnowledgeWrites[0].Status);
        Assert.Equal("failed", library.KnowledgeWrites[1].Status);
        Assert.Single(new SampleLibrary(settings).ReadFeedback(sample.Sample.Id));
    }

    private sealed class CallbackProgress(Action<long> callback) : IProgress<long>
    { public void Report(long value) => callback(value); }

    [Fact]
    public async Task MidTransferCancellationRemovesIncompleteTargetAndPreservesOriginal()
    {
        var source = Path.Combine(directory, "large.wav"); File.WriteAllBytes(source, new byte[250000]);
        var target = Path.Combine(directory, "incomplete.wav");
        using var cancel = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SampleLibrary.AtomicCopyAsync(source, target, null,
            new CallbackProgress(_ => cancel.Cancel()), cancel.Token));
        Assert.Equal(250000, new FileInfo(source).Length); Assert.False(File.Exists(target));
        Assert.Empty(Directory.GetFiles(directory, "*.partial"));
    }
}
