using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NAudio.Vst3;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class Vst3InstrumentCatalogTests
{
    [Fact]
    public void InstrumentDescriptor_FormatsDisplayNameCorrectly()
    {
        var classInfo = new Vst3ClassInfo("1234", "Audio Module Class", "Synth1", "Acme", "1.0", "3.7", "Instrument|Synth");
        var descWithVendor = new Vst3InstrumentDescriptor("Synth1", "Acme", @"C:\Plugins\Synth1.vst3", classInfo, "Instrument|Synth");
        var descNoVendor = new Vst3InstrumentDescriptor("Synth1", "", @"C:\Plugins\Synth1.vst3", classInfo, "Instrument|Synth");

        Assert.Equal("Synth1 — Acme", descWithVendor.DisplayName);
        Assert.Equal("Synth1", descNoVendor.DisplayName);
        Assert.IsAssignableFrom<Vst3PluginDescriptorBase>(descWithVendor);
    }

    [Fact]
    public void GetDefaultFolders_ReturnsNonEmptyPaths()
    {
        var folders = Vst3InstrumentCatalog.GetDefaultFolders();

        Assert.NotNull(folders);
        Assert.NotEmpty(folders);
        Assert.Contains(folders, f => f.Contains("VST3", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CacheSaveAndLoad_RoundtripsDescriptors()
    {
        var classInfo = new Vst3ClassInfo("ABCD", "Audio Module Class", "TestSynth", "VendorX", "1.0.0", "3.7.0", "Instrument");
        var tempFile = Path.GetTempFileName();
        try
        {
            var descriptor = new Vst3InstrumentDescriptor("TestSynth", "VendorX", tempFile, classInfo, "Instrument");

            // Speichern und laden
            Vst3InstrumentCatalog.SaveCache(new[] { descriptor });
            var loaded = Vst3InstrumentCatalog.LoadCache();

            Assert.Contains(loaded, d => d.ClassInfo.ClassId == "ABCD" && d.Name == "TestSynth");
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }
}
