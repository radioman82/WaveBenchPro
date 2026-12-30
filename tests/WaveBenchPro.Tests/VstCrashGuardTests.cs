using System;
using System.IO;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class VstCrashGuardTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"wb_vstguard_{Guid.NewGuid():N}");

    public VstCrashGuardTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Breadcrumb_RoundtripsAndClearsOnEndLoad()
    {
        var pluginPath = Path.Combine(_dir, "FlakySynth.vst3");
        VstCrashGuard.ReadPendingCrash(_dir).Should().BeNull();

        VstCrashGuard.BeginLoad(pluginPath, "Flaky Synth", _dir);
        var pending = VstCrashGuard.ReadPendingCrash(_dir);
        pending.Should().NotBeNull();
        pending!.PluginName.Should().Be("Flaky Synth");
        pending.PluginPath.Should().Be(Path.GetFullPath(pluginPath));

        VstCrashGuard.EndLoad(_dir);
        VstCrashGuard.ReadPendingCrash(_dir).Should().BeNull();
    }

    [Fact]
    public void Quarantine_PersistsDeduplicatesAndUnquarantines()
    {
        var pluginPath = Path.Combine(_dir, "Broken.vst3");
        VstCrashGuard.IsQuarantined(pluginPath, _dir).Should().BeFalse();

        VstCrashGuard.Quarantine(pluginPath, _dir);
        VstCrashGuard.Quarantine(pluginPath, _dir);
        VstCrashGuard.ListQuarantined(_dir).Should().ContainSingle();
        VstCrashGuard.IsQuarantined(pluginPath, _dir).Should().BeTrue();

        VstCrashGuard.Unquarantine(pluginPath, _dir);
        VstCrashGuard.IsQuarantined(pluginPath, _dir).Should().BeFalse();
    }
}
