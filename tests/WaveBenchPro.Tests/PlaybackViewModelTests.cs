using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class PlaybackViewModelTests
{
    private sealed class FakeDialogService : IDialogService
    {
        public List<(string Message, string? Title)> Errors { get; } = new();
        public List<(string Message, string? Title)> Warnings { get; } = new();
        public void ShowInfo(string message, string? title = null) { }
        public void ShowWarning(string message, string? title = null) => Warnings.Add((message, title));
        public void ShowError(string message, string? title = null) => Errors.Add((message, title));
        public bool ConfirmYesNo(string message, string? title = null) => true;
    }

    [Fact]
    public void BeginPlaybackWindow_And_ResetTransportState_RaisePropertyChanged()
    {
        var status = new StatusReporter();
        var dialogs = new FakeDialogService();
        var vm = new PlaybackViewModel(status, dialogs);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.NextPreparationVersion().Should().Be(1);
        vm.BeginPlaybackWindow(4800, 9600, loop: true);

        vm.IsPlaying.Should().BeTrue();
        vm.LoopSelection.Should().BeTrue();
        vm.PlaybackStartFrame.Should().Be(4800);
        vm.PlaybackFrameCount.Should().Be(9600);
        changed.Should().Contain(new[]
        {
            nameof(PlaybackViewModel.PlaybackPreparationVersion),
            nameof(PlaybackViewModel.IsPlaying),
            nameof(PlaybackViewModel.LoopSelection),
            nameof(PlaybackViewModel.PlaybackStartFrame),
            nameof(PlaybackViewModel.PlaybackFrameCount)
        });

        vm.ResetTransportState();
        vm.IsPlaying.Should().BeFalse();
        vm.LoopSelection.Should().BeFalse();
        vm.PlaybackDocument.Should().BeNull();
        vm.MultitrackMixer.Should().BeNull();
    }

    [Fact]
    public void SetLoopEnabled_UpdatesLoopSelectionOnlyInEditMode_AndReportsHint()
    {
        var status = new StatusReporter();
        var vm = new PlaybackViewModel(status, new FakeDialogService());

        vm.SetLoopEnabled(true, isMultitrack: false, "Loop ON", "Loop OFF");
        vm.LoopPlaybackEnabled.Should().BeTrue();
        vm.LoopSelection.Should().BeTrue();
        status.HintText.Should().Be("Loop ON");

        vm.SetLoopEnabled(false, isMultitrack: true, "Loop ON", "Loop OFF");
        vm.LoopPlaybackEnabled.Should().BeFalse();
        vm.LoopSelection.Should().BeTrue("multitrack mode manages looping inside the mixer");
        status.HintText.Should().Be("Loop OFF");
    }

    [Fact]
    public void ComputeCurrentAudibleFrame_HandlesNoDocumentAndLoopBounds()
    {
        var vm = new PlaybackViewModel(new StatusReporter(), new FakeDialogService());
        vm.ComputeCurrentAudibleFrame(50).Should().Be(0);

        vm.PlaybackDocument = AudioDocument.FromSamples(new float[88200], 2, 44100, "test.wav");
        vm.PlaybackStartFrame = 1000;
        vm.PlaybackFrameCount = 5000;
        vm.LoopSelection = true;

        var frame = vm.ComputeCurrentAudibleFrame(50);
        frame.Should().BeInRange(1000, 5999);
    }

    [Fact]
    public async Task RunInMemoryMixdownAsync_SucceedsAndReturnsDocument()
    {
        var status = new StatusReporter();
        var dialogs = new FakeDialogService();
        var vm = new PlaybackViewModel(status, dialogs);
        var stopped = false;

        var doc = await vm.RunInMemoryMixdownAsync(
            checkMediaBeforeExport: () => true,
            stopPlayback: () => stopped = true,
            renderOperation: () => new float[4096],
            sampleRate: 48000,
            renderingHint: "Rendering...",
            succeededHint: "Done",
            formatFailedMessage: (err, cleanup) => $"{err}|{cleanup}",
            errorTitle: "Mixdown");

        stopped.Should().BeTrue();
        doc.Should().NotBeNull();
        doc!.SampleRate.Should().Be(48000);
        doc.DisplayName.Should().Be("Mixdown.wav");
        status.HintText.Should().Be("Done");
        dialogs.Errors.Should().BeEmpty();
    }

    [Fact]
    public async Task RunInMemoryMixdownAsync_ReportsErrorAndBlocksWhenMediaInvalid()
    {
        var status = new StatusReporter();
        var dialogs = new FakeDialogService();
        var vm = new PlaybackViewModel(status, dialogs);

        var blocked = await vm.RunInMemoryMixdownAsync(
            checkMediaBeforeExport: () => false,
            stopPlayback: () => throw new InvalidOperationException("must not run"),
            renderOperation: () => new float[16],
            sampleRate: 48000,
            renderingHint: "Rendering...",
            succeededHint: "Done",
            formatFailedMessage: (err, cleanup) => $"{err}|{cleanup}",
            errorTitle: "Mixdown");
        blocked.Should().BeNull();

        var failed = await vm.RunInMemoryMixdownAsync(
            checkMediaBeforeExport: () => true,
            stopPlayback: () => { },
            renderOperation: () => throw new InvalidOperationException("boom"),
            sampleRate: 48000,
            renderingHint: "Rendering...",
            succeededHint: "Done",
            formatFailedMessage: (err, cleanup) => $"FAIL:{err}",
            errorTitle: "Mixdown");
        failed.Should().BeNull();
        dialogs.Errors.Should().ContainSingle().Which.Should().Be(("FAIL:boom", "Mixdown"));
    }

    [Fact]
    public async Task RunInMemoryMixdownAsync_SkipsWhilePreparingMultitrack()
    {
        var status = new StatusReporter();
        var vm = new PlaybackViewModel(status, new FakeDialogService()) { PreparingMultitrack = true };

        var doc = await vm.RunInMemoryMixdownAsync(
            checkMediaBeforeExport: () => throw new InvalidOperationException("must not run"),
            stopPlayback: () => { },
            renderOperation: () => new float[16],
            sampleRate: 48000,
            renderingHint: "Rendering...",
            succeededHint: "Done",
            formatFailedMessage: (err, _) => err ?? string.Empty,
            errorTitle: "Mixdown");

        doc.Should().BeNull();
    }
}
