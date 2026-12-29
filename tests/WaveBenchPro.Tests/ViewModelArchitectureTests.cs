using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class ViewModelArchitectureTests
{
    private static string RepoRoot =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void MvvmAndViewModelFiles_HaveNoWpfControlOrWindowDependencies()
    {
        var dirs = new[]
        {
            Path.Combine(RepoRoot, "Ui", "Mvvm"),
            Path.Combine(RepoRoot, "Ui", "ViewModels")
        };

        var files = dirs
            .Where(Directory.Exists)
            .SelectMany(d => Directory.GetFiles(d, "*.cs", SearchOption.AllDirectories))
            .ToList();

        files.Should().NotBeEmpty();

        var forbidden = new Regex(
            @"\b(System\.Windows\.Controls|System\.Windows\.Media|MessageBox|OpenFileDialog|SaveFileDialog|Dispatcher|MainWindow|AppDialog)\b",
            RegexOptions.Compiled);

        var violations = files
            .SelectMany(f => File.ReadAllLines(f)
                .Select((line, idx) => new { File = Path.GetRelativePath(RepoRoot, f), Line = idx + 1, Text = line })
                .Where(x => !x.Text.TrimStart().StartsWith("//", StringComparison.Ordinal)
                         && forbidden.IsMatch(x.Text)))
            .ToList();

        violations.Should().BeEmpty(
            "MVVM infrastructure and ViewModels must remain free of WPF controls, dialogs, Dispatcher, and MainWindow references");
    }

    [Fact]
    public void McpCodebase_HasNoDirectMainWindowOrDispatcherReferences()
    {
        var mcpDir = Path.Combine(RepoRoot, "Mcp");
        var files = Directory.GetFiles(mcpDir, "*.cs", SearchOption.AllDirectories);
        files.Should().NotBeEmpty();

        var forbidden = new Regex(@"\b(_mainWindow|MainWindow|Dispatcher)\b", RegexOptions.Compiled);
        var violations = files
            .SelectMany(f => File.ReadAllLines(f)
                .Select((line, idx) => new { File = Path.GetRelativePath(RepoRoot, f), Line = idx + 1, Text = line })
                .Where(x => !x.Text.TrimStart().StartsWith("//", StringComparison.Ordinal)
                         && forbidden.IsMatch(x.Text)))
            .ToList();

        violations.Should().BeEmpty(
            "MCP tools must communicate with the UI through IProjectSession instead of referencing MainWindow or Dispatcher directly");
    }

    [Fact]
    public void McpCodebase_HasNoDirectProjectClipOrTrackMutations()
    {
        var mcpDir = Path.Combine(RepoRoot, "Mcp");
        var files = Directory.GetFiles(mcpDir, "*.cs", SearchOption.AllDirectories);
        var forbidden = new Regex(@"\.(PutClipOnBeat|SetClip|AddEmptyTrack)\s*\(", RegexOptions.Compiled);
        var violations = files
            .SelectMany(f => File.ReadAllLines(f)
                .Select((line, idx) => new { File = Path.GetRelativePath(RepoRoot, f), Line = idx + 1, Text = line })
                .Where(x => !x.Text.TrimStart().StartsWith("//", StringComparison.Ordinal)
                         && forbidden.IsMatch(x.Text)))
            .ToList();

        violations.Should().BeEmpty(
            "all MCP project/track/clip mutations must go through ProjectWorkspace.ExecuteProject for validation, rollback, and undo/redo");
    }
}
