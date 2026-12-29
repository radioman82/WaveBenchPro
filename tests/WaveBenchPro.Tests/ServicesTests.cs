using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

internal sealed class FakeProjectFileSystem : IProjectFileSystem
{
    private readonly Dictionary<string, string[]> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> timestamps = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> directories = new(StringComparer.OrdinalIgnoreCase);
    public List<string> DeletedFiles { get; } = new();
    public bool ThrowOnDelete { get; set; }

    public void SeedFile(string path, string[]? lines = null, DateTime? lastWriteUtc = null)
    {
        var full = Path.GetFullPath(path);
        files[full] = lines ?? Array.Empty<string>();
        timestamps[full] = lastWriteUtc ?? new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrWhiteSpace(dir)) directories.Add(dir);
    }

    public void SeedDirectory(string path) => directories.Add(Path.GetFullPath(path));

    public bool FileExists(string path) => files.ContainsKey(Path.GetFullPath(path));
    public bool DirectoryExists(string path) => directories.Contains(Path.GetFullPath(path));
    public string[] ReadAllLines(string path) => files[Path.GetFullPath(path)];
    public void WriteAllLines(string path, IEnumerable<string> lines)
    {
        var full = Path.GetFullPath(path);
        files[full] = lines.ToArray();
        timestamps[full] = DateTime.UtcNow;
    }
    public void CreateDirectory(string path) => directories.Add(Path.GetFullPath(path));
    public IEnumerable<string> EnumerateFiles(string directory, string searchPattern)
    {
        var dir = Path.GetFullPath(directory);
        var ext = searchPattern.TrimStart('*');
        return files.Keys.Where(f =>
            string.Equals(Path.GetDirectoryName(f), dir, StringComparison.OrdinalIgnoreCase)
            && f.EndsWith(ext, StringComparison.OrdinalIgnoreCase));
    }
    public DateTime GetLastWriteTimeUtc(string path) => timestamps[Path.GetFullPath(path)];
    public void DeleteFile(string path)
    {
        if (ThrowOnDelete) throw new IOException("locked");
        var full = Path.GetFullPath(path);
        files.Remove(full);
        DeletedFiles.Add(full);
    }
}

internal sealed class FakeServiceClock : IServiceClock
{
    public FakeServiceClock(DateTime utcNow) => UtcNow = utcNow;
    public DateTime UtcNow { get; set; }
}

public sealed class ServicesTests
{
    [Fact]
    public void ProjectsService_RecordRecentEntry_DeduplicatesAndCapsAtLimit()
    {
        var fs = new FakeProjectFileSystem();
        var clock = new FakeServiceClock(new DateTime(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc));
        var traced = new List<string>();
        var svc = new ProjectsService(fs, clock, (_, ctx) => traced.Add(ctx));

        var store = @"C:\fake\recent.txt";
        for (var i = 1; i <= 12; i++)
        {
            var file = $@"C:\fake\p{i}.wbproj";
            fs.SeedFile(file);
            svc.RecordRecentEntry(store, file, maxEntries: 10);
        }
        // Re-record p5 so it moves to the front without duplicating
        svc.RecordRecentEntry(store, @"C:\fake\p5.wbproj", maxEntries: 10);

        var recent = svc.GetRecentEntries(store, 20);
        recent.Should().HaveCount(10);
        recent[0].Should().Be(Path.GetFullPath(@"C:\fake\p5.wbproj"));
        recent.Distinct(StringComparer.OrdinalIgnoreCase).Should().HaveCount(10);
        traced.Should().BeEmpty();
    }

    [Fact]
    public void ProjectsService_RecordRecentEntry_IgnoresMissingFile()
    {
        var fs = new FakeProjectFileSystem();
        var svc = new ProjectsService(fs, new FakeServiceClock(DateTime.UtcNow));
        var store = @"C:\fake\recent.txt";

        svc.RecordRecentEntry(store, @"C:\fake\missing.wbproj");

        fs.FileExists(store).Should().BeFalse();
    }

    [Fact]
    public void ProjectsService_GetRecentEntries_FiltersHiddenAndMissing()
    {
        var fs = new FakeProjectFileSystem();
        fs.SeedFile(@"C:\fake\a.wbproj");
        fs.SeedFile(@"C:\fake\b.wbproj");
        fs.SeedFile(@"C:\fake\recent.txt", new[]
        {
            @"C:\fake\a.wbproj",
            @"C:\fake\deleted.wbproj",
            @"C:\fake\b.wbproj"
        });
        var svc = new ProjectsService(fs, new FakeServiceClock(DateTime.UtcNow));

        var visible = svc.GetRecentEntries(@"C:\fake\recent.txt", 5, p => p.EndsWith("a.wbproj", StringComparison.OrdinalIgnoreCase));
        visible.Should().Equal(@"C:\fake\b.wbproj");
    }

    [Fact]
    public void ProjectsService_BuildProjectList_MarksActiveAndOrdersScannedByDate()
    {
        var fs = new FakeProjectFileSystem();
        var dir = @"C:\projects";
        var p1 = Path.Combine(dir, "Old.wbproj");
        var p2 = Path.Combine(dir, "New.wbproj");
        var pHidden = Path.Combine(dir, "Hidden.wbproj");
        fs.SeedFile(p1, lastWriteUtc: new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        fs.SeedFile(p2, lastWriteUtc: new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        fs.SeedFile(pHidden, lastWriteUtc: new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc));

        var svc = new ProjectsService(fs, new FakeServiceClock(DateTime.UtcNow));
        var list = svc.BuildProjectList(
            sessionPaths: Array.Empty<string>(),
            activeProjectPath: p1,
            isHidden: p => p.EndsWith("Hidden.wbproj", StringComparison.OrdinalIgnoreCase),
            includeScannedDirectories: true,
            searchDirectories: new[] { dir });

        list.Should().HaveCount(2);
        list[0].FullPath.Should().Be(Path.GetFullPath(p1));
        list[0].IsActiveInTrackView.Should().BeTrue();
        list[1].FullPath.Should().Be(Path.GetFullPath(p2));
        list[1].IsActiveInTrackView.Should().BeFalse();
    }

    [Fact]
    public void ProjectsService_AllocateDefaultProjectName_SkipsExisting()
    {
        var fs = new FakeProjectFileSystem();
        fs.SeedFile(@"C:\projects\New Project 1.wbproj");
        fs.SeedFile(@"C:\projects\New Project 2.wbproj");
        var svc = new ProjectsService(fs);

        var (name, candidate) = svc.AllocateDefaultProjectName(@"C:\projects", i => $"New Project {i}");

        name.Should().Be("New Project 3");
        candidate.Should().Be(@"C:\projects\New Project 3.wbproj");
    }

    [Fact]
    public void ProjectsService_AllocateUniqueProjectPath_AppendsSuffixAndSanitizes()
    {
        var fs = new FakeProjectFileSystem();
        fs.SeedFile(@"C:\projects\My_Song.wbproj");
        fs.SeedFile(@"C:\projects\My_Song_2.wbproj");
        var svc = new ProjectsService(fs);

        var path = svc.AllocateUniqueProjectPath(@"C:\projects", "My:Song", "Fallback", s => s.Replace(':', '_'));

        path.Should().Be(@"C:\projects\My_Song_3.wbproj");
    }

    [Fact]
    public void ProjectIoService_ShouldConfirmDiscard_HandlesCleanAndEmptyProjects()
    {
        ProjectIoService.ShouldConfirmDiscard(false, 5, @"C:\a.wbproj").Should().BeFalse();
        ProjectIoService.ShouldConfirmDiscard(true, 0, null).Should().BeFalse();
        ProjectIoService.ShouldConfirmDiscard(true, 1, null).Should().BeTrue();
        ProjectIoService.ShouldConfirmDiscard(true, 0, @"C:\a.wbproj").Should().BeTrue();
    }

    [Fact]
    public void ProjectIoService_ResolveTargetDirectory_PrefersActiveThenConfiguredThenDefault()
    {
        var fs = new FakeProjectFileSystem();
        fs.SeedDirectory(@"C:\active");
        fs.SeedDirectory(@"C:\configured");

        ProjectIoService.ResolveTargetDirectory(@"C:\active\song.wbproj", @"C:\configured", @"C:\app", fs)
            .Should().Be(@"C:\active");
        ProjectIoService.ResolveTargetDirectory(@"C:\missing\song.wbproj", @"C:\configured", @"C:\app", fs)
            .Should().Be(@"C:\configured");
        ProjectIoService.ResolveTargetDirectory(null, null, @"C:\app", fs)
            .Should().Be(@"C:\app\Projekte");
    }

    [Fact]
    public void ProjectIoService_EstimatePortableBytes_DeduplicatesSharedSources()
    {
        var project = new MultitrackProject();
        var doc = AudioDocument.FromSamples(new float[1000 * 2], 2, 44100, "shared.wav");
        var t1 = project.AddEmptyTrack();
        var t2 = project.AddEmptyTrack();
        t1.SetClip(doc, 0);
        t2.SetClip(doc, 0);

        ProjectIoService.EstimatePortableBytes(project).Should().Be(1000L * 2 * 4);
    }

    [Fact]
    public async Task ProjectIoService_SaveAsync_ReturnsSucceeded()
    {
        var called = false;
        var result = await ProjectIoService.SaveAsync(async ct =>
        {
            await Task.Yield();
            called = true;
        });

        called.Should().BeTrue();
        result.Status.Should().Be(ProjectIoStatus.Succeeded);
        result.Value.Should().BeTrue();
    }

    [Fact]
    public async Task ProjectIoService_OpenAsync_MapsCancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await ProjectIoService.OpenAsync<string>(ct =>
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult("ok");
        }, cts.Token);

        result.Status.Should().Be(ProjectIoStatus.Cancelled);
        result.Exception.Should().BeOfType<OperationCanceledException>();
    }

    [Fact]
    public async Task ProjectIoService_CreateAsync_MapsFailure()
    {
        var result = await ProjectIoService.CreateAsync(_ => throw new InvalidOperationException("disk full"));

        result.Status.Should().Be(ProjectIoStatus.Failed);
        result.ErrorMessage.Should().Be("disk full");
    }

    [Fact]
    public void MixdownService_IsSupportedExtension_ChecksAllowedFormats()
    {
        MixdownService.IsSupportedExtension(".wav").Should().BeTrue();
        MixdownService.IsSupportedExtension(".MP3").Should().BeTrue();
        MixdownService.IsSupportedExtension(".flac").Should().BeTrue();
        MixdownService.IsSupportedExtension(".ogg").Should().BeTrue();
        MixdownService.IsSupportedExtension(".opus").Should().BeTrue();
        MixdownService.IsSupportedExtension(".avi").Should().BeFalse();
    }

    [Fact]
    public async Task MixdownService_RenderInMemoryAsync_ReturnsSamples()
    {
        var expected = new[] { 0.1f, -0.2f };
        var result = await MixdownService.RenderInMemoryAsync(() => expected);

        result.Status.Should().Be(MixdownStatus.Succeeded);
        result.Value.Should().Equal(expected);
        result.FormatLabel.Should().Be("WAV");
    }

    [Fact]
    public async Task MixdownService_RenderInMemoryAsync_CapturesCleanupError()
    {
        var result = await MixdownService.RenderInMemoryAsync(() =>
        {
            var ex = new IOException("render boom");
            ex.Data["MixdownCleanupError"] = "temp locked";
            throw ex;
        });

        result.Status.Should().Be(MixdownStatus.Failed);
        result.ErrorMessage.Should().Be("render boom");
        result.CleanupError.Should().Be("temp locked");
    }

    [Fact]
    public async Task MixdownService_RenderStreamingAsync_RejectsUnsupportedFormat()
    {
        var fs = new FakeProjectFileSystem();
        var svc = new MixdownService(fs, () => @"C:\temp");

        var result = await svc.RenderStreamingAsync(
            @"C:\out\mix.avi",
            (_, _, _) => Task.CompletedTask,
            null,
            null);

        result.Status.Should().Be(MixdownStatus.UnsupportedFormat);
        result.FormatLabel.Should().Be("AVI");
    }

    [Fact]
    public async Task MixdownService_RenderStreamingAsync_CleansTempWavForCompressedFormat()
    {
        var fs = new FakeProjectFileSystem();
        var svc = new MixdownService(fs, () => @"C:\temp");
        string? tempPathUsed = null;
        string? encodedDest = null;

        var result = await svc.RenderStreamingAsync(
            @"C:\out\mix.mp3",
            (wavePath, _, prog) =>
            {
                tempPathUsed = wavePath;
                fs.SeedFile(wavePath);
                prog?.Report(1.0);
                return Task.CompletedTask;
            },
            (wavePath, dest, ext, _) =>
            {
                ext.Should().Be(".mp3");
                encodedDest = dest;
                return Task.CompletedTask;
            },
            null);

        result.Status.Should().Be(MixdownStatus.Succeeded);
        result.FormatLabel.Should().Be("MP3");
        encodedDest.Should().Be(@"C:\out\mix.mp3");
        tempPathUsed.Should().NotBeNull();
        fs.DeletedFiles.Should().Contain(Path.GetFullPath(tempPathUsed!));
    }

    [Fact]
    public async Task MixdownService_RenderStreamingAsync_TracesTempDeleteFailureInsteadOfThrowing()
    {
        var fs = new FakeProjectFileSystem { ThrowOnDelete = true };
        var traced = new List<string>();
        var svc = new MixdownService(fs, () => @"C:\temp", (_, ctx) => traced.Add(ctx));

        var result = await svc.RenderStreamingAsync(
            @"C:\out\mix.flac",
            (wavePath, _, _) => { fs.SeedFile(wavePath); return Task.CompletedTask; },
            (_, _, _, _) => Task.CompletedTask,
            null);

        result.Status.Should().Be(MixdownStatus.Succeeded);
        traced.Should().ContainSingle("MixdownService.DeleteTempWav");
    }

    [Fact]
    public async Task MixdownService_RenderStreamingAsync_MapsCancellation()
    {
        var fs = new FakeProjectFileSystem();
        var svc = new MixdownService(fs, () => @"C:\temp");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await svc.RenderStreamingAsync(
            @"C:\out\mix.wav",
            (_, ct, _) => { ct.ThrowIfCancellationRequested(); return Task.CompletedTask; },
            null,
            null,
            cts.Token);

        result.Status.Should().Be(MixdownStatus.Cancelled);
    }
}
