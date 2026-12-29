namespace WaveBenchPro;

/// <summary>Central registry of optional third-party vendor adapters kept outside Audio/, Vst/, and Project/.</summary>
internal static class VendorRegistry
{
    public static IReadOnlyList<IVstPresetCatalogProvider> CreatePresetCatalogProviders() =>
    [
        new ArturiaCsvPresetCatalogProvider()
    ];

    internal static IReadOnlyList<ICatalogPresetProvider> CreateCatalogPresetProviders() =>
    [
        new ArturiaCatalogProvider()
    ];

    /// <summary>Optional vendor-specific plugin name hints for Key-Map / drum-kit detection.</summary>
    internal static IReadOnlyList<string> AdditionalKeyMapKeywords { get; } =
    [
        "wavestation", "halion", "groove agent"
    ];
}