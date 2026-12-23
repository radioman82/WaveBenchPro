using System;
using System.Collections.Generic;
using System.Linq;

namespace WellenEditor;

/// <summary>
/// Owns discovered VST3 effect and instrument catalogs and scan-in-progress state.
/// </summary>
internal sealed class VstCatalogController
{
    public IReadOnlyList<Vst3EffectDescriptor> Effects { get; set; } = Array.Empty<Vst3EffectDescriptor>();
    public bool IsScanningEffects { get; set; }
    public IReadOnlyList<Vst3InstrumentDescriptor> Instruments { get; set; } = Array.Empty<Vst3InstrumentDescriptor>();
    public bool IsScanningInstruments { get; set; }

    public Vst3EffectDescriptor? FindEffectByName(string name) =>
        Effects.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));

    public Vst3InstrumentDescriptor? FindInstrumentByName(string name) =>
        Instruments.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
}