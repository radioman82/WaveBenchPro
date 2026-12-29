using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class ErrorHandlingTests
{
    private static string RepoRoot =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void NoEmptyUntypedCatchBlocksInCoreDirectories()
    {
        // Only specifically typed expected exceptions (IOException, UnauthorizedAccessException,
        // OperationCanceledException, ArgumentException, JsonException, FileNotFoundException,
        // DirectoryNotFoundException, InvalidOperationException) may use an empty body.
        // Untyped `catch { }` and `catch (Exception ...) { }` in Vst/, Ui/, Mcp/, and Audio/
        // must call AppDialog.TraceCatch(...).
        var emptyUntypedCatch = new Regex(@"catch\s*(\(\s*Exception(?:\s+\w+)?\s*\))?\s*\{\s*\}", RegexOptions.Compiled);
        var dirs = new[] { "Vst", "Ui", "Mcp", "Audio" };

        var violations = dirs
            .SelectMany(d => Directory.GetFiles(Path.Combine(RepoRoot, d), "*.cs", SearchOption.TopDirectoryOnly))
            .SelectMany(f => File.ReadAllLines(f)
                .Select((line, idx) => new { File = Path.GetRelativePath(RepoRoot, f), Line = idx + 1, Text = line })
                .Where(x => !x.Text.TrimStart().StartsWith("//", StringComparison.Ordinal)
                         && emptyUntypedCatch.IsMatch(x.Text)))
            .ToList();

        violations.Should().BeEmpty(
            "unexpected exceptions in Vst/, Ui/, Mcp/, and Audio/ must log via AppDialog.TraceCatch(ex, context) instead of empty catch blocks");
    }
}
