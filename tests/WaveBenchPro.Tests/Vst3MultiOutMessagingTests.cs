using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class Vst3MultiOutMessagingTests
{
    [Fact]
    public void HostAppCreateInstance_SupportsIMessageAndIAttributeListRoundTrip()
    {
        var cw = new StrategyBasedComWrappers();
        var host = new Vst3MultiOutRenderer.HostApp(cw);
        var iidMsg = new Guid("936F033B-C6C0-47DB-BB08-82F813C1E613");
        var iidAttr = new Guid("1E5F0AEB-CC7F-4533-A254-401138AD5EE4");

        int hr = host.CreateInstance(in iidMsg, in iidMsg, out var msgPtr);
        hr.Should().Be(0);
        msgPtr.Should().NotBe(IntPtr.Zero);
        Marshal.Release(msgPtr);

        hr = host.CreateInstance(in iidAttr, in iidAttr, out var attrPtr);
        hr.Should().Be(0);
        attrPtr.Should().NotBe(IntPtr.Zero);
        Marshal.Release(attrPtr);

        var attrs = new Vst3MultiOutRenderer.VstAttributeList();
        var kInt = Marshal.StringToHGlobalAnsi("slot");
        var kFloat = Marshal.StringToHGlobalAnsi("gain");
        var kStr = Marshal.StringToHGlobalAnsi("name");
        var vStr = Marshal.StringToHGlobalUni("Berlin Core");
        var outStr = Marshal.AllocHGlobal(128);
        try
        {
            attrs.SetInt(kInt, 25).Should().Be(0);
            attrs.GetInt(kInt, out var gotInt).Should().Be(0);
            gotInt.Should().Be(25);

            attrs.SetFloat(kFloat, 0.75).Should().Be(0);
            attrs.GetFloat(kFloat, out var gotFloat).Should().Be(0);
            gotFloat.Should().Be(0.75);

            attrs.SetString(kStr, vStr).Should().Be(0);
            attrs.GetString(kStr, outStr, 128).Should().Be(0);
            Marshal.PtrToStringUni(outStr).Should().Be("Berlin Core");
        }
        finally
        {
            Marshal.FreeHGlobal(kInt);
            Marshal.FreeHGlobal(kFloat);
            Marshal.FreeHGlobal(kStr);
            Marshal.FreeHGlobal(vStr);
            Marshal.FreeHGlobal(outStr);
        }
    }
}
