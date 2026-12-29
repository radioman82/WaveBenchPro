namespace WaveBenchPro;

/// <summary>
/// Presentation logic and observable state for the VST3 effect/instrument browser catalog,
/// filtering, scan state, and instrument removal. Free of WPF control/window/dialog dependencies.
/// </summary>
internal sealed class VstBrowserViewModel : ObservableObject
{
    private readonly VstCatalogController controller;
    private readonly IStatusReporter statusReporter;
    private string filterText = string.Empty;

    internal VstBrowserViewModel(
        IStatusReporter statusReporter,
        VstCatalogController? controller = null)
    {
        this.statusReporter = statusReporter ?? throw new ArgumentNullException(nameof(statusReporter));
        this.controller = controller ?? new VstCatalogController();
    }

    public VstCatalogController Controller => controller;

    public IReadOnlyList<Vst3EffectDescriptor> Effects
    {
        get => controller.Effects;
        set
        {
            controller.Effects = value ?? Array.Empty<Vst3EffectDescriptor>();
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShouldShowEffectsPlaceholder));
        }
    }

    public IReadOnlyList<Vst3InstrumentDescriptor> Instruments
    {
        get => controller.Instruments;
        set
        {
            controller.Instruments = value ?? Array.Empty<Vst3InstrumentDescriptor>();
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShouldShowInstrumentsPlaceholder));
        }
    }

    public bool IsScanningEffects
    {
        get => controller.IsScanningEffects;
        set
        {
            if (controller.IsScanningEffects == value) return;
            controller.IsScanningEffects = value;
            OnPropertyChanged();
        }
    }

    public bool IsScanningInstruments
    {
        get => controller.IsScanningInstruments;
        set
        {
            if (controller.IsScanningInstruments == value) return;
            controller.IsScanningInstruments = value;
            OnPropertyChanged();
        }
    }

    public string FilterText
    {
        get => filterText;
        set
        {
            var next = value?.Trim() ?? string.Empty;
            if (string.Equals(filterText, next, StringComparison.Ordinal)) return;
            filterText = next;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShouldShowEffectsPlaceholder));
            OnPropertyChanged(nameof(ShouldShowInstrumentsPlaceholder));
        }
    }

    public bool ShouldShowEffectsPlaceholder => filterText.Length == 0 && controller.Effects.Count == 0;
    public bool ShouldShowInstrumentsPlaceholder => filterText.Length == 0 && controller.Instruments.Count == 0;

    public IReadOnlyList<Vst3EffectDescriptor> GetFilteredEffects() =>
        filterText.Length == 0
            ? controller.Effects
            : controller.Effects.Where(item => item.DisplayName.Contains(filterText, StringComparison.OrdinalIgnoreCase)).ToList();

    public IReadOnlyList<Vst3InstrumentDescriptor> GetFilteredInstruments() =>
        filterText.Length == 0
            ? controller.Instruments
            : controller.Instruments.Where(item => item.DisplayName.Contains(filterText, StringComparison.OrdinalIgnoreCase)).ToList();

    public Vst3EffectDescriptor? FindEffectByName(string name) => controller.FindEffectByName(name);
    public Vst3InstrumentDescriptor? FindInstrumentByName(string name) => controller.FindInstrumentByName(name);

    public IReadOnlyList<Vst3EffectDescriptor> ApplyScannedEffects(
        IReadOnlyList<Vst3EffectDescriptor> scanned,
        IReadOnlyList<Vst3EffectDescriptor> cachedMerged,
        Func<int, string> formatAvailableHint)
    {
        var chosen = cachedMerged.Count > scanned.Count ? cachedMerged : scanned;
        Effects = chosen;
        statusReporter.ReportHint(formatAvailableHint(chosen.Count));
        return chosen;
    }

    public IReadOnlyList<Vst3InstrumentDescriptor> ApplyScannedInstruments(
        IReadOnlyList<Vst3InstrumentDescriptor> scanned,
        IReadOnlyList<Vst3InstrumentDescriptor> cachedMerged,
        Func<int, string> formatAvailableHint)
    {
        var chosen = cachedMerged.Count > 0 ? cachedMerged : scanned;
        Instruments = chosen;
        statusReporter.ReportHint(formatAvailableHint(chosen.Count));
        return chosen;
    }

    public IReadOnlyList<Vst3InstrumentDescriptor> RemoveInstrument(
        Vst3InstrumentDescriptor descriptor,
        Action<IReadOnlyList<Vst3InstrumentDescriptor>> saveCache,
        Func<string, string> formatRemovedHint)
    {
        var updated = controller.Instruments.Where(item => !ReferenceEquals(item, descriptor)).ToList();
        Instruments = updated;
        saveCache(updated);
        statusReporter.ReportHint(formatRemovedHint(descriptor.DisplayName));
        return updated;
    }
}