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
