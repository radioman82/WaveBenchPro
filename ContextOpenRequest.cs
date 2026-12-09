using System.IO;

namespace WellenEditor;

/// <summary>One file-type decision for dialogs, recent files and Explorer drops.</summary>
internal sealed record ContextOpenRequest(string[] Files, bool IsProject)
{
    internal static ContextOpenRequest Create(IEnumerable<string> paths)
    {
        var files = paths.Select(Path.GetFullPath).ToArray();
        if (files.Length == 0) throw new ArgumentException("Keine Datei ausgewählt.");
        var projects = files.Count(path => Path.GetExtension(path).Equals(".wbproj", StringComparison.OrdinalIgnoreCase));
        if (projects > 0 && (projects != 1 || files.Length != 1))
            throw new InvalidOperationException("Bitte ein Projekt einzeln öffnen; Audiodateien können gemeinsam eingefügt werden.");
        return new(files, projects == 1);
    }
}
