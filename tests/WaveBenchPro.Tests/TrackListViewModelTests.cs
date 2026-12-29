using System.Collections.Generic;
using System.Globalization;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class TrackListViewModelTests
{
    [Fact]
    public void AddAndRemoveTrack_UpdatesSelectionAndHints()
    {
        var status = new StatusReporter();
        var vm = new TrackListViewModel(status);
        using var workspace = new ProjectWorkspace();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.HasSelectedTrack.Should().BeFalse();
        vm.RemoveSelectedTrack(workspace.Project, "Select track").Should().BeFalse();
        status.HintText.Should().Be("Select track");

        var added = vm.AddTrack(workspace, "Track added");
        vm.SelectedTrack.Should().BeSameAs(added);
        vm.HasSelectedTrack.Should().BeTrue();
        status.HintText.Should().Be("Track added");
        changed.Should().Contain(nameof(TrackListViewModel.SelectedTrack));

        vm.RemoveSelectedTrack(workspace.Project, "Select track").Should().BeTrue();
        vm.SelectedTrack.Should().BeNull();
        vm.HasSelectedTrack.Should().BeFalse();
    }

    [Fact]
    public void SetGainAndPan_UpdatesTrackAndSelectsIt()
    {
        var status = new StatusReporter();
        var vm = new TrackListViewModel(status);
        using var workspace = new ProjectWorkspace();
        var track = vm.AddTrack(workspace, "added");

        vm.SetTrackGain(track, 0.75);
        track.Gain.Should().Be(0.75);
        vm.SelectedTrack.Should().BeSameAs(track);

        vm.SetTrackPan(track, -0.5);
        track.Pan.Should().Be(-0.5);
    }

    [Fact]
    public void EnsureSelectedTrackValid_FallsBackWhenSelectedTrackRemovedExternally()
    {
        var status = new StatusReporter();
        var vm = new TrackListViewModel(status);
        using var workspace = new ProjectWorkspace();
        var first = vm.AddTrack(workspace, "added");
        var second = vm.AddTrack(workspace, "added");

        vm.SelectTrack(second, name => $"Selected {name}");
        status.HintText.Should().Be($"Selected {second.Name}");

        workspace.Project.Remove(second);
        var resolved = vm.EnsureSelectedTrackValid(workspace.Project);
        resolved.Should().BeSameAs(first);
    }

    [Fact]
    public void TryApplyBpm_ValidatesFormatUnchangedRangeAndStopsPlayback()
    {
        var status = new StatusReporter();
        var vm = new TrackListViewModel(status);
        using var workspace = new ProjectWorkspace();
        var project = workspace.Project;
        project.SetBpm(120);
        var stopCount = 0;

        var invalid = vm.TryApplyBpm(project, "abc", CultureInfo.InvariantCulture, () => stopCount++, out _, "Bad", "Range", b => $"BPM {b}");
        invalid.Should().Be(BpmApplyStatus.InvalidFormat);
        status.HintText.Should().Be("Bad");
        stopCount.Should().Be(0);

        var unchanged = vm.TryApplyBpm(project, "120", CultureInfo.InvariantCulture, () => stopCount++, out _, "Bad", "Range", b => $"BPM {b}");
        unchanged.Should().Be(BpmApplyStatus.Unchanged);
        stopCount.Should().Be(0);

        var outOfRange = vm.TryApplyBpm(project, "999", CultureInfo.InvariantCulture, () => stopCount++, out _, "Bad", "Range", b => $"BPM {b}");
        outOfRange.Should().Be(BpmApplyStatus.OutOfRange);
        status.HintText.Should().Be("Range");

        stopCount = 0;
        var applied = vm.TryApplyBpm(project, "136.5", CultureInfo.InvariantCulture, () => stopCount++, out var formatted, "Bad", "Range", b => $"BPM {b.ToString("0.#", CultureInfo.InvariantCulture)}");
        applied.Should().Be(BpmApplyStatus.Applied);
        formatted.Should().Be("136.5");
        project.Bpm.Should().Be(136.5);
        stopCount.Should().Be(1);
        status.HintText.Should().Be("BPM 136.5");
    }
}
