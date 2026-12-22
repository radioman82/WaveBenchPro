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
    public SampleLibrarySettings SampleLibrary { get; set; } = new();
    public List<string> HiddenProjects { get; set; } = new();
    public bool VstBrowserVisible { get; set; } = true;
    public double VstBrowserWidth { get; set; } = 276;
    /// <summary>User-resized width of the left sidebar (Projects/Files); 0 = automatic default.</summary>
    public double LeftPanesWidth { get; set; }
    public bool ProjectsPaneVisible { get; set; } = true;
    public bool FilesPaneVisible { get; set; } = true;
    public bool DarkTheme { get; set; }
    public bool HideUnusedProjectFiles { get; set; } = true;
    public bool HideWelcomeOnStartup { get; set; }
    public string UiLanguage { get; set; } = "de";

    public bool IsProjectHidden(string path) => (HiddenProjects ?? new()).Contains(Path.GetFullPath(path), StringComparer.OrdinalIgnoreCase);
    public void HideProject(string path)
    {
        HiddenProjects ??= new();
        var full = Path.GetFullPath(path);
        if (!IsProjectHidden(full)) HiddenProjects.Add(full);
    }
    public void ShowProject(string path) => HiddenProjects?.RemoveAll(item => string.Equals(item, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));

    public static string DefaultFilePath =>
        Environment.GetEnvironmentVariable("WAVEBENCH_SETTINGS_PATH") is { Length: > 0 } custom
            ? Path.GetFullPath(custom)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WaveBenchPro", "settings.json");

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
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temp, JsonSerializer.Serialize(this, JsonOptions)); File.Move(temp, target, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
