using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace WellenEditor;

public partial class MainWindow
{
    private void SampleLibrary_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SampleLibraryWindow(this, appSettings.SampleLibrary ?? new());
        if (dialog.ShowDialog() != true) return;
        var previous = appSettings.SampleLibrary ?? new();
        try { appSettings.SampleLibrary = dialog.Result; appSettings.Save(); HintText.Content = UiLocalization.T("Samplebibliothek gespeichert.", "Sample Library settings saved."); }
        catch (Exception ex) { appSettings.SampleLibrary = previous; AppDialog.ShowWarning(this, ex.Message, UiLocalization.T("Samplebibliothek", "Sample Library")); }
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
            ? UiLocalization.T($"In Samplebibliothek gespeichert: {saved}", $"Saved to Sample Library: {saved}")
            : UiLocalization.T($"In Samplebibliothek gespeichert ({saved}) · Hinweis: {errors}", $"Saved to Sample Library ({saved}) · Note: {errors}");
    }
}
