using System;
using System.Collections.Generic;
using FluentAssertions;
using NAudio.Vst3;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class VstBrowserViewModelTests
{
    private static Vst3EffectDescriptor MakeEffect(string name) =>
        new(name, "Vendor", $"{name}.vst3", new Vst3ClassInfo(name, name, "Audio Module Class", "Fx", "Vendor", "1.0.0", "VST 3.7"), "Fx");

    private static Vst3InstrumentDescriptor MakeInstrument(string name) =>
        new(name, "Vendor", $"{name}.vst3", new Vst3ClassInfo(name, name, "Audio Module Class", "Instrument", "Vendor", "1.0.0", "VST 3.7"), "Instrument");

    [Fact]
    public void FilterAndPlaceholders_RespondToCatalogAndQuery()
    {
        var vm = new VstBrowserViewModel(new StatusReporter());
        vm.ShouldShowEffectsPlaceholder.Should().BeTrue();
        vm.ShouldShowInstrumentsPlaceholder.Should().BeTrue();

        vm.Effects = new[] { MakeEffect("Pro-Q"), MakeEffect("Valhalla Verb") };
        vm.Instruments = new[] { MakeInstrument("Analog Synth"), MakeInstrument("Drum Rack") };
        vm.ShouldShowEffectsPlaceholder.Should().BeFalse();
        vm.ShouldShowInstrumentsPlaceholder.Should().BeFalse();

        vm.FilterText = "  verb ";
        vm.GetFilteredEffects().Should().ContainSingle().Which.Name.Should().Be("Valhalla Verb");
        vm.GetFilteredInstruments().Should().BeEmpty();
        vm.ShouldShowInstrumentsPlaceholder.Should().BeFalse("placeholder only shows when catalog is empty and query is blank");
    }

    [Fact]
    public void ApplyScanned_PrefersMergedCacheWhenAppropriate_AndReportsHint()
    {
        var status = new StatusReporter();
        var vm = new VstBrowserViewModel(status);

        var fx1 = MakeEffect("EQ");
        var fx2 = MakeEffect("Comp");
        var fxChosen = vm.ApplyScannedEffects(new[] { fx1 }, new[] { fx1, fx2 }, n => $"FX:{n}");
        fxChosen.Should().HaveCount(2);
        status.HintText.Should().Be("FX:2");

        var inst1 = MakeInstrument("SynthA");
        var inst2 = MakeInstrument("SynthB");
        var instChosen = vm.ApplyScannedInstruments(new[] { inst1 }, new[] { inst1, inst2 }, n => $"INST:{n}");
        instChosen.Should().HaveCount(2);
        status.HintText.Should().Be("INST:2");

        vm.FindEffectByName("comp").Should().BeSameAs(fx2);
        vm.FindInstrumentByName("syntha").Should().BeSameAs(inst1);
    }

    [Fact]
    public void RemoveInstrument_UpdatesCatalogSavesCacheAndReportsHint()
    {
        var status = new StatusReporter();
        var vm = new VstBrowserViewModel(status);
        var keep = MakeInstrument("KeepSynth");
        var remove = MakeInstrument("OldSynth");
        vm.Instruments = new[] { keep, remove };

        IReadOnlyList<Vst3InstrumentDescriptor>? saved = null;
        var updated = vm.RemoveInstrument(remove, list => saved = list, name => $"Removed {name}");

        updated.Should().ContainSingle().Which.Should().BeSameAs(keep);
        saved.Should().NotBeNull().And.ContainSingle().Which.Should().BeSameAs(keep);
        status.HintText.Should().Be($"Removed {remove.DisplayName}");
    }
}
