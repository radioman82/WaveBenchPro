using System;
using System.Collections.Generic;
using System.Globalization;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class DocumentSessionViewModelTests
{
    private static AudioDocument MakeDoc(string name = "Test.wav", int frames = 44100, int channels = 2, int rate = 44100) =>
        AudioDocument.FromSamples(new float[frames * channels], channels, rate, name);

    private static string FormatSeconds(TimeSpan ts) =>
        ts.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture) + "s";

    [Fact]
    public void AddAndRemoveDocument_UpdatesActiveAndFlags()
    {
        var vm = new DocumentSessionViewModel();
        vm.HasActiveDocument.Should().BeFalse();
        vm.HasOpenDocuments.Should().BeFalse();

        var doc1 = MakeDoc("One.wav");
        var doc2 = MakeDoc("Two.wav");
        vm.AddDocument(doc1);
        vm.AddDocument(doc2, activate: false);

        vm.HasActiveDocument.Should().BeTrue();
        vm.HasOpenDocuments.Should().BeTrue();
        vm.ActiveDocument.Should().BeSameAs(doc1);
        vm.OpenDocuments.Should().HaveCount(2);

        vm.RemoveDocument(doc1).Should().BeTrue();
        vm.ActiveDocument.Should().BeSameAs(doc2);
        vm.OpenDocuments.Should().ContainSingle();
    }

    [Fact]
    public void AllocateUntitledDisplayName_IncrementsCounter()
    {
        var vm = new DocumentSessionViewModel();
        vm.AllocateUntitledDisplayName(n => $"Untitled {n}.wav").Should().Be("Untitled 1.wav");
        vm.AllocateUntitledDisplayName(n => $"Untitled {n}.wav").Should().Be("Untitled 2.wav");
    }

    [Fact]
    public void ResetForProject_DisposesDroppedDocsAndActivatesFirstRemaining()
    {
        var vm = new DocumentSessionViewModel();
        var dropped = MakeDoc("Dropped.wav");
        var kept = MakeDoc("Kept.wav");
        vm.AddDocument(dropped);
        vm.AddDocument(kept);

        var active = vm.ResetForProject(new[] { kept });

        active.Should().BeSameAs(kept);
        vm.OpenDocuments.Should().Equal(kept);
        vm.ActiveDocument.Should().BeSameAs(kept);
    }

    [Fact]
    public void UpdateDocumentInfo_FormatsEmptyAndActiveStates()
    {
        var vm = new DocumentSessionViewModel();
        vm.UpdateDocumentInfo("Len: --", "Rate: --", s => $"Len: {s}", FormatSeconds, ch => ch == 2 ? "Stereo" : "Mono");
        vm.DocumentLengthText.Should().Be("Len: --");
        vm.DocumentFormatText.Should().Be("Rate: --");
        vm.ViewRangeText.Should().Be("0:00.000 – 0:00.000");

        vm.AddDocument(MakeDoc("Clip.wav", frames: 88200, channels: 2, rate: 44100));
        vm.UpdateDocumentInfo("Len: --", "Rate: --", s => $"Len: {s}", FormatSeconds, ch => ch == 2 ? "Stereo" : "Mono");
        vm.DocumentLengthText.Should().Be("Len: 2.0s");
        vm.DocumentFormatText.Should().Contain("Stereo");
        vm.ViewRangeText.Should().Be("0:00.000 – 2.0s");
    }

    [Fact]
    public void UpdateEditSelectionDisplay_HandlesNoSelectionAndActiveSelection()
    {
        var vm = new DocumentSessionViewModel();
        vm.AddDocument(MakeDoc(frames: 44100, channels: 1, rate: 44100));

        vm.UpdateEditSelectionDisplay(null, 1234, "Start: -", "End: -", "Dur: -", c => $"Cursor {c}", s => $"S:{s}", e => $"E:{e}", d => $"D:{d}", FormatSeconds);
        vm.StartLabel.Should().Be("Start: -");
        vm.SampleLabel.Should().BeOneOf("Cursor 1,234", "Cursor 1.234");

        vm.UpdateEditSelectionDisplay(new Selection(44100 / 2, 44100), 0, "Start: -", "End: -", "Dur: -", c => $"Cursor {c}", s => $"S:{s}", e => $"E:{e}", d => $"D:{d}", FormatSeconds);
        vm.StartLabel.Should().Be("S:0.5s");
        vm.EndLabel.Should().Be("E:1.0s");
        vm.DurationLabel.Should().Be("D:0.5s");
    }

    [Fact]
    public void UpdateMultitrackRangeDisplay_HandlesLoopRangeAndNoRange()
    {
        var vm = new DocumentSessionViewModel();
        vm.UpdateMultitrackRangeDisplay(null, 48000, 24000, true, (a, b) => $"Bar {a}-{b}", "Loop: All", "Loop: Off", "S:-", "E:-", "D:-", s => $"S:{s}", e => $"E:{e}", d => $"D:{d}", FormatSeconds);
        vm.SampleLabel.Should().Be("Loop: All");

        vm.UpdateMultitrackRangeDisplay(null, 48000, 24000, false, (a, b) => $"Bar {a}-{b}", "Loop: All", "Loop: Off", "S:-", "E:-", "D:-", s => $"S:{s}", e => $"E:{e}", d => $"D:{d}", FormatSeconds);
        vm.SampleLabel.Should().Be("Loop: Off");

        // 4 bars at 48 kHz, 24000 frames/beat (120 BPM) => 16 beats => 384000 frames
        vm.UpdateMultitrackRangeDisplay((0, 384000), 48000, 24000, true, (a, b) => $"Bar {a}-{b}", "Loop: All", "Loop: Off", "S:-", "E:-", "D:-", s => $"S:{s}", e => $"E:{e}", d => $"D:{d}", FormatSeconds);
        vm.SampleLabel.Should().Be("Bar 1-4");
        vm.StartLabel.Should().Be("S:0.0s");
        vm.EndLabel.Should().Be("E:8.0s");
        vm.DurationLabel.Should().Be("D:8.0s");
    }

    [Fact]
    public void UpdateUndoRedoState_RaisesPropertyChanged()
    {
        var vm = new DocumentSessionViewModel();
        var props = new List<string?>();
        vm.PropertyChanged += (_, e) => props.Add(e.PropertyName);

        vm.UpdateUndoRedoState(true, true, "Undo Gain", "Redo Cut");

        vm.CanUndo.Should().BeTrue();
        vm.CanRedo.Should().BeTrue();
        vm.UndoToolTip.Should().Be("Undo Gain");
        vm.RedoToolTip.Should().Be("Redo Cut");
        props.Should().Contain(new[]
        {
            nameof(DocumentSessionViewModel.CanUndo),
            nameof(DocumentSessionViewModel.CanRedo),
            nameof(DocumentSessionViewModel.UndoToolTip),
            nameof(DocumentSessionViewModel.RedoToolTip)
        });
    }
}
