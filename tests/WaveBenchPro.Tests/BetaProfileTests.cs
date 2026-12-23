#if BETA_PROFILE && !COMPRESSED_AUDIO
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class BetaProfileTests
{
    [Theory]
    [InlineData("test.mp3")]
    [InlineData("test.flac")]
    [InlineData("test.ogg")]
    [InlineData("test.opus")]
    public void UnsupportedFormatsFailBeforeDecoderLoading(string path)
    {
        var error = Assert.Throws<NotSupportedException>(() => AudioDocument.Load(path));
        Assert.Contains("WAV", error.Message);
    }
}
#endif
