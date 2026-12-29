using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

internal sealed class FakeDialogService : IDialogService
{
    public List<string> Infos { get; } = new();
    public List<string> Warnings { get; } = new();
    public List<string> Errors { get; } = new();
    public bool ConfirmResult { get; set; } = true;

    public void ShowInfo(string message, string? title = null) => Infos.Add(message);
    public void ShowWarning(string message, string? title = null) => Warnings.Add(message);
    public void ShowError(string message, string? title = null) => Errors.Add(message);
    public bool ConfirmYesNo(string message, string? title = null) => ConfirmResult;
}

public sealed class ProjectWorkspaceViewModelTests
{
    private static (ProjectWorkspaceViewModel Vm, FakeProjectFileSystem Fs, StatusReporter Status, FakeDialogService Dialogs) CreateVm()
    {
        var fs = new FakeProjectFileSystem();
        var svc = new ProjectsService(fs, new FakeServiceClock(new DateTime(2026, 12, 29, 16, 0, 0, DateTimeKind.Utc)));
        var status = new StatusReporter();
        var dialogs = new FakeDialogService();
        return (new ProjectWorkspaceViewModel(svc, status, dialogs), fs, status, dialogs);
    }

    [Fact]
    public void RefreshProjects_PopulatesCollectionSelectsActiveAndUpdatesFlags()
    {
        var (vm, fs, _, _) = CreateVm();
        var p1 = @"C:\proj\Alpha.wbproj";
        var p2 = @"C:\proj\Beta.wbproj";
        fs.SeedFile(p1);
        fs.SeedFile(p2);

        vm.IsEmpty.Should().BeTrue();
        vm.AddSessionProject(p1);
        vm.AddSessionProject(p2);
        vm.AddSessionProject(p1); // duplicate ignored

        vm.SessionProjectPaths.Should().HaveCount(2);
        vm.RefreshProjects(p2, _ => false, Array.Empty<string>());

        vm.HasProjects.Should().BeTrue();
        vm.IsEmpty.Should().BeFalse();
        vm.Projects.Should().HaveCount(2);
        vm.SelectedProject.Should().NotBeNull();
        vm.SelectedProject!.FullPath.Should().Be(Path.GetFullPath(p2));
    }

    [Fact]
    public void RenameSessionProject_ReplacesMatchingEntryCaseInsensitively()
    {
        var (vm, _, _, _) = CreateVm();
        vm.AddSessionProject(@"C:\proj\Old.wbproj");
        vm.RenameSessionProject(@"c:\proj\old.wbproj", @"C:\proj\New.wbproj");

        vm.SessionProjectPaths.Should().Equal(@"C:\proj\New.wbproj");
    }

    [Fact]
    public void RefreshRecent_FiltersHiddenAndMissingEntriesAndSetsHasRecentItems()
    {
        var (vm, fs, _, _) = CreateVm();
        fs.SeedFile(@"C:\proj\One.wbproj");
        fs.SeedFile(@"C:\proj\Two.wbproj");
        fs.SeedFile(@"C:\audio\Kick.wav");
        fs.SeedFile(@"C:\state\recent_projects.txt", new[] { @"C:\proj\One.wbproj", @"C:\proj\Missing.wbproj", @"C:\proj\Two.wbproj" });
        fs.SeedFile(@"C:\state\recent_files.txt", new[] { @"C:\audio\Kick.wav" });

        vm.RefreshRecent(@"C:\state\recent_projects.txt", @"C:\state\recent_files.txt", p => p.EndsWith("One.wbproj", StringComparison.OrdinalIgnoreCase));

        vm.RecentProjects.Should().Equal(@"C:\proj\Two.wbproj");
        vm.RecentFiles.Should().Equal(@"C:\audio\Kick.wav");
        vm.HasRecentItems.Should().BeTrue();
    }

    [Fact]
    public void RefreshProjectsCommand_ResetsScannedFlagAndReportsHint()
    {
        var (vm, _, status, _) = CreateVm();
        var refreshed = false;
        vm.ProjectsListScanned = true;
        vm.RefreshCompletedHint = "Updated";
        vm.RefreshRequested += () => refreshed = true;

        vm.RefreshProjectsCommand.Execute(null);

        vm.ProjectsListScanned.Should().BeFalse();
        refreshed.Should().BeTrue();
        status.HintText.Should().Be("Updated");
    }

    [Fact]
    public async Task RemoveProjectAsync_ShowsHintWhenNoTargetOrActiveProject()
    {
        var (vm, _, status, _) = CreateVm();
        var removed = await vm.RemoveProjectAsync(
            null, null, () => true, () => Task.FromResult(true), () => { }, _ => { },
            "Select project", "Removed", "Error: ");

        removed.Should().BeFalse();
        status.HintText.Should().Be("Select project");
    }

    [Fact]
    public async Task RemoveProjectAsync_ResetsActiveProjectAndHidesPathOnSuccess()
    {
        var (vm, _, status, dialogs) = CreateVm();
        var active = @"C:\proj\Active.wbproj";
        vm.AddSessionProject(active);
        var wasReset = false;
        string? hidden = null;

        var removed = await vm.RemoveProjectAsync(
            active, active, () => true, () => Task.FromResult(true),
            () => wasReset = true, p => hidden = p,
            "Select", "Removed", "Error: ");

        removed.Should().BeTrue();
        wasReset.Should().BeTrue();
        hidden.Should().Be(active);
        vm.SessionProjectPaths.Should().BeEmpty();
        status.HintText.Should().Be("Removed");
        dialogs.Errors.Should().BeEmpty();
    }

    [Fact]
    public async Task RemoveProjectAsync_CancelsWhenDiscardDeclined()
    {
        var (vm, _, _, _) = CreateVm();
        var active = @"C:\proj\Active.wbproj";
        vm.AddSessionProject(active);
        var wasReset = false;

        var removed = await vm.RemoveProjectAsync(
            active, active, () => true, () => Task.FromResult(false),
            () => wasReset = true, _ => { },
            "Select", "Removed", "Error: ");

        removed.Should().BeFalse();
        wasReset.Should().BeFalse();
        vm.SessionProjectPaths.Should().Contain(Path.GetFullPath(active));
    }

    [Fact]
    public async Task RemoveProjectAsync_RoutesExceptionToDialogService()
    {
        var (vm, _, _, dialogs) = CreateVm();
        var path = @"C:\proj\Broken.wbproj";
        vm.AddSessionProject(path);

        var removed = await vm.RemoveProjectAsync(
            path, null, () => true, () => Task.FromResult(true),
            () => { }, _ => throw new IOException("access denied"),
            "Select", "Removed", "Failed: ");

        removed.Should().BeFalse();
        dialogs.Errors.Should().ContainSingle("Failed: access denied");
    }
}
