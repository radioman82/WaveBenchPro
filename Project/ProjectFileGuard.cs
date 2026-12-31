using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace WaveBenchPro;

/// <summary>
/// Advisory sidecar lock and external-modification stamp helper for .wbproj files.
/// Helps prevent silent overwrites when both the GUI and a headless MCP process access the same project.
/// </summary>
internal static class ProjectFileGuard
{
    public sealed record FileStamp(DateTime LastWriteTimeUtc, long Length);

    public sealed record ProjectLockInfo(
        int Pid,
        string Host,
        string Mode,
        DateTime Utc,
        DateTime? ProcessStartTimeUtc = null);

    public static string GetLockPath(string projectPath) => projectPath + ".lock";

    public static FileStamp? GetStamp(string? projectPath)
    {
        if (string.IsNullOrWhiteSpace(projectPath)) return null;
        try
        {
            var info = new FileInfo(projectPath);
            if (!info.Exists) return null;
            return new FileStamp(info.LastWriteTimeUtc, info.Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    public static bool HasChangedExternally(string? projectPath, FileStamp? expectedStamp)
    {
        if (expectedStamp is null || string.IsNullOrWhiteSpace(projectPath)) return false;
        var current = GetStamp(projectPath);
        if (current is null) return false;
        return current.Length != expectedStamp.Length ||
               Math.Abs((current.LastWriteTimeUtc - expectedStamp.LastWriteTimeUtc).TotalMilliseconds) > 50;
    }

    public static void AcquireLock(
        string projectPath,
        string mode,
        int? pidOverride = null,
        string? hostOverride = null,
        DateTime? processStartTimeUtcOverride = null)
    {
        if (string.IsNullOrWhiteSpace(projectPath)) return;
        try
        {
            var pid = pidOverride ?? Environment.ProcessId;
            var host = string.IsNullOrWhiteSpace(hostOverride) ? Environment.MachineName : hostOverride;
            var startTimeUtc = processStartTimeUtcOverride ?? (pidOverride is null ? TryGetProcessStartTimeUtc(pid) : null);
            var lockInfo = new ProjectLockInfo(
                pid,
                host,
                mode,
                DateTime.UtcNow,
                startTimeUtc);
            var json = JsonSerializer.Serialize(lockInfo);
            WriteFileAtomic(GetLockPath(projectPath), json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            DiagnosticsLog.TraceCatch(ex, "ProjectFileGuard.AcquireLock");
        }
    }

    public static void ReleaseLock(string? projectPath, int? pidOverride = null, string? hostOverride = null)
    {
        if (string.IsNullOrWhiteSpace(projectPath)) return;
        var lockPath = GetLockPath(projectPath);
        if (!File.Exists(lockPath)) return;
        try
        {
            var pid = pidOverride ?? Environment.ProcessId;
            var host = string.IsNullOrWhiteSpace(hostOverride) ? Environment.MachineName : hostOverride;
            var existing = ReadLockRaw(lockPath);
            if (existing is not null)
            {
                var sameHost = string.IsNullOrWhiteSpace(existing.Host) ||
                               string.Equals(existing.Host, host, StringComparison.OrdinalIgnoreCase);
                if (!sameHost || existing.Pid != pid) return;
            }
            File.Delete(lockPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            DiagnosticsLog.TraceCatch(ex, "ProjectFileGuard.ReleaseLock");
        }
    }

    public static ProjectLockInfo? ReadActiveOtherLock(
        string projectPath,
        int? currentPidOverride = null,
        Func<int, bool>? isProcessAlive = null,
        string? currentHostOverride = null,
        Func<int, DateTime?>? getProcessStartTimeUtc = null)
    {
        if (string.IsNullOrWhiteSpace(projectPath)) return null;
        var lockPath = GetLockPath(projectPath);
        var info = ReadLockRaw(lockPath);
        if (info is null) return null;

        var currentHost = string.IsNullOrWhiteSpace(currentHostOverride) ? Environment.MachineName : currentHostOverride;
        if (!string.IsNullOrWhiteSpace(info.Host) &&
            !string.Equals(info.Host, currentHost, StringComparison.OrdinalIgnoreCase))
        {
            // Lock belongs to another machine (e.g. synced folder / network share); treat as active.
            return info;
        }

        var currentPid = currentPidOverride ?? Environment.ProcessId;
        if (info.Pid == currentPid) return null;

        var aliveCheck = isProcessAlive ?? DefaultIsProcessAlive;
        if (!aliveCheck(info.Pid)) return null;

        if (info.ProcessStartTimeUtc is { } expectedStart)
        {
            var startGetter = getProcessStartTimeUtc ?? TryGetProcessStartTimeUtc;
            var actualStart = startGetter(info.Pid);
            if (actualStart is { } observedStart &&
                Math.Abs((observedStart - expectedStart).TotalSeconds) > 2.0)
            {
                // PID was reused by a different process after the lock owner exited.
                return null;
            }
        }

        return info;
    }

    private static void WriteFileAtomic(string path, string content)
    {
        var tmpPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tmpPath, content);
            File.Move(tmpPath, path, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tmpPath)) File.Delete(tmpPath);
            }
            catch (Exception cleanupEx) when (cleanupEx is IOException or UnauthorizedAccessException)
            {
                DiagnosticsLog.TraceCatch(cleanupEx, "ProjectFileGuard.WriteFileAtomic.Cleanup");
            }
            throw;
        }
    }

    private static ProjectLockInfo? ReadLockRaw(string lockPath)
    {
        try
        {
            if (!File.Exists(lockPath)) return null;
            return JsonSerializer.Deserialize<ProjectLockInfo>(File.ReadAllText(lockPath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return null;
        }
    }

    private static DateTime? TryGetProcessStartTimeUtc(int pid)
    {
        try
        {
            using var proc = Process.GetProcessById(pid);
            return proc.StartTime.ToUniversalTime();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return null;
        }
    }

    private static bool DefaultIsProcessAlive(int pid)
    {
        try
        {
            using var proc = Process.GetProcessById(pid);
            return !proc.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}