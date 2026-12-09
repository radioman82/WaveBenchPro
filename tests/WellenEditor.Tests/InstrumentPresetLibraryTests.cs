using System.IO;
using NAudio.Vst3;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class InstrumentPresetLibraryTests : IDisposable
{
    internal const string ClassId = "8D627080898A1347A7FF69E89507DAEA";
    private const string OtherClassId = "11111111222233334444555555555555";
    private readonly string root = Path.Combine(Path.GetTempPath(), "wb-preset-tests-" + Guid.NewGuid().ToString("N"));
    private InstrumentPresetLibrary Library => new(ClassId, root);
    internal static byte[] State(byte value) => Vst3MultiOutRenderer.EncodeState(new byte[] { value, 2 }, new byte[] { 3 });
    public void Dispose() { if (Directory.Exists(root)) Directory.Delete(root, true); }

    [Fact]
    public void SavedSoundSurvivesReopeningAndIsIsolatedFromOtherInstruments()
    {
        var state = State(1);
        var saved = Library.Save("Warmer Bass", state);
        Assert.Equal(saved, Library.List().Single());
        Assert.Equal(state, Library.Load(saved.Id));
        Assert.Empty(new InstrumentPresetLibrary(OtherClassId, root).List());
        Library.Remove(saved.Id);
        Assert.Empty(Library.List());
        Assert.Equal(State(1), state); // A project's independent state copy remains valid.
    }

    [Fact]
    public void DuplicateLongNamesGetValidDistinctNamesWithoutOverwriting()
    {
        var first = Library.Save(new string('A', 120), State(1));
        var second = Library.Save(new string('A', 120), State(2));
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(120, second.Name.Length);
        Assert.EndsWith(" (2)", second.Name);
        Assert.Equal(2, Library.List().Count);
        Assert.Equal(State(1), Library.Load(first.Id));
        Assert.Equal(State(2), Library.Load(second.Id));
    }

    private string PresetFile(string classId)
    {
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "Factory Bass.vstpreset");
        using var output = File.Create(path);
        Vst3Preset.Write(output, classId, new byte[] { 1, 2 }, new byte[] { 3 }, null);
        return path;
    }

    [Fact]
    public void CompatibleVstPresetIsCopiedAndOriginalRemainsUntouched()
    {
        var path = PresetFile(ClassId);
        var original = File.ReadAllBytes(path);
        var entry = Library.Import(path);
        Assert.Equal("Factory Bass", entry.Name);
        Assert.Equal(State(1), Library.Load(entry.Id));
        Library.Rename(entry.Id, "Mein Bass");
        Assert.Equal("Mein Bass", Library.List().Single().Name);
        Library.Remove(entry.Id);
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    [Fact]
    public void OtherPluginAndLibraryContainersAreRejected()
    {
        Assert.Throws<InvalidDataException>(() => Library.Import(PresetFile(OtherClassId)));
        Assert.Throws<InvalidDataException>(() => Library.Import(Path.Combine(root, "Factory.vstsound")));
        Assert.Empty(Library.List());
    }

    [Fact]
    public void CorruptSnapshotIsRejectedBeforePluginRestore()
    {
        var entry = Library.Save("Bass", State(1));
        File.WriteAllBytes(Directory.GetFiles(root, "*.state", SearchOption.AllDirectories).Single(), State(9));
        int calls = 0;
        Assert.Throws<InvalidDataException>(() => InstrumentPresetActions.Apply(Library, entry.Id, () => State(3), _ => calls++));
        Assert.Equal(0, calls);
    }

    [Fact]
    public void InvalidAndOversizedStateDoNotCreateEntries()
    {
        Assert.Throws<ArgumentException>(() => Library.Save("Bad", new byte[16]));
        Assert.Throws<InvalidDataException>(() => Library.Save("Empty", Vst3MultiOutRenderer.EncodeState(Array.Empty<byte>(), Array.Empty<byte>())));
        Assert.Throws<InvalidDataException>(() => Library.Save("Huge", new byte[ProjectFileFormat.MaximumPluginStateBytes + 1]));
        Assert.Empty(Library.List());
    }

    [Fact]
    public void FailedIndexReplacementKeepsPreviouslySavedSound()
    {
        var first = Library.Save("First", State(1));
        var index = Directory.GetFiles(root, "catalog.json", SearchOption.AllDirectories).Single();
        using (var locked = new FileStream(index, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var error = Record.Exception(() => Library.Save("Second", State(2)));
            Assert.True(error is IOException or UnauthorizedAccessException);
        }
        Assert.Equal(first, Library.List().Single());
        Assert.Equal(State(1), Library.Load(first.Id));
        Assert.Single(Directory.GetFiles(root, "*.state", SearchOption.AllDirectories));
    }

    [Fact]
    public void CorruptIndexIsNotSilentlyReplacedOnSave()
    {
        Library.Save("First", State(1));
        var index = Directory.GetFiles(root, "catalog.json", SearchOption.AllDirectories).Single();
        File.WriteAllText(index, "broken catalog");
        Assert.ThrowsAny<Exception>(() => Library.Save("Second", State(2)));
        Assert.Equal("broken catalog", File.ReadAllText(index));
        Assert.Single(Directory.GetFiles(root, "*.state", SearchOption.AllDirectories));
    }

    [Fact]
    public void PartiallyFailedPluginLoadRestoresPreviousSound()
    {
        var previous = State(1); var next = State(2); var current = previous;
        var entry = Library.Save("New", next);
        int attempts = 0;
        Assert.Throws<InvalidOperationException>(() => InstrumentPresetActions.Apply(Library, entry.Id, () => previous, state =>
        {
            current = state;
            if (++attempts == 1) throw new InvalidOperationException("Plugin rejected state after modifying parameters");
        }));
        Assert.Equal(2, attempts);
        Assert.Equal(previous, current);
    }
}
