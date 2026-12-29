using System.IO;

namespace WaveBenchPro;

internal enum MixdownStatus
{
    Succeeded,
    Cancelled,
    Failed,
    MediaIssues,
    UnsupportedFormat
}

internal sealed record MixdownResult<T>(
    MixdownStatus Status,
    T? Value = default,
    string? FormatLabel = null,
    string? ErrorMessage = null,
    string? CleanupError = null);

/// <summary>Executes in-memory and streaming mixdowns with cancellation and temp-file cleanup, returning status DTOs.</summary>
internal sealed class MixdownService
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".wav", ".mp3", ".flac", ".ogg", ".opus"
    };

    private readonly IProjectFileSystem fileSystem;
    private readonly Func<string> tempDirectoryProvider;
    private readonly Action<Exception, string>? traceCatch;

    internal MixdownService(
        IProjectFileSystem? fileSystem = null,
        Func<string>? tempDirectoryProvider = null,
        Action<Exception, string>? traceCatch = null)
    {
        this.fileSystem = fileSystem ?? new PhysicalProjectFileSystem();
        this.tempDirectoryProvider = tempDirectoryProvider ?? Path.GetTempPath;
        this.traceCatch = traceCatch ?? AppDialog.TraceCatch;
    }

    internal static bool IsSupportedExtension(string extension) =>
        SupportedExtensions.Contains(extension);

    internal static async Task<MixdownResult<float[]>> RenderInMemoryAsync(
        Func<float[]> renderOperation,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var samples = await Task.Run(renderOperation, cancellationToken).ConfigureAwait(false);
            return new MixdownResult<float[]>(MixdownStatus.Succeeded, Value: samples, FormatLabel: "WAV");
        }
        catch (OperationCanceledException ex)
        {
            return new MixdownResult<float[]>(
                MixdownStatus.Cancelled,
                ErrorMessage: ex.Message,
                CleanupError: ex.Data["MixdownCleanupError"] as string);
        }
        catch (Exception ex)
        {
            return new MixdownResult<float[]>(
                MixdownStatus.Failed,
                ErrorMessage: ex.Message,
                CleanupError: ex.Data["MixdownCleanupError"] as string);
        }
    }

    internal async Task<MixdownResult<string>> RenderStreamingAsync(
        string targetPath,
        Func<string, CancellationToken, IProgress<double>?, Task> writeWaveAsync,
        Func<string, string, string, CancellationToken, Task>? encodeFromWaveAsync,
        IProgress<double>? progress,
        CancellationToken cancellationToken = default)
    {
        var ext = Path.GetExtension(targetPath).ToLowerInvariant();
        if (!IsSupportedExtension(ext))
        {
            return new MixdownResult<string>(
                MixdownStatus.UnsupportedFormat,
                FormatLabel: ext.TrimStart('.').ToUpperInvariant(),
                ErrorMessage: $"Format '{ext}' is not supported.");
        }

        var isWav = ext == ".wav";
        var writePath = isWav
            ? targetPath
            : Path.Combine(tempDirectoryProvider(), $"wb-mixdown-{Guid.NewGuid():N}.wav");

        try
        {
            await writeWaveAsync(writePath, cancellationToken, progress).ConfigureAwait(false);
            if (!isWav)
            {
                if (encodeFromWaveAsync is null)
                    throw new NotSupportedException($"No encoder configured for format '{ext}'.");
                await encodeFromWaveAsync(writePath, targetPath, ext, cancellationToken).ConfigureAwait(false);
            }

            return new MixdownResult<string>(
                MixdownStatus.Succeeded,
                Value: targetPath,
                FormatLabel: ext.TrimStart('.').ToUpperInvariant());
        }
        catch (OperationCanceledException ex)
        {
            return new MixdownResult<string>(
                MixdownStatus.Cancelled,
                FormatLabel: ext.TrimStart('.').ToUpperInvariant(),
                ErrorMessage: ex.Message,
                CleanupError: ex.Data["MixdownCleanupError"] as string);
        }
        catch (Exception ex)
        {
            return new MixdownResult<string>(
                MixdownStatus.Failed,
                FormatLabel: ext.TrimStart('.').ToUpperInvariant(),
                ErrorMessage: ex.Message,
                CleanupError: ex.Data["MixdownCleanupError"] as string);
        }
        finally
        {
            if (!isWav)
            {
                try
                {
                    if (fileSystem.FileExists(writePath))
                        fileSystem.DeleteFile(writePath);
                }
                catch (Exception cleanupEx) when (cleanupEx is IOException or UnauthorizedAccessException)
                {
                    traceCatch?.Invoke(cleanupEx, "MixdownService.DeleteTempWav");
                }
            }
        }
    }
}
