using System;
using System.IO;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class ProjectFileGuardTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"wb_guard_{Guid.NewGuid():N}");

    public ProjectFileGuardTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void HasChangedExternally_DetectsTimestampOrLengthChanges()
    {
        var path = Path.Combine(_dir, "song.wbproj");
        File.WriteAllText(path, "{\"v\":1}");
        var stamp = ProjectFileGuard.GetStamp(path);
        stamp.Should().NotBeNull();

        ProjectFileGuard.HasChangedExternally(path, stamp).Should().BeFalse();

        File.WriteAllText(path, "{\"v\":1,\"tracks\":[]}");
        ProjectFileGuard.HasChangedExternally(path, stamp).Should().BeTrue();
    }

    [Fact]
    public void AdvisoryLock_IgnoresSelfAndDeadPids_DetectsLiveOtherPid()
    {
        var path = Path.Combine(_dir, "song.wbproj");
        File.WriteAllText(path, "{}");

        ProjectFileGuard.AcquireLock(path, "gui", pidOverride: 4242);
        ProjectFileGuard.ReadActiveOtherLock(path, currentPidOverride: 4242, isProcessAlive: _ => true).Should().BeNull();
        ProjectFileGuard.ReadActiveOtherLock(path, currentPidOverride: 9999, isProcessAlive: _ => false).Should().BeNull();

        var active = ProjectFileGuard.ReadActiveOtherLock(path, currentPidOverride: 9999, isProcessAlive: pid => pid == 4242);
        active.Should().NotBeNull();
        active!.Pid.Should().Be(4242);
        active.Mode.Should().Be("gui");

        // Wrong PID must not delete another owner's lock
        ProjectFileGuard.ReleaseLock(path, pidOverride: 9999);
        File.Exists(ProjectFileGuard.GetLockPath(path)).Should().BeTrue();

        ProjectFileGuard.ReleaseLock(path, pidOverride: 4242);
        File.Exists(ProjectFileGuard.GetLockPath(path)).Should().BeFalse();
    }

    [Fact]
    public void AdvisoryLock_TreatsDifferentHostAsActiveAndProtectsRelease()
    {
        var path = Path.Combine(_dir, "shared.wbproj");
        File.WriteAllText(path, "{}");

        ProjectFileGuard.AcquireLock(path, "gui", pidOverride: 1234, hostOverride: "OTHER-PC");

        // Even with the same PID or dead local PID check, a lock owned by another host stays active.
        var active = ProjectFileGuard.ReadActiveOtherLock(
            path,
            currentPidOverride: 1234,
            isProcessAlive: _ => false,
            currentHostOverride: "THIS-PC");
        active.Should().NotBeNull();
        active!.Host.Should().Be("OTHER-PC");

        // Same PID on a different host must not delete the remote lock.
        ProjectFileGuard.ReleaseLock(path, pidOverride: 1234, hostOverride: "THIS-PC");
        File.Exists(ProjectFileGuard.GetLockPath(path)).Should().BeTrue();

        ProjectFileGuard.ReleaseLock(path, pidOverride: 1234, hostOverride: "OTHER-PC");
        File.Exists(ProjectFileGuard.GetLockPath(path)).Should().BeFalse();
    }

    [Fact]
    public void AdvisoryLock_IgnoresStaleLockOnPidReuse()
    {
        var path = Path.Combine(_dir, "reused.wbproj");
        File.WriteAllText(path, "{}");
        var originalStart = new DateTime(2026, 12, 30, 8, 0, 0, DateTimeKind.Utc);
        var reusedStart = originalStart.AddHours(2);

        ProjectFileGuard.AcquireLock(
            path,
            "mcp",
            pidOverride: 5555,
            hostOverride: "THIS-PC",
            processStartTimeUtcOverride: originalStart);

        ProjectFileGuard.ReadActiveOtherLock(
            path,
            currentPidOverride: 9999,
            isProcessAlive: pid => pid == 5555,
            currentHostOverride: "THIS-PC",
            getProcessStartTimeUtc: _ => reusedStart).Should().BeNull();

        ProjectFileGuard.ReadActiveOtherLock(
            path,
            currentPidOverride: 9999,
            isProcessAlive: pid => pid == 5555,
            currentHostOverride: "THIS-PC",
            getProcessStartTimeUtc: _ => originalStart).Should().NotBeNull();
    }
}
