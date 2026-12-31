using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace WaveBenchPro;

/// <summary>
/// Writes a crash breadcrumb before loading a third-party VST3 plugin in-process and manages
/// a persistent quarantine list so repeatedly crashing plugins can be skipped on subsequent launches.
/// </summary>
internal static class VstCrashGuard
{
    public sealed record PendingCrash(string PluginPath, string PluginName, DateTime Utc);

    private static readonly object Sync = new();
    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    private static string DefaultDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WaveBenchPro");

    private static string BreadcrumbPath(string? dirOverride) =>
        Path.Combine(dirOverride ?? DefaultDir, "active_live_plugin.json");

    private static string QuarantinePath(string? dirOverride) =>
        Path.Combine(dirOverride ?? DefaultDir, "quarantined_plugins.json");

    public static void BeginLoad(string pluginPath, string pluginName, string? dirOverride = null)
    {
        if (string.IsNullOrWhiteSpace(pluginPath)) return;
        lock (Sync)
        {
            try
            {
                var path = BreadcrumbPath(dirOverride);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var full = NormalizePath(pluginPath);
                var items = ReadPendingCrashesUnsafe(path)
                    .Where(p => !string.Equals(NormalizePath(p.PluginPath), full, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                items.Add(new PendingCrash(full, pluginName, DateTime.UtcNow));
                WriteFileAtomic(path, JsonSerializer.Serialize(items));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                DiagnosticsLog.TraceCatch(ex, "VstCrashGuard.BeginLoad");
            }
        }
    }

    public static void EndLoad(string? dirOverride = null)
    {
        ClearPendingCrash(dirOverride);
    }

    public static void EndLoadPlugin(string pluginPath, string? dirOverride = null)
    {
        if (string.IsNullOrWhiteSpace(pluginPath)) return;
        lock (Sync)
        {
            var path = BreadcrumbPath(dirOverride);
            try
            {
                if (!File.Exists(path)) return;
                var full = NormalizePath(pluginPath);
                var remaining = ReadPendingCrashesUnsafe(path)
                    .Where(p => !string.Equals(NormalizePath(p.PluginPath), full, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (remaining.Count == 0)
                    File.Delete(path);
                else
                    WriteFileAtomic(path, JsonSerializer.Serialize(remaining));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                DiagnosticsLog.TraceCatch(ex, "VstCrashGuard.EndLoadPlugin");
            }
        }
    }

    public static PendingCrash? ReadPendingCrash(string? dirOverride = null)
    {
        var items = ReadPendingCrashes(dirOverride);
        return items.Count == 0 ? null : items.OrderByDescending(p => p.Utc).First();
    }

    public static IReadOnlyList<PendingCrash> ReadPendingCrashes(string? dirOverride = null)
    {
        lock (Sync)
        {
            return ReadPendingCrashesUnsafe(BreadcrumbPath(dirOverride));
        }
    }

    public static void ClearPendingCrash(string? dirOverride = null)
    {
        lock (Sync)
        {
            var path = BreadcrumbPath(dirOverride);
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                DiagnosticsLog.TraceCatch(ex, "VstCrashGuard.ClearPendingCrash");
            }
        }
    }

    public static IReadOnlyList<string> ListQuarantined(string? dirOverride = null)
    {
        lock (Sync)
        {
            return ListQuarantinedUnsafe(QuarantinePath(dirOverride));
        }
    }

    public static bool IsQuarantined(string? pluginPath, string? dirOverride = null)
    {
        if (string.IsNullOrWhiteSpace(pluginPath)) return false;
        var full = NormalizePath(pluginPath);
        return ListQuarantined(dirOverride).Any(p => string.Equals(NormalizePath(p), full, StringComparison.OrdinalIgnoreCase));
    }

    public static void Quarantine(string pluginPath, string? dirOverride = null)
    {
        if (string.IsNullOrWhiteSpace(pluginPath)) return;
        lock (Sync)
        {
            var path = QuarantinePath(dirOverride);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var full = NormalizePath(pluginPath);
                var items = ListQuarantinedUnsafe(path).ToList();
                if (!items.Any(p => string.Equals(NormalizePath(p), full, StringComparison.OrdinalIgnoreCase)))
                {
                    items.Add(full);
                    WriteFileAtomic(path, JsonSerializer.Serialize(items, IndentedJson));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                DiagnosticsLog.TraceCatch(ex, "VstCrashGuard.Quarantine");
            }
        }
    }

    public static void Unquarantine(string pluginPath, string? dirOverride = null)
    {
        if (string.IsNullOrWhiteSpace(pluginPath)) return;
        lock (Sync)
        {
            var path = QuarantinePath(dirOverride);
            try
            {
                var full = NormalizePath(pluginPath);
                var items = ListQuarantinedUnsafe(path)
                    .Where(p => !string.Equals(NormalizePath(p), full, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                WriteFileAtomic(path, JsonSerializer.Serialize(items, IndentedJson));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                DiagnosticsLog.TraceCatch(ex, "VstCrashGuard.Unquarantine");
            }
        }
    }

    private static IReadOnlyList<PendingCrash> ReadPendingCrashesUnsafe(string path)
    {
        try
        {
            if (!File.Exists(path)) return Array.Empty<PendingCrash>();
            var json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json)) return Array.Empty<PendingCrash>();

            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                var list = JsonSerializer.Deserialize<List<PendingCrash>>(json);
                return list?.Where(p => !string.IsNullOrWhiteSpace(p.PluginPath)).ToList()
                    ?? (IReadOnlyList<PendingCrash>)Array.Empty<PendingCrash>();
            }
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                var single = JsonSerializer.Deserialize<PendingCrash>(json);
                return single is not null && !string.IsNullOrWhiteSpace(single.PluginPath)
                    ? new[] { single }
                    : Array.Empty<PendingCrash>();
            }
            return Array.Empty<PendingCrash>();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return Array.Empty<PendingCrash>();
        }
    }

    private static IReadOnlyList<string> ListQuarantinedUnsafe(string path)
    {
        try
        {
            if (!File.Exists(path)) return Array.Empty<string>();
            var list = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(path));
            return list?.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                ?? (IReadOnlyList<string>)Array.Empty<string>();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return Array.Empty<string>();
        }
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
                DiagnosticsLog.TraceCatch(cleanupEx, "VstCrashGuard.WriteFileAtomic.Cleanup");
            }
            throw;
        }
    }

    private static string NormalizePath(string path)
    {
        try { return Path.GetFullPath(path); }
        catch (ArgumentException) { return path.Trim(); }
    }
}