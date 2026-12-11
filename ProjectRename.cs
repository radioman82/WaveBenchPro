using System.IO;

namespace WellenEditor;

internal static class ProjectRename
{
    internal static string TargetPath(string path, string input)
    {
        var name = input.Trim();
        if (name.EndsWith(".wbproj", StringComparison.OrdinalIgnoreCase)) name = name[..^7].Trim();
        var stem = name.Split('.')[0];
        if (string.IsNullOrWhiteSpace(name) || name.EndsWith('.') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            new[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" }.Contains(stem, StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("Bitte einen gültigen Projektnamen ohne Pfad oder Sonderzeichen eingeben.");
        return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, name + ".wbproj");
    }
}
