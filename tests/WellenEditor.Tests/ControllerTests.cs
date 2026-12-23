using System;
using FluentAssertions;
using Xunit;

namespace WellenEditor.Tests;

public sealed class ControllerTests
{
    [Fact]
    public void DocumentSessionController_TracksActiveAndIndependentDocuments()
    {
        var controller = new DocumentSessionController();
        var doc1 = AudioDocument.FromSamples(new float[1024], 2, 44100, "one.wav");
        var doc2 = AudioDocument.FromSamples(new float[1024], 2, 44100, "two.wav");

        controller.AddDocument(doc1);
        controller.AddDocument(doc2, activate: false);

        controller.ActiveDocument.Should().BeSameAs(doc1);
        controller.OpenDocuments.Should().HaveCount(2);
        controller.GetIndependentDocuments(doc2).Should().ContainSingle().Which.Should().BeSameAs(doc1);

        controller.RemoveDocument(doc1).Should().BeTrue();
        controller.ActiveDocument.Should().BeSameAs(doc2);
        controller.AllocateUntitledDisplayName().Should().Be("Untitled 1.wav");
        controller.AllocateUntitledDisplayName().Should().Be("Untitled 2.wav");
    }

    [Fact]
    public void PlaybackSessionController_ManagesTransportAndPreparationVersions()
    {
        var controller = new PlaybackSessionController();
        controller.NextPreparationVersion().Should().Be(1);
        controller.NextPreparationVersion().Should().Be(2);

        controller.BeginPlaybackWindow(4410, 8820, loop: true);
        controller.IsPlaying.Should().BeTrue();
        controller.LoopSelection.Should().BeTrue();
        controller.PlaybackStartFrame.Should().Be(4410);
        controller.PlaybackFrameCount.Should().Be(8820);

        controller.ResetTransportState();
        controller.IsPlaying.Should().BeFalse();
        controller.LoopSelection.Should().BeFalse();
        controller.PlaybackClock.IsRunning.Should().BeFalse();
    }

    [Fact]
    public void RecordingSessionController_SwitchesBetweenEditAndProjectTargets()
    {
        var controller = new RecordingSessionController();
        var doc = AudioDocument.FromSamples(new float[1024], 2, 44100, "rec.wav");

        controller.SetEditTarget(doc, 1024);
        controller.TargetDocument.Should().BeSameAs(doc);
        controller.TargetFrame.Should().Be(1024);
        controller.ProjectId.Should().BeNull();

        var projectId = Guid.NewGuid();
        var trackId = Guid.NewGuid();
        controller.SetProjectTarget(projectId, trackId, 2048);
        controller.TargetDocument.Should().BeNull();
        controller.ProjectId.Should().Be(projectId);
        controller.TrackId.Should().Be(trackId);
        controller.ProjectFrame.Should().Be(2048);

        controller.ClearTargets();
        controller.ProjectId.Should().BeNull();
        controller.TrackId.Should().BeNull();
    }
}
