using System.IO;
using Microsoft.Win32;

namespace WellenEditor;

internal static class AudioSamplePicker
{
    internal static OpenFileDialog Create(AppSettings settings)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Audiosamples in die Spur einfügen", Multiselect = true,
#if BETA_PROFILE && !COMPRESSED_AUDIO
            Filter = "WAV-Samples|*.wav",
#else
            Filter = "Audiosamples|*.wav;*.flac;*.mp3;*.ogg;*.opus;*.m4a;*.aac;*.wma",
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
