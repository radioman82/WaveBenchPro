using Xunit;
using NAudio.Wave;
using System.IO;

namespace WellenEditor.Tests;

public sealed class WaveformViewportTests
{
    [Fact]
    public void StoppedCursorKeepsPlaybackPositionWithoutDestroyingSelection()
    {
        using var control = new AudioControlThread();
        control.Invoke(() =>
        {
            var view = new WaveformView();
            view.SetAudio(new float[1000], 1, 44100);
            view.SetSelection(100, 800);
            view.SetStoppedCursor(450);
            Assert.Equal(450, view.CursorSample);
            Assert.Equal(100, view.GetSelection()!.Value.StartSample);
            Assert.Equal(800, view.GetSelection()!.Value.EndSample);
            view.SetCursor(0);
            Assert.Equal(0, view.CursorSample);
            view.SetStoppedCursor(450);
            view.SetSelection(20, 50);
            Assert.Equal(50, view.CursorSample);
            view.SetStoppedCursor(9999);
            Assert.Equal(1000, view.CursorSample);
            view.SetAudio(new float[100], 1, 44100);
            Assert.InRange(view.CursorSample, 0, 100);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SavingStreamingEditsPreservesUndo(bool overwriteSource)
    {
        var path = Path.Combine(Path.GetTempPath(), $"wavebench-save-{Guid.NewGuid():N}.wav");
        var destination = overwriteSource ? path : path + ".copy.wav";
        try
        {
            using (var writer = new WaveFileWriter(path, new WaveFormat(44100, 16, 1)))
                writer.Write(new byte[4000], 0, 4000);
            using var document = AudioDocument.Load(path);
            document.Delete(new Selection(200, 700));
            document.SaveAsWave(destination, 16);
            document.UpdateSourcePath(destination);
            Assert.True(document.IsStreaming);
            Assert.True(document.CanUndo);
            document.Undo();
            Assert.Equal(2000, document.FrameCount);
            Assert.True(document.CanRedo);
            document.Redo();
            Assert.Equal(1500, document.FrameCount);
        }
        finally
        {
            File.Delete(path);
            if (!overwriteSource) File.Delete(destination);
        }
    }

    [Fact]
    public void RefreshingAStreamingEditPreservesUndoAndTimeline()
    {
        var path = Path.Combine(Path.GetTempPath(), $"wavebench-undo-{Guid.NewGuid():N}.wav");
        try
        {
            using (var writer = new WaveFileWriter(path, new WaveFormat(44100, 16, 1)))
                writer.Write(new byte[4000], 0, 4000);
            using var document = AudioDocument.Load(path);
            using var control = new AudioControlThread();
            control.Invoke(() =>
            {
                var view = new WaveformView();
                view.SetStreamingPreview(document.WaveformSamples, document.Channels, document.SampleRate, document.FrameCount);
                document.Delete(new Selection(200, 700));
                view.UpdateDocument(document);
                Assert.True(document.IsStreaming);
                Assert.True(document.CanUndo);
                Assert.Equal(1500, view.Viewport.Count);
                document.Undo();
                view.UpdateDocument(document);
                Assert.Equal(2000, document.FrameCount);
                Assert.True(document.CanRedo);
                document.EnsureMaterialized();
                Assert.True(document.CanRedo);
                document.Redo();
                Assert.Equal(1500, document.FrameCount);
                document.Undo();
                Assert.Equal(2000, document.FrameCount);
            });
        }
        finally { File.Delete(path); }
    }
    [Fact]
    public void ShorterAudioAfterRecordingUndoRetainsAVisibleWindow()
    {
        using var control = new AudioControlThread();
        control.Invoke(() =>
        {
            var view = new WaveformView();
            view.SetAudio(new float[1000], 1, 100);
            view.ZoomIn();
            view.SetCursor(1000);
            Assert.True(view.Viewport.Start > 100);
            view.UpdateAudio(new float[100], 1, 100);
            Assert.Equal((0, 100), view.Viewport);
            Assert.Equal(100, view.CursorSample);
        });
    }

    [Fact]
    public void RemovingAllAudioLeavesAnEmptyViewAtZero()
    {
        using var control = new AudioControlThread();
        control.Invoke(() =>
        {
            var view = new WaveformView();
            view.SetAudio(new float[1000], 1, 100);
            view.ZoomIn(); view.SetCursor(1000);
            view.UpdateAudio([], 1, 100);
            Assert.Equal((0, 1), view.Viewport);
            Assert.Equal(0, view.CursorSample);
        });
    }

    [Fact]
    public void RestoreLastSelectionAndZoomToSelectionAndPreviousZoomWork()
    {
        using var control = new AudioControlThread();
        control.Invoke(() =>
        {
            var view = new WaveformView();
            view.SetAudio(new float[1000], 1, 100);
            Assert.Equal((0, 1000), view.Viewport);

            view.SetSelection(200, 500);
            Assert.Equal(new Selection(200, 500), view.GetSelection());

            // Clear selection by setting cursor, then restore last non-empty selection
            view.SetCursor(100);
            Assert.Null(view.GetSelection());
            Assert.True(view.RestoreLastSelection());
            Assert.Equal(new Selection(200, 500), view.GetSelection());

            // Zoom to selection and restore previous zoom
            Assert.True(view.ZoomToSelection());
            Assert.Equal((200, 300), view.Viewport);
            Assert.True(view.RestorePreviousZoom());
            Assert.Equal((0, 1000), view.Viewport);
        });
    }

    [Fact]
    public void AudioDocumentSplitAtCreatesTwoIndependentPartsWithoutMutatingOriginal()
    {
        var samples = Enumerable.Range(0, 100).Select(i => (float)i).ToArray();
        using var doc = AudioDocument.FromSamples(samples, 1, 48000, "MasterClip");
        var (left, right) = doc.SplitAt(40);
        try
        {
            Assert.Equal(100, doc.FrameCount);
            Assert.Equal(40, left.FrameCount);
            Assert.Equal(60, right.FrameCount);
            Assert.Equal("MasterClip (Teil 1)", left.DisplayName);
            Assert.Equal("MasterClip (Teil 2)", right.DisplayName);
            Assert.Equal(0f, left.Samples[0]);
            Assert.Equal(39f, left.Samples[39]);
            Assert.Equal(40f, right.Samples[0]);
            Assert.Equal(99f, right.Samples[59]);
        }
        finally
        {
            left.Dispose();
            right.Dispose();
        }
    }
}
