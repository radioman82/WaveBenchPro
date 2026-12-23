using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using FluentAssertions;
using Xunit;

namespace WellenEditor.Tests;

public sealed class UiAsyncRunnerTests
{
    [Fact]
    public async Task RunSafeAsync_CapturesException_ReportsIt_AndRunsFinally()
    {
        string? reportedOp = null;
        Exception? reportedEx = null;
        var finallyCalled = false;
        var previous = UiAsyncRunner.ErrorReporter;
        UiAsyncRunner.ErrorReporter = (op, ex) =>
        {
            reportedOp = op;
            reportedEx = ex;
        };

        try
        {
            await UiAsyncRunner.RunSafeAsync(
                () => throw new InvalidOperationException("boom"),
                "TestOperation",
                finallyAction: () => finallyCalled = true);

            reportedOp.Should().Be("TestOperation");
            reportedEx.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Be("boom");
            finallyCalled.Should().BeTrue();
        }
        finally
        {
            UiAsyncRunner.ErrorReporter = previous;
        }
    }

    [Fact]
    public async Task RunSafeAsync_IgnoresOperationCanceledException_AndRunsFinally()
    {
        var reported = false;
        var finallyCalled = false;
        var previous = UiAsyncRunner.ErrorReporter;
        UiAsyncRunner.ErrorReporter = (_, _) => reported = true;

        try
        {
            await UiAsyncRunner.RunSafeAsync(
                () => throw new OperationCanceledException(),
                "CancelledOperation",
                finallyAction: () => finallyCalled = true);

            reported.Should().BeFalse();
            finallyCalled.Should().BeTrue();
        }
        finally
        {
            UiAsyncRunner.ErrorReporter = previous;
        }
    }

    [Fact]
    public async Task AsyncRelayCommand_PreventsReentrancy_AndRestoresCanExecuteAfterCompletion()
    {
        var tcs = new TaskCompletionSource();
        var runs = 0;
        var cmd = new AsyncRelayCommand(async () =>
        {
            runs++;
            await tcs.Task;
        }, "TestCommand");

        cmd.CanExecute(null).Should().BeTrue();
        cmd.Execute(null);
        cmd.CanExecute(null).Should().BeFalse();
        cmd.Execute(null);
        runs.Should().Be(1);

        tcs.SetResult();
        await Task.Delay(30);
        cmd.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public void AppCodebase_HasZeroAsyncVoidMethods()
    {
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var appDirs = new[] { "Audio", "Mcp", "Project", "Ui", "Vst" };
        var csFiles = Directory.GetFiles(repoRoot, "*.cs", SearchOption.TopDirectoryOnly)
            .Concat(appDirs.SelectMany(d => Directory.GetFiles(Path.Combine(repoRoot, d), "*.cs", SearchOption.AllDirectories)));

        var matches = csFiles
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .SelectMany(f => File.ReadAllLines(f)
                .Select((line, idx) => new { File = Path.GetRelativePath(repoRoot, f), Line = idx + 1, Text = line })
                .Where(x => !x.Text.TrimStart().StartsWith("//", StringComparison.Ordinal)
                         && Regex.IsMatch(x.Text, @"\basync\s+void\b")))
            .ToList();

        matches.Should().BeEmpty("all async UI handlers must use UiAsyncRunner or AsyncRelayCommand instead of async void");
    }
}
