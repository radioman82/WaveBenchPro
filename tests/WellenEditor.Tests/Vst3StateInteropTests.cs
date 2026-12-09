using System.Runtime.InteropServices;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class Vst3StateInteropTests
{
    [Fact]
    public void StateEnvelopeMatchesNAudioV3stVersionOne()
    {
        var wire = Convert.FromHexString("563353540100000003000000010203020000000405");
        var (component, controller) = Vst3MultiOutRenderer.DecodeState(wire);
        Assert.Equal(new byte[] { 1, 2, 3 }, component);
        Assert.Equal(new byte[] { 4, 5 }, controller);
        Assert.Equal(wire, Vst3MultiOutRenderer.EncodeState(component, controller));
    }

    [Theory]
    [InlineData("5633535401000000FFFFFF7F00000000")]
    [InlineData("5633535401000000FFFFFFFF00000000")]
    [InlineData("563353540100000000000000FFFFFF7F")]
    [InlineData("563353540100000000000000FFFFFFFF")]
    [InlineData("56335354020000000000000000000000")]
    [InlineData("56335354010000000100000000000000")]
    public void CorruptStateIsRejectedBeforeCallingThePlugin(string hex)
        => Assert.Throws<ArgumentException>(() => Vst3MultiOutRenderer.DecodeState(Convert.FromHexString(hex)));

    [Fact]
    public void NativeStreamSupportsOptionalPointersAndShortReads()
    {
        using var stream = new Vst3MultiOutRenderer.StateStream(new byte[] { 1, 2, 3 });
        var memory = Marshal.AllocHGlobal(8);
        try
        {
            Assert.Equal(0, stream.Read(memory, 8, IntPtr.Zero));
            var data = new byte[8]; Marshal.Copy(memory, data, 0, 8);
            Assert.Equal(new byte[] { 1, 2, 3, 0, 0, 0, 0, 0 }, data);
            Assert.Equal(0, stream.Seek(-2, 2, IntPtr.Zero));
            Assert.Equal(0, stream.Read(memory, 2, IntPtr.Zero));
            Assert.Equal(2, Marshal.ReadByte(memory));
            Assert.Equal(3, Marshal.ReadByte(memory, 1));
            Assert.NotEqual(0, stream.Seek(long.MaxValue, 1, IntPtr.Zero));
            Assert.NotEqual(0, stream.SetStreamSize(long.MaxValue));
        }
        finally { Marshal.FreeHGlobal(memory); }
    }
}
