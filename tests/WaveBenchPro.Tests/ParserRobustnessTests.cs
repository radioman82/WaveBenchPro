using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using NAudio.Vst3;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class ParserRobustnessTests : IDisposable
{
    private readonly string tempDir;

    public ParserRobustnessTests()
    {
        tempDir = Path.Combine(Path.GetTempPath(), $"wb-corrupt-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private string WriteBytes(string name, byte[] bytes)
    {
        var path = Path.Combine(tempDir, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private string WriteText(string name, string text)
    {
        var path = Path.Combine(tempDir, name);
        File.WriteAllText(path, text);
        return path;
    }

    [Theory]
    [InlineData("empty.wav", new byte[0])]
    [InlineData("truncated_header.wav", new byte[] { 0x52, 0x49, 0x46, 0x46, 0x04, 0x00 })]
    [InlineData("garbage.wav", new byte[] { 0xDE, 0xAD, 0xBE, 0xEF, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08 })]
    [InlineData("fake_riff_bad_size.wav", new byte[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F', 0xFF, 0xFF, 0xFF, 0x7F, (byte)'W', (byte)'A', (byte)'V', (byte)'E', (byte)'f', (byte)'m', (byte)'t', (byte)' ', 0x10, 0x00, 0x00, 0x00 })]
    public void AudioDocument_Load_RejectsCorruptWavGracefully(string name, byte[] data)
    {
        var path = WriteBytes(name, data);
        var act = () => AudioDocument.Load(path);
        act.Should().Throw<Exception>()
            .Which.Should().NotBeOfType<NullReferenceException>()
            .And.NotBeOfType<IndexOutOfRangeException>()
            .And.NotBeOfType<AccessViolationException>();
    }

    [Theory]
    [InlineData("empty.wbproj", "")]
    [InlineData("not_json.wbproj", "<<<not json>>>")]
    [InlineData("null_json.wbproj", "null")]
    [InlineData("wrong_root.wbproj", "[1,2,3]")]
    [InlineData("truncated.wbproj", "{\"format\":\"wbproj\",\"tracks\":[{\"name\":\"T1\"")]
    public async Task ProjectStorage_LoadReferenceAsync_RejectsCorruptProjectGracefully(string name, string content)
    {
        var path = WriteText(name, content);
        var act = async () => await ProjectStorage.LoadReferenceAsync(path, CancellationToken.None);
        var ex = await act.Should().ThrowAsync<Exception>();
        ex.Which.Should().NotBeOfType<NullReferenceException>()
            .And.NotBeOfType<IndexOutOfRangeException>();
    }

    [Theory]
    [InlineData("empty.vstpreset", new byte[0])]
    [InlineData("short_magic.vstpreset", new byte[] { (byte)'V', (byte)'S', (byte)'T', (byte)'3' })]
    [InlineData("bad_magic.vstpreset", new byte[] { (byte)'N', (byte)'O', (byte)'P', (byte)'E', 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 })]
    public void Vst3Preset_Read_RejectsCorruptPresetGracefully(string name, byte[] data)
    {
        var path = WriteBytes(name, data);
        var act = () => Vst3Preset.Read(path);
        act.Should().Throw<Exception>()
            .Which.Should().NotBeOfType<NullReferenceException>()
            .And.NotBeOfType<IndexOutOfRangeException>();
    }

    [Fact]
    public void AudioDocument_Load_HandlesAllZeroRiffSafely()
    {
        var path = WriteBytes("zeros.wav", new byte[128]);
        var act = () => AudioDocument.Load(path);
        act.Should().Throw<Exception>()
            .Which.Should().NotBeOfType<NullReferenceException>();
    }
}
