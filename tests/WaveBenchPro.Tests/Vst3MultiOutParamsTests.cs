using System;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class Vst3MultiOutParamsTests
{
    [Fact]
    public void PendingParameterChanges_CoalescesLatestValuePerParamAndDrainsAfterBlock()
    {
        var cw = new System.Runtime.InteropServices.Marshalling.StrategyBasedComWrappers();
        using var changes = new Vst3MultiOutRenderer.PendingParameterChanges(cw);

        changes.HasPending.Should().BeFalse();
        changes.PrepareBlock().Should().Be(0);
        changes.GetParameterCount().Should().Be(0);

        changes.Enqueue(100u, 0.2);
        changes.Enqueue(200u, 0.5);
        changes.Enqueue(100u, 1.4); // Clamped to 1.0, last write wins.
        changes.Enqueue(200u, -0.3); // Clamped to 0.0, last write wins.

        changes.HasPending.Should().BeTrue();
        changes.PrepareBlock().Should().Be(2);
        changes.GetParameterCount().Should().Be(2);
        changes.GetParameterData(0).Should().NotBe(IntPtr.Zero);
        changes.GetParameterData(1).Should().NotBe(IntPtr.Zero);
        changes.GetParameterData(2).Should().Be(IntPtr.Zero);

        changes.ClearBlock();
        changes.GetParameterCount().Should().Be(0);
        changes.HasPending.Should().BeFalse();
        changes.PrepareBlock().Should().Be(0);
    }
}
