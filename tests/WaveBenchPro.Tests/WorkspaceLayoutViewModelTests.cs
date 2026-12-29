using System.Collections.Generic;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class WorkspaceLayoutViewModelTests
{
    [Fact]
    public void TogglePanesAndTheme_RaisePropertyChanged()
    {
        var vm = new WorkspaceLayoutViewModel();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.ToggleProjectsPane();
        vm.ToggleFilesPane();
        vm.SetTheme(false);
        vm.UiLanguage = "EN";

        vm.ProjectsPaneVisible.Should().BeFalse();
        vm.FilesPaneVisible.Should().BeFalse();
        vm.DarkTheme.Should().BeFalse();
        vm.UiLanguage.Should().Be("en");
        changed.Should().Contain(new[]
        {
            nameof(WorkspaceLayoutViewModel.ProjectsPaneVisible),
            nameof(WorkspaceLayoutViewModel.FilesPaneVisible),
            nameof(WorkspaceLayoutViewModel.DarkTheme),
            nameof(WorkspaceLayoutViewModel.UiLanguage)
        });
    }

    [Fact]
    public void NormalizeAndComputeLeftPaneWidth_RespectsDefaultsAndClamps()
    {
        WorkspaceLayoutViewModel.NormalizeLeftPanesWidth(double.NaN).Should().Be(0);
        WorkspaceLayoutViewModel.NormalizeLeftPanesWidth(30).Should().Be(0);
        WorkspaceLayoutViewModel.NormalizeLeftPanesWidth(1200).Should().Be(WorkspaceLayoutViewModel.MaxLeftPanesWidth);
        WorkspaceLayoutViewModel.NormalizeLeftPanesWidth(320).Should().Be(320);

        var vm = new WorkspaceLayoutViewModel { LeftPanesWidth = 0, ProjectsPaneVisible = true, FilesPaneVisible = true };
        vm.ComputeEffectiveLeftPanesWidth(isMultitrack: true).Should().Be(260);
        vm.ComputeEffectiveLeftPanesWidth(isMultitrack: false).Should().Be(160);

        vm.ProjectsPaneVisible = false;
        vm.ComputeEffectiveLeftPanesWidth(isMultitrack: true).Should().Be(192);

        vm.FilesPaneVisible = false;
        vm.ComputeEffectiveLeftPanesWidth(isMultitrack: true).Should().Be(64);
        vm.ComputeEffectiveLeftPanesWidth(isMultitrack: false).Should().Be(32);

        vm.FilesPaneVisible = true;
        vm.LeftPanesWidth = 340;
        vm.ComputeEffectiveLeftPanesWidth(isMultitrack: true).Should().Be(340);
    }

    [Fact]
    public void LoadAndApplySettings_RoundTripsLayoutStateWithoutOverwritingLanguage()
    {
        var vm = new WorkspaceLayoutViewModel();
        var settings = new AppSettings
        {
            DarkTheme = false,
            ProjectsPaneVisible = false,
            FilesPaneVisible = true,
            LeftPanesWidth = 280,
            UiLanguage = "en"
        };

        vm.LoadFromSettings(settings);
        vm.UiLanguage.Should().Be("en");
        vm.DarkTheme.Should().BeFalse();

        var fresh = new AppSettings { UiLanguage = "de" };
        vm.SetTheme(true);
        vm.ApplyToSettings(fresh);

        fresh.DarkTheme.Should().BeTrue();
        fresh.ProjectsPaneVisible.Should().BeFalse();
        fresh.FilesPaneVisible.Should().BeTrue();
        fresh.LeftPanesWidth.Should().Be(280);
        fresh.UiLanguage.Should().Be("de");
    }
}
