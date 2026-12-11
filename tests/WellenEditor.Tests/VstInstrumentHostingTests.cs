using NAudio.Vst3;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class VstInstrumentHostingTests
{
    [Theory]
    [InlineData(@"C:\Program Files\Common Files\VST3\Arturia\Stage-73 V.vst3", true)]
    [InlineData(@"D:\Plugins\STAGE-73 V.VST3\", true)]
    [InlineData(@"D:\Plugins\DX7 V.vst3", false)]
    [InlineData(@"D:\Stage-73 V.vst3\Other.vst3", false)]
    public void LiveHostCompatibilityFollowsModuleIndependentlyOfUserNames(string path, bool expected)
    {
        var descriptor = new Vst3InstrumentDescriptor("Renamed instrument", "Vendor", path,
            new Vst3ClassInfo("00000000000000000000000000000098", "Instrument", "Audio Module Class", "Instrument", "Vendor", "1", "3.7"), "Instrument");
        Assert.Equal(expected, VstInstrumentHosting.RequiresRealtimeBusHost(descriptor));
    }
}
