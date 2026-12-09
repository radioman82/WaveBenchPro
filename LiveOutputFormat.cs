using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace WellenEditor;

/// <summary>One streaming conversion at the shared output boundary, leaving project and recording clocks unchanged.</summary>
internal static class LiveOutputFormat
{
    internal static IWaveProvider Adapt(IWaveProvider source, WaveFormat deviceFormat, AudioDeviceConfiguration configuration)
    {
        if (configuration.Backend != AudioBackendKind.WasapiShared || !configuration.PreferEventSync || configuration.BufferMilliseconds > 20 ||
            configuration.SampleRate != 0 || source.WaveFormat.SampleRate == deviceFormat.SampleRate || source.WaveFormat.Channels != deviceFormat.Channels)
            return source;
        // WASAPI already converts a mismatched shared stream. Doing the rate conversion here lets IAudioClient3
        // negotiate the device's short engine period instead of falling back to a buffered MF resampling graph.
        return new SampleToWaveProvider(new WdlResamplingSampleProvider(source.ToSampleProvider(), deviceFormat.SampleRate));
    }
}
