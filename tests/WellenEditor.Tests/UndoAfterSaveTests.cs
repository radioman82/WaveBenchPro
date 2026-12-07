using System;
using System.IO;
using Xunit;

namespace WellenEditor.Tests;

public class UndoAfterSaveTests
{
    [Fact]
    public void UndoAndRedoAfterSavingKeepHistoryAndMarkChangedAudioDirty()
    {
        var path = Path.Combine(Path.GetTempPath(), "wb-undo-save-" + Guid.NewGuid().ToString("N") + ".wav");
        try
        {
            using var doc = AudioDocument.FromSamples(new[] { .25f, -.5f, .75f, -.25f }, 2, 44100);
            doc.InvertPolarity(null);
            doc.SaveAsWave(path, 32);
            doc.UpdateSourcePath(path);
            doc.MarkSaved();
            var savedVersion = doc.ContentVersion;
            Assert.True(doc.CanUndo);
            doc.Undo();
            Assert.Equal(.25f, doc.Samples[0]);
            Assert.Equal(.25f, doc.WaveformSamples[0]);
            Assert.True(doc.IsModified);
            Assert.True(doc.ContentVersion > savedVersion);
            Assert.True(doc.CanRedo);
            doc.SaveInSourceWaveFormat(path);
            doc.MarkSaved();
            doc.Redo();
            Assert.Equal(-.25f, doc.Samples[0]);
            Assert.Equal(-.25f, doc.WaveformSamples[0]);
            Assert.True(doc.IsModified);
            using var saved = AudioDocument.Load(path);
            Assert.Equal(.25f, saved.Samples[0]);
        }
        finally { File.Delete(path); }
    }
}
