using System;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class SampleFactoryWorkerTests
{
    [Theory]
    [InlineData("sf_catalog.py")]
    [InlineData("sf_worker.py")]
    [InlineData("sf_midi_track_worker.py")]
    public void LoadEmbeddedWorker_ReturnsNonEmptyPythonScript(string fileName)
    {
        var content = SampleFactoryWorkspace.LoadEmbeddedWorker(fileName);
        content.Should().NotBeNullOrWhiteSpace();
        content.Should().Contain("import ");
    }

    [Theory]
    [InlineData("Python 3.12.4", 3, 12, 4)]
    [InlineData("Python 3.10.0\r\n", 3, 10, 0)]
    [InlineData("Python 3.9.18", 3, 9, 18)]
    [InlineData("Python 3.11", 3, 11, 0)]
    public void ParsePythonVersion_ExtractsExpectedVersion(string output, int major, int minor, int patch)
    {
        SampleFactoryWorkspace.ParsePythonVersion(output).Should().Be(new Version(major, minor, patch));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not python")]
    public void ParsePythonVersion_ReturnsNullForInvalidOutput(string? output)
    {
        SampleFactoryWorkspace.ParsePythonVersion(output).Should().BeNull();
    }
}
