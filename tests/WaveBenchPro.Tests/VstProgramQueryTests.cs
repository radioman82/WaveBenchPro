using System;
using System.Text;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class VstProgramQueryTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("ProgramChange 0", true)]
    [InlineData("MIDI Channel 1", true)]
    [InlineData("Init", true)]
    [InlineData("Default", true)]
    [InlineData("Preset 1", true)]
    [InlineData("Program 12", true)]
    [InlineData("Warm Juno Pad", false)]
    [InlineData("4-OP Bass", false)]
    public void IsGenericProgramName_ClassifiesExpectedNames(string? name, bool expected)
    {
        VstProgramQuery.IsGenericProgramName(name).Should().Be(expected);
    }

    [Fact]
    public void ExtractPatchNameFromState_ParsesXmlAttributeXmlElementAndJson()
    {
        var xmlAttr = Encoding.UTF8.GetBytes("HDR\0<SynthState presetName=\"Brass Lead 84\" cutoff=\"0.5\"/>");
        VstProgramQuery.ExtractPatchNameFromState(xmlAttr).Should().Be("Brass Lead 84");

        var xmlElem = Encoding.UTF8.GetBytes("<state><programName>Electric Piano 1</programName></state>");
        VstProgramQuery.ExtractPatchNameFromState(xmlElem).Should().Be("Electric Piano 1");

        var json = Encoding.UTF8.GetBytes("{\"version\":2,\"patchName\":\"Eurodance Hook\"}");
        VstProgramQuery.ExtractPatchNameFromState(json).Should().Be("Eurodance Hook");

        var genericOnly = Encoding.UTF8.GetBytes("<state presetName=\"Init\"/>");
        VstProgramQuery.ExtractPatchNameFromState(genericOnly).Should().BeNull();

        var opaqueBinary = new byte[] { 0x01, 0xFF, 0x10, 0x00, 0x2A };
        VstProgramQuery.ExtractPatchNameFromState(opaqueBinary).Should().BeNull();

        var pathLike = Encoding.UTF8.GetBytes("{\"presetName\":\"C:\\\\Presets\\\\Bad.vstpreset\"}");
        VstProgramQuery.ExtractPatchNameFromState(pathLike).Should().BeNull();
    }

    [Fact]
    public void ResolveActiveProgramName_HandlesStaleCurrentProgramAndStateFallback()
    {
        var list = new[] { "Init", "Classic Organ", "Saw Lead" };

        // 1. User selected index 2 in combo even though plugin still reports CurrentProgram = 0.
        VstProgramQuery.ResolveActiveProgramName(
            list,
            currentProgram: 0,
            saveStateFallback: () => Encoding.UTF8.GetBytes("<state presetName=\"Ignored State\"/>"),
            lastRequestedProgramIndex: 2).Should().Be("Saw Lead");

        // 2. No combo selection; plugin reports stale CurrentProgram = 0 ("Init") -> state XML wins.
        VstProgramQuery.ResolveActiveProgramName(
            list,
            currentProgram: 0,
            saveStateFallback: () => Encoding.UTF8.GetBytes("<state presetName=\"FM Bell Pad\"/>"),
            lastRequestedProgramIndex: null).Should().Be("FM Bell Pad");

        // 3. Plugin reports valid non-generic index 0, AND user tweaked patch inside plugin GUI -> state chunk wins.
        VstProgramQuery.ResolveActiveProgramName(
            new[] { "First Patch", "Second Patch" },
            currentProgram: 0,
            saveStateFallback: () => Encoding.UTF8.GetBytes("{\"preset_name\":\"Tuned Bass\"}"),
            lastRequestedProgramIndex: null).Should().Be("Tuned Bass");

        // 4. Plugin reports valid non-generic index 1 and no state override needed.
        bool stateCalled = false;
        VstProgramQuery.ResolveActiveProgramName(
            list,
            currentProgram: 1,
            saveStateFallback: () => { stateCalled = true; return null; },
            lastRequestedProgramIndex: null).Should().Be("Classic Organ");
        stateCalled.Should().BeFalse();

        // 5. Throwing SaveState fallback is swallowed cleanly and falls back to listed name.
        VstProgramQuery.ResolveActiveProgramName(
            new[] { "ProgramChange 0" },
            currentProgram: 0,
            saveStateFallback: () => throw new InvalidOperationException("plugin refused save"),
            lastRequestedProgramIndex: null).Should().Be("ProgramChange 0");
    }
}
