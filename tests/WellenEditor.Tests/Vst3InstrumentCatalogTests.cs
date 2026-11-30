using System;
using System.IO;
using System.Linq;
using NAudio.Vst3;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class Vst3InstrumentCatalogTests
{
    private static Vst3ClassInfo MakeClassInfo(string category, string subCategories, string name = "TestSynth", string vendor = "Vendor") =>
        new("cid-123", category, name, vendor, "1.0", "VST 3.7", subCategories);

    [Fact]
    public void Vst3InstrumentDescriptor_DisplayName_WithVendor_FormatsCorrectly()
    {
        var info = MakeClassInfo("Audio Module Class", "Instrument|Synth", "Vital", "Matt Tytel");
        var desc = new Vst3InstrumentDescriptor("Vital", "Matt Tytel", @"C:\Plugins\Vital.vst3", info, "Instrument|Synth");

        Assert.Equal("Vital — Matt Tytel", desc.DisplayName);
        Assert.IsAssignableFrom<Vst3PluginDescriptorBase>(desc);
    }

    [Fact]
    public void Vst3InstrumentDescriptor_DisplayName_WithoutVendor_ShowsOnlyName()
    {
        var info = MakeClassInfo("Audio Module Class", "Instrument", "Synth1", "");
        var desc = new Vst3InstrumentDescriptor("Synth1", "", @"C:\Plugins\Synth1.vst3", info, "Instrument");

        Assert.Equal("Synth1", desc.DisplayName);
    }

    [Theory]
    [InlineData("Instrument", true)]
    [InlineData("Synth", true)]
    [InlineData("Synthesizer", true)]
    [InlineData("Sampler", true)]
    [InlineData("Drum", true)]
    [InlineData("Drums", true)]
    [InlineData("Fx|Instrument", true)]
    [InlineData("Fx|Synth|Stereo", true)]
    [InlineData("Fx", false)]
    [InlineData("Fx|Delay", false)]
    [InlineData("Spatial", false)]
    [InlineData("", false)]
    public void IsInstrumentClass_RecognizesInstrumentsCorrectly(string subCategories, bool isInstrument)
    {
        var classInfo = MakeClassInfo("Audio Module Class", subCategories);
        var result = Vst3InstrumentCatalog.IsInstrumentClass(classInfo);

        Assert.Equal(isInstrument, result);
    }

    [Fact]
    public void IsInstrumentClass_RejectsNonAudioModuleClass()
    {
        var classInfo = MakeClassInfo("Component Controller Class", "Instrument");
        var result = Vst3InstrumentCatalog.IsInstrumentClass(classInfo);
        Assert.False(result);
    }

    [Fact]
    public void Cache_SaveAndLoad_RoundtripsSuccessfully()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"wavebench_vsti_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var cacheFile = Path.Combine(tempDir, "vst3-instruments-cache.json");

        // Wir erstellen temporäre Fake-.vst3 Dateien, da LoadCache nur existierende Dateien übernimmt
        var dummyPlugin1 = Path.Combine(tempDir, "PluginA.vst3");
        var dummyPlugin2 = Path.Combine(tempDir, "PluginB.vst3");
        File.WriteAllText(dummyPlugin1, "");
        File.WriteAllText(dummyPlugin2, "");

        try
        {
            var info1 = MakeClassInfo("Audio Module Class", "Instrument|Synth", "PluginA", "VendorA");
            var info2 = MakeClassInfo("Audio Module Class", "Sampler", "PluginB", "VendorB");

            var descriptors = new[]
            {
                new Vst3InstrumentDescriptor("PluginA", "VendorA", dummyPlugin1, info1, "Instrument|Synth"),
                new Vst3InstrumentDescriptor("PluginB", "VendorB", dummyPlugin2, info2, "Sampler")
            };

            Vst3InstrumentCatalog.SaveCacheTo(cacheFile, descriptors);
            Assert.True(File.Exists(cacheFile));

            var loaded = Vst3InstrumentCatalog.LoadCacheFrom(cacheFile);
            Assert.Equal(2, loaded.Count);
            Assert.Equal("PluginA", loaded[0].Name);
            Assert.Equal("VendorA", loaded[0].Vendor);
            Assert.Equal(dummyPlugin1, loaded[0].Path);
            Assert.Equal("PluginB", loaded[1].Name);
            Assert.Equal("VendorB", loaded[1].Vendor);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void Cache_LoadCacheFrom_IgnoresMissingFiles()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"wavebench_vsti_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var cacheFile = Path.Combine(tempDir, "vst3-instruments-cache.json");

        try
        {
            var missingPath = Path.Combine(tempDir, "NonExistent.vst3");
            var info = MakeClassInfo("Audio Module Class", "Instrument", "GhostPlugin", "Ghost");
            var descriptors = new[]
            {
                new Vst3InstrumentDescriptor("GhostPlugin", "Ghost", missingPath, info, "Instrument")
            };

            Vst3InstrumentCatalog.SaveCacheTo(cacheFile, descriptors);
            var loaded = Vst3InstrumentCatalog.LoadCacheFrom(cacheFile);

            Assert.Empty(loaded);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void Cache_LoadCacheFrom_ReturnsEmptyOnCorruptFile()
    {
        var tempFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tempFile, "{ this is not valid json }");
            var loaded = Vst3InstrumentCatalog.LoadCacheFrom(tempFile);
            Assert.Empty(loaded);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void Cache_LoadCacheFrom_ReturnsEmptyWhenFileDoesNotExist()
    {
        var loaded = Vst3InstrumentCatalog.LoadCacheFrom(@"C:\non\existent\path\vst3-cache.json");
        Assert.Empty(loaded);
    }

    [Fact]
    public void GetDefaultFolders_ReturnsNonEmptyCollection()
    {
        var folders = Vst3InstrumentCatalog.GetDefaultFolders();
        Assert.NotEmpty(folders);
        Assert.All(folders, f => Assert.False(string.IsNullOrWhiteSpace(f)));
    }
}
