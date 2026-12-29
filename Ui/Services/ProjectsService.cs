using System.IO;

namespace WaveBenchPro;

internal interface IProjectFileSystem
{
    bool FileExists(string path);
    bool DirectoryExists(string path);
    string[] ReadAllLines(string path);
    void WriteAllLines(string path, IEnumerable<string> lines);
    void CreateDirectory(string path);
    IEnumerable<string> EnumerateFiles(string directory, string searchPattern);
    DateTime GetLastWriteTimeUtc(string path);
    void DeleteFile(string path);
}

internal interface IServiceClock
{
    DateTime UtcNow { get; }
}

internal sealed class PhysicalProjectFileSystem : IProjectFileSystem
{
    public bool FileExists(string path) => File.Exists(path);
    public bool DirectoryExists(string path) => Directory.Exists(path);
    public string[] ReadAllLines(string path) => File.ReadAllLines(path);
    public void WriteAllLines(string path, IEnumerable<string> lines) => File.WriteAllLines(path, lines);
    public void CreateDirectory(string path) => Directory.CreateDirectory(path);
    public IEnumerable<string> EnumerateFiles(string directory, string searchPattern) =>
        Directory.EnumerateFiles(directory, searchPattern, SearchOption.TopDirectoryOnly);
    public DateTime GetLastWriteTimeUtc(string path) => File.GetLastWriteTimeUtc(path);
    public void DeleteFile(string path) => File.Delete(path);
}

internal sealed class SystemServiceClock : IServiceClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}

internal sealed record ProjectListEntry(string FullPath, string DisplayName, bool IsActiveInTrackView);

/// <summary>Manages recent project/audio history and project list resolution without UI coupling.</summary>
internal sealed class ProjectsService
{
    private readonly IProjectFileSystem fileSystem;
    private readonly IServiceClock clock;
    private readonly Action<Exception, string>? traceCatch;

    internal ProjectsService(
        IProjectFileSystem? fileSystem = null,
        IServiceClock? clock = null,
        Action<Exception, string>? traceCatch = null)
    {
        this.fileSystem = fileSystem ?? new PhysicalProjectFileSystem();
        this.clock = clock ?? new SystemServiceClock();
        this.traceCatch = traceCatch ?? AppDialog.TraceCatch;
    }

    internal DateTime NowUtc => clock.UtcNow;

    internal void RecordRecentEntry(string storePath, string? path, int maxEntries = 10)
    {
        if (string.IsNullOrWhiteSpace(path) || !fileSystem.FileExists(path)) return;
        try
        {
            var full = Path.GetFullPath(path);
            var list = new List<string> { full };
            if (fileSystem.FileExists(storePath))
            {
                foreach (var line in fileSystem.ReadAllLines(storePath))
                {
                    if (!string.IsNullOrWhiteSpace(line)
                        && !list.Contains(line, StringComparer.OrdinalIgnoreCase)
                        && fileSystem.FileExists(line))
                    {
                        list.Add(line);
                    }
                }
            }
            var dir = Path.GetDirectoryName(storePath);
            if (!string.IsNullOrWhiteSpace(dir)) fileSystem.CreateDirectory(dir);
            fileSystem.WriteAllLines(storePath, list.Take(Math.Max(1, maxEntries)));
        }
        catch (Exception ex)
        {
            traceCatch?.Invoke(ex, "ProjectsService.RecordRecentEntry");
        }
    }

    internal IReadOnlyList<string> GetRecentEntries(string storePath, int maxCount, Func<string, bool>? isHidden = null)
    {
        if (!fileSystem.FileExists(storePath) || maxCount <= 0) return Array.Empty<string>();
        try
        {
            var results = new List<string>();
            foreach (var line in fileSystem.ReadAllLines(storePath))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (!fileSystem.FileExists(line)) continue;
                if (isHidden?.Invoke(line) == true) continue;
                results.Add(line);
                if (results.Count >= maxCount) break;
            }
            return results;
        }
        catch (Exception ex)
        {
            traceCatch?.Invoke(ex, "ProjectsService.GetRecentEntries");
            return Array.Empty<string>();
        }
    }

    internal IReadOnlyList<ProjectListEntry> BuildProjectList(
        IEnumerable<string> sessionPaths,
        string? activeProjectPath,
        Func<string, bool> isHidden,
        bool includeScannedDirectories,
        IEnumerable<string> searchDirectories)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items = new List<ProjectListEntry>();

        void AddFile(string file)
        {
            try
            {
                var full = Path.GetFullPath(file);
                if (!fileSystem.FileExists(full) || isHidden(full) || !seen.Add(full)) return;
                var name = Path.GetFileNameWithoutExtension(full);
                var isActive = !string.IsNullOrWhiteSpace(activeProjectPath)
                    && string.Equals(full, Path.GetFullPath(activeProjectPath), StringComparison.OrdinalIgnoreCase);
                items.Add(new ProjectListEntry(full, name, isActive));
            }
            catch (Exception ex)
            {
                traceCatch?.Invoke(ex, "ProjectsService.AddFile");
            }
        }

        foreach (var path in sessionPaths)
            AddFile(path);
        if (!string.IsNullOrWhiteSpace(activeProjectPath))
            AddFile(activeProjectPath);

        if (includeScannedDirectories)
        {
            foreach (var dir in searchDirectories.Where(d => !string.IsNullOrWhiteSpace(d)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!fileSystem.DirectoryExists(dir)) continue;
                try
                {
                    foreach (var file in fileSystem.EnumerateFiles(dir, "*.wbproj")
                        .OrderByDescending(fileSystem.GetLastWriteTimeUtc))
                    {
                        AddFile(file);
                    }
                }
                catch (Exception ex)
                {
                    traceCatch?.Invoke(ex, "ProjectsService.EnumerateDir");
                }
            }
        }

        return items;
    }

    internal (string DefaultName, string CandidatePath) AllocateDefaultProjectName(
        string targetDirectory,
        Func<int, string> formatName)
    {
        var index = 1;
        string defaultName;
        string candidatePath;
        do
        {
            defaultName = formatName(index++);
            candidatePath = Path.Combine(targetDirectory, defaultName + ".wbproj");
        }
        while (fileSystem.FileExists(candidatePath));

        return (defaultName, candidatePath);
    }

    internal string AllocateUniqueProjectPath(
        string targetDirectory,
        string? requestedName,
        string fallbackName,
        Func<string, string> sanitizeFileName)
    {
        var projectName = string.IsNullOrWhiteSpace(requestedName) ? fallbackName : requestedName.Trim();
        var fileBase = sanitizeFileName(projectName);
        if (string.IsNullOrWhiteSpace(fileBase)) fileBase = sanitizeFileName(fallbackName);
        var path = Path.Combine(targetDirectory, fileBase + ".wbproj");
        var suffix = 2;
        while (fileSystem.FileExists(path))
            path = Path.Combine(targetDirectory, $"{fileBase}_{suffix++}.wbproj");
        return path;
    }
}
