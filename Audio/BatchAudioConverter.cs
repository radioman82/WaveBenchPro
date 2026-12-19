using System.IO;

namespace WellenEditor;

public sealed record BatchConvertOptions(
    string OutputDirectory,
    string TargetFormat = ".wav",
    int? TargetSampleRate = null,
    int WaveBitsPerSample = 32,
    bool Normalize = false,
    bool RemoveDcOffset = false);

public sealed record BatchConvertResult(
    int Succeeded,
    int Failed,
    IReadOnlyList<string> OutputFiles,
    IReadOnlyList<string> Errors);

/// <summary>Headless Stapelkonvertierung für Audiodateien mit optionalem Resampling, DC-Offset-Entfernung und Normalisierung.</summary>
public static class BatchAudioConverter
{
    public static async Task<BatchConvertResult> ConvertFilesAsync(
        IReadOnlyList<string> inputPaths,
        BatchConvertOptions options,
        IProgress<(int Done, int Total, string File)>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputPaths);
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.OutputDirectory))
            throw new ArgumentException("Zielordner fehlt.", nameof(options));

        var ext = options.TargetFormat.StartsWith('.') ? options.TargetFormat.ToLowerInvariant() : "." + options.TargetFormat.ToLowerInvariant();
        Directory.CreateDirectory(options.OutputDirectory);

        var outputs = new List<string>();
        var errors = new List<string>();
        var total = inputPaths.Count;

        for (var i = 0; i < total; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var input = inputPaths[i];
            var fileName = Path.GetFileName(input);
            progress?.Report((i, total, fileName));

            try
            {
                await Task.Run(() =>
                {
                    using var doc = AudioDocument.Load(input);
                    AudioDocument working = doc;
                    AudioDocument? resampledDoc = null;
                    try
                    {
                        if (options.TargetSampleRate is { } targetRate && targetRate != doc.SampleRate)
                        {
                            var resampled = AudioFormatConverter.Resample(doc.Samples, doc.Channels, doc.SampleRate, targetRate);
                            resampledDoc = AudioDocument.FromSamples(resampled, doc.Channels, targetRate, doc.DisplayName);
                            working = resampledDoc;
                        }
                        if (options.RemoveDcOffset) working.RemoveDcOffset(null);
                        if (options.Normalize) working.Normalize(null);

                        var baseName = Path.GetFileNameWithoutExtension(input);
                        var outPath = Path.Combine(options.OutputDirectory, baseName + ext);
                        if (string.Equals(Path.GetFullPath(outPath), Path.GetFullPath(input), StringComparison.OrdinalIgnoreCase))
                            outPath = Path.Combine(options.OutputDirectory, baseName + "_converted" + ext);

                        switch (ext)
                        {
                            case ".wav":
                                working.SaveAsWave(outPath, options.WaveBitsPerSample);
                                break;
#if !BETA_PROFILE || COMPRESSED_AUDIO
                            case ".flac":
                                working.SaveAsFlac(outPath);
                                break;
                            case ".ogg":
                                working.SaveAsOgg(outPath);
                                break;
                            case ".opus":
                                working.SaveAsOpus(outPath);
                                break;
                            case ".mp3":
                                working.SaveAsMp3(outPath);
                                break;
#endif
                            default:
                                throw new NotSupportedException($"Zielformat '{ext}' wird in diesem Build nicht unterstützt.");
                        }
                        outputs.Add(outPath);
                    }
                    finally
                    {
                        resampledDoc?.Dispose();
                    }
                }, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                errors.Add($"{fileName}: {ex.Message}");
            }
        }

        progress?.Report((total, total, "Fertig"));
        return new BatchConvertResult(outputs.Count, errors.Count, outputs, errors);
    }
}
