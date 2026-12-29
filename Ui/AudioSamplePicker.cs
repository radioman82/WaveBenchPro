using System.IO;
using Microsoft.Win32;

namespace WaveBenchPro;

internal static class AudioSamplePicker
{
    internal static OpenFileDialog Create(AppSettings settings)
    {
        var dialog = new OpenFileDialog
        {
            Title = UiLocalization.GetResource("AudioSamplePicker_InsertAudioSamplesInto"),
            Multiselect = true,
#if BETA_PROFILE && !COMPRESSED_AUDIO
            Filter = UiLocalization.GetResource("AudioSamplePicker_WAVSamplesWav"),
#else
            Filter = UiLocalization.GetResource("AudioSamplePicker_AudioSamplesWavFlac"),
#endif
        };
        var directories = new[] { settings.SamplesDirectory, settings.WavesDirectory, settings.LastOpenedAudioDirectory }
            .Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (directories.Length > 0) dialog.InitialDirectory = directories[0];
        foreach (var directory in directories)
            dialog.CustomPlaces.Add(new FileDialogCustomPlace(Path.GetFullPath(directory)));
        return dialog;
    }
}