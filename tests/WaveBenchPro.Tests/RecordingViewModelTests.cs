using System;
using System.Collections.Generic;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class RecordingViewModelTests
{
    [Fact]
    public void TargetRouting_SwitchesAndClearsWithPropertyChanged()
    {
        var status = new StatusReporter();
        var vm = new RecordingViewModel(status);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        var doc = AudioDocument.FromSamples(new float[512], 2, 44100, "rec.wav");
        vm.SetEditTarget(doc, 256);
        vm.TargetDocument.Should().BeSameAs(doc);
        vm.TargetFrame.Should().Be(256);
        vm.ProjectId.Should().BeNull();
        changed.Should().Contain(nameof(RecordingViewModel.TargetDocument));

        var projectId = Guid.NewGuid();
        var trackId = Guid.NewGuid();
        vm.SetProjectTarget(projectId, trackId, 1024);
        vm.TargetDocument.Should().BeNull();
        vm.ProjectId.Should().Be(projectId);
        vm.TrackId.Should().Be(trackId);
        vm.ProjectFrame.Should().Be(1024);

        vm.ClearTargets();
        vm.TargetDocument.Should().BeNull();
        vm.ProjectId.Should().BeNull();
        vm.TrackId.Should().BeNull();
        vm.ProjectFrame.Should().Be(0);
    }

    [Fact]
    public void EnsureRecordingMidiInput_HandlesSelectedSingleNoneAndMultiple()
    {
        var status = new StatusReporter();
        var vm = new RecordingViewModel(status);
        int? selected = null;

        vm.EnsureRecordingMidiInput(2, new[] { 1, 2 }, id => selected = id, "NONE", "PICK", out var openDrop).Should().BeTrue();
        openDrop.Should().BeFalse();

        vm.EnsureRecordingMidiInput(null, new[] { 7 }, id => selected = id, "NONE", "PICK", out openDrop).Should().BeTrue();
        selected.Should().Be(7);
        openDrop.Should().BeFalse();

        vm.EnsureRecordingMidiInput(null, Array.Empty<int>(), id => selected = id, "NONE", "PICK", out openDrop).Should().BeFalse();
        status.HintText.Should().Be("NONE");
        openDrop.Should().BeFalse();

        vm.EnsureRecordingMidiInput(null, new[] { 1, 2 }, id => selected = id, "NONE", "PICK", out openDrop).Should().BeFalse();
        status.HintText.Should().Be("PICK");
        openDrop.Should().BeTrue();
    }

    [Fact]
    public void Flags_RaisePropertyChanged()
    {
        var vm = new RecordingViewModel(new StatusReporter());
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.RecordingStopPending = true;
        vm.CloseAfterRecording = true;

        changed.Should().Contain(new[]
        {
            nameof(RecordingViewModel.RecordingStopPending),
            nameof(RecordingViewModel.CloseAfterRecording)
        });
    }
}
