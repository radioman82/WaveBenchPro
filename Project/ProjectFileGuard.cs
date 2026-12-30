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

    public sealed record ProjectLockInfo(int Pid, string Host, string Mode, DateTime Utc);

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

    public static void AcquireLock(string projectPath, string mode, int? pidOverride = null)
    {
        if (string.IsNullOrWhiteSpace(projectPath)) return;
        try
        {
            var lockInfo = new ProjectLockInfo(
                pidOverride ?? Environment.ProcessId,
                Environment.MachineName,
                mode,
                DateTime.UtcNow);
            var json = JsonSerializer.Serialize(lockInfo);
            File.WriteAllText(GetLockPath(projectPath), json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppDialog.TraceCatch(ex, "ProjectFileGuard.AcquireLock");
        }
    }

    public static void ReleaseLock(string? projectPath, int? pidOverride = null)
    {
        if (string.IsNullOrWhiteSpace(projectPath)) return;
        var lockPath = GetLockPath(projectPath);
        if (!File.Exists(lockPath)) return;
        try
        {
            var pid = pidOverride ?? Environment.ProcessId;
            var existing = ReadLockRaw(lockPath);
            if (existing is not null && existing.Pid != pid) return;
            File.Delete(lockPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppDialog.TraceCatch(ex, "ProjectFileGuard.ReleaseLock");
        }
    }

    public static ProjectLockInfo? ReadActiveOtherLock(string projectPath, int? currentPidOverride = null, Func<int, bool>? isProcessAlive = null)
    {
        if (string.IsNullOrWhiteSpace(projectPath)) return null;
        var lockPath = GetLockPath(projectPath);
        var info = ReadLockRaw(lockPath);
        if (info is null) return null;

        var currentPid = currentPidOverride ?? Environment.ProcessId;
        if (info.Pid == currentPid) return null;

        var aliveCheck = isProcessAlive ?? DefaultIsProcessAlive;
        return aliveCheck(info.Pid) ? info : null;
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