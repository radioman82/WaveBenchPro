using System.IO;
using System.Text.Json;

namespace WellenEditor;

/// <summary>Persistente Benutzer-Einstellungen für Standardordner (Projekte, Samplequellen, Wave-Dateien).</summary>
public sealed class AppSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string ProjectsDirectory { get; set; } = "";
    public string SamplesDirectory { get; set; } = "";
    public string WavesDirectory { get; set; } = "";
    public string LastOpenedAudioDirectory { get; set; } = "";
    public string LastOpenedProjectDirectory { get; set; } = "";
    public List<string> HiddenProjects { get; set; } = new();
    public List<string> ProjectLibrary { get; set; } = new();

    public bool IsProjectHidden(string path) => (HiddenProjects ?? new()).Contains(Path.GetFullPath(path), StringComparer.OrdinalIgnoreCase);
    public void HideProject(string path)
    {
        HiddenProjects ??= new();
        var full = Path.GetFullPath(path);
        if (!IsProjectHidden(full)) HiddenProjects.Add(full);
    }
    public void ShowProject(string path) => HiddenProjects?.RemoveAll(item => string.Equals(item, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));
    public void AddProjects(IEnumerable<string> paths)
    {
        ProjectLibrary ??= new();
        foreach (var path in paths)
        {
            var full = Path.GetFullPath(path);
            if (!ProjectLibrary.Contains(full, StringComparer.OrdinalIgnoreCase)) ProjectLibrary.Add(full);
            ShowProject(full);
        }
    }
    public void RemoveProject(string path) => ProjectLibrary?.RemoveAll(item => string.Equals(item, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));
    public void RenameProjectPath(string oldPath, string newPath)
    {
        var oldFull = Path.GetFullPath(oldPath);
        var newFull = Path.GetFullPath(newPath);
        ProjectLibrary ??= new();
        for (var index = 0; index < ProjectLibrary.Count; index++)
            if (string.Equals(ProjectLibrary[index], oldFull, StringComparison.OrdinalIgnoreCase)) ProjectLibrary[index] = newFull;
        ShowProject(oldFull);
        ShowProject(newFull);
    }

    public static string DefaultFilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WaveBenchPro", "settings.json");

    public static AppSettings Load(string? path = null)
    {
        var target = path ?? DefaultFilePath;
        try
        {
            if (!File.Exists(target)) return new AppSettings();
            var json = File.ReadAllText(target);
            return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(string? path = null)
    {
        var target = path ?? DefaultFilePath;
        var dir = Path.GetDirectoryName(target);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(target, JsonSerializer.Serialize(this, JsonOptions));
    }
}
