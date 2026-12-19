namespace WellenEditor;

/// <summary>Renderiert eine EditView-Effektkette in einem temporären Puffer, bevor sie atomar in das Dokument geschrieben wird.</summary>
internal static class EditViewEffectChainRenderer
{
    internal static float[] Render(float[] source, int channels, int sampleRate,
        IReadOnlyList<TrackEffectSlot> effects, bool bypass)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(effects);
        if (channels <= 0) throw new ArgumentOutOfRangeException(nameof(channels));
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        if (source.Length % channels != 0) throw new ArgumentException("Die Sample-Anzahl passt nicht zur Kanalzahl.", nameof(source));
        var rendered = source.ToArray();
        if (bypass) return rendered;

        foreach (var effect in effects)
        {
            if (!effect.Enabled) continue;
            if (effect.Vst is { } vst)
            {
                using var stage = AudioDocument.FromSamples(rendered, channels, sampleRate);
                rendered = Vst3OfflineRenderer.Render(vst, stage.CreateSampleProvider(0, rendered.Length / channels),
                    sampleRate, channels, rendered.Length / channels, effect.VstState);
            }
            else
            {
                rendered = NativeEffects.Process(effect.Settings, rendered, channels, sampleRate, effect.Kind);
            }
        }
        return rendered;
    }
}
