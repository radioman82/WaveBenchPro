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
        // Untyped `catch { }` and `catch (Exception ...) { }` (including multi-line or comment-only
        // bodies) across the entire app codebase (root, Vst/, Ui/, Mcp/, Audio/, Project/, WaveBench.Mcp/)
        // must log via AppDialog.TraceCatch(...) or stderr diagnostics.
        var emptyUntypedCatch = new Regex(
            @"\bcatch\s*(?:\(\s*Exception(?:\s+\w+)?\s*\))?\s*\{(?:\s|//[^\n]*|/\*.*?\*/)*\}",
            RegexOptions.Compiled | RegexOptions.Singleline);

        var dirs = new[] { "Core", "Vst", "Ui", "Mcp", "Audio", "Project", "WaveBench.Mcp" };
        var files = Directory.GetFiles(RepoRoot, "*.cs", SearchOption.TopDirectoryOnly)
            .Concat(dirs.SelectMany(d => Directory.GetFiles(Path.Combine(RepoRoot, d), "*.cs", SearchOption.AllDirectories)))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));

        var violations = files
            .SelectMany(f =>
            {
                var content = File.ReadAllText(f);
                return emptyUntypedCatch.Matches(content)
                    .Cast<Match>()
                    .Select(m => new
                    {
                        File = Path.GetRelativePath(RepoRoot, f),
                        Line = content.Take(m.Index).Count(c => c == '\n') + 1,
                        Text = Regex.Replace(m.Value, @"\s+", " ")
                    });
            })
            .ToList();

        violations.Should().BeEmpty(
            "unexpected exceptions across the app codebase must log via AppDialog.TraceCatch(ex, context) or specific diagnostics instead of empty/comment-only catch blocks");
    }

    [Theory]
    [InlineData("try { Foo(); } catch { }")]
    [InlineData("try { Foo(); } catch (Exception) { /* silent */ }")]
    [InlineData("try { Foo(); } catch (Exception ex)\n{\n    // ignore\n}")]
    public void EmptyCatchPattern_DetectsViolations(string snippet)
    {
        var emptyUntypedCatch = new Regex(
            @"\bcatch\s*(?:\(\s*Exception(?:\s+\w+)?\s*\))?\s*\{(?:\s|//[^\n]*|/\*.*?\*/)*\}",
            RegexOptions.Compiled | RegexOptions.Singleline);
        emptyUntypedCatch.IsMatch(snippet).Should().BeTrue();
    }
}
