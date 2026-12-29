using System.IO;

namespace WaveBenchPro;

internal enum ProjectIoStatus
{
    Succeeded,
    Cancelled,
    Failed
}

internal sealed record ProjectIoResult<T>(
    ProjectIoStatus Status,
    T? Value = default,
    string? ErrorMessage = null,
    Exception? Exception = null);

/// <summary>Coordinates async project I/O operations and returns structured results instead of showing dialogs.</summary>
internal sealed class ProjectIoService
{
    private readonly IServiceClock clock;

    internal ProjectIoService(IServiceClock? clock = null)
    {
        this.clock = clock ?? new SystemServiceClock();
    }

    internal DateTime NowUtc => clock.UtcNow;

    internal static bool ShouldConfirmDiscard(bool isDirty, int trackCount, string? projectPath) =>
        isDirty && (trackCount > 0 || projectPath is not null);

    internal static long EstimatePortableBytes(MultitrackProject project) =>
        project.Tracks
            .SelectMany(track => track.Clips)
            .Select(clip => clip.Source)
            .Distinct()
            .Sum(source => checked(source.FrameCount * (long)source.Channels * 4));

    internal static string ResolveTargetDirectory(
        string? activeProjectPath,
        string? configuredProjectsDirectory,
        string appBaseDirectory,
        IProjectFileSystem fileSystem)
    {
        if (!string.IsNullOrWhiteSpace(activeProjectPath))
        {
            var activeDir = Path.GetDirectoryName(activeProjectPath);
            if (!string.IsNullOrWhiteSpace(activeDir) && fileSystem.DirectoryExists(activeDir))
                return activeDir;
        }
        return !string.IsNullOrWhiteSpace(configuredProjectsDirectory)
            ? configuredProjectsDirectory
            : Path.Combine(appBaseDirectory, "Projekte");
    }

    internal static async Task<ProjectIoResult<T>> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var value = await operation(cancellationToken).ConfigureAwait(false);
            return new ProjectIoResult<T>(ProjectIoStatus.Succeeded, Value: value);
        }
        catch (OperationCanceledException ex)
        {
            return new ProjectIoResult<T>(ProjectIoStatus.Cancelled, ErrorMessage: ex.Message, Exception: ex);
        }
        catch (Exception ex)
        {
            return new ProjectIoResult<T>(ProjectIoStatus.Failed, ErrorMessage: ex.Message, Exception: ex);
        }
    }

    internal static async Task<ProjectIoResult<bool>> SaveAsync(
        Func<CancellationToken, Task> saveOperation,
        CancellationToken cancellationToken = default)
    {
        return await ExecuteAsync(async ct =>
        {
            await saveOperation(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<ProjectIoResult<T>> OpenAsync<T>(
        Func<CancellationToken, Task<T>> openOperation,
        CancellationToken cancellationToken = default)
    {
        return await ExecuteAsync(openOperation, cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<ProjectIoResult<bool>> CreateAsync(
        Func<CancellationToken, Task> createOperation,
        CancellationToken cancellationToken = default)
    {
        return await ExecuteAsync(async ct =>
        {
            await createOperation(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
    }
}
