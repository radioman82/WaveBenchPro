using System.IO;
using Microsoft.Win32;

namespace WellenEditor;

internal static class AudioSamplePicker
{
    internal static OpenFileDialog Create(AppSettings settings)
    {
        var dialog = new OpenFileDialog
        {
            Title = UiLocalization.T("Audiosamples in die Spur einfügen", "Insert Audio Samples into Track"),
            Multiselect = true,
#if BETA_PROFILE && !COMPRESSED_AUDIO
            Filter = UiLocalization.T("WAV-Samples|*.wav", "WAV Samples|*.wav"),
#else
            Filter = UiLocalization.T("Audiosamples|*.wav;*.flac;*.mp3;*.ogg;*.opus;*.m4a;*.aac;*.wma", "Audio Samples|*.wav;*.flac;*.mp3;*.ogg;*.opus;*.m4a;*.aac;*.wma"),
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