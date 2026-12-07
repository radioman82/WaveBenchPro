using Xunit;

namespace WellenEditor.Tests;

public class StandaloneSaveNamingTests
{
    [Theory]
    [InlineData("Demo.wav", "Demo")]
    [InlineData("Demo.WAV", "Demo")]
    [InlineData("Demo.wav – Teil 1", "Demo.wav – Teil 1")]
    [InlineData("Demo.wav – Teil 2", "Demo.wav – Teil 2")]
    public void GeneratedPartsKeepTheirDistinctNames(string input, string expected)
        => Assert.Equal(expected, StandaloneSaveNaming.WaveBaseName(input));
}
