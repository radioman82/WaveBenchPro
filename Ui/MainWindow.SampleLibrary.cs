using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace WaveBenchPro;

public partial class MainWindow
{
    private void SampleLibrary_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SampleLibraryWindow(this, appSettings.SampleLibrary ?? new());
        if (dialog.ShowDialog() != true) return;
        var previous = appSettings.SampleLibrary ?? new();
        try { appSettings.SampleLibrary = dialog.Result; appSettings.Save(); HintText.Content = UiLocalization.GetResource("MainWindowSample_SampleLibrarySettingsSaved"); }
        catch (Exception ex) { appSettings.SampleLibrary = previous; AppDialog.ShowWarning(this, ex.Message, UiLocalization.GetResource("MainWindowSample_SampleLibrary")); }
    }

    internal void AddLibraryPlaces(CommonItemDialog dialog)
    {
        var library = appSettings.SampleLibrary;
        if (library?.Enabled != true) return;
        foreach (var path in new[] { library.LocalPath, library.SyncPath }.Distinct(StringComparer.OrdinalIgnoreCase))
            if (!string.IsNullOrWhiteSpace(path))
                try { dialog.CustomPlaces.Add(new FileDialogCustomPlace(Path.GetFullPath(path))); } catch (ArgumentException) { }
    }

    private async Task<string> SaveToLibraryAsync(string path, SampleFactoryManifestEntry? factory = null)
    {
        var library = new SampleLibrary(appSettings.SampleLibrary ?? new());
        var result = await RunProjectIoAsync(token => Task.Run(() => library.SaveAsync(path,
            category: factory?.Role ?? "unknown", styles: factory is null ? [] : [factory.Style],
            bpm: factory?.Bpm, key: factory?.Key, origin: factory?.InstrumentName ?? "export",
            source: factory is null ? null : System.Text.Json.JsonSerializer.SerializeToElement(factory), token: token), token));
        var saved = result.Targets.FirstOrDefault(t => t.Path is not null)?.Path ?? result.RecoveryPath;
        var errors = string.Join("; ", result.Targets.Where(t => t.Error is not null).Select(t => $"{t.Root}: {t.Error}"));
        return string.IsNullOrEmpty(errors)
            ? UiLocalization.Format("MainWindowSample_SavedSampleLibrary", saved)
            : UiLocalization.Format("MainWindowSample_SavedSampleLibraryNote", saved, errors);
    }
}