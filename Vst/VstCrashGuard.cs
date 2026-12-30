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
        try
        {
            var path = BreadcrumbPath(dirOverride);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var payload = new PendingCrash(Path.GetFullPath(pluginPath), pluginName, DateTime.UtcNow);
            File.WriteAllText(path, JsonSerializer.Serialize(payload));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppDialog.TraceCatch(ex, "VstCrashGuard.BeginLoad");
        }
    }

    public static void EndLoad(string? dirOverride = null)
    {
        ClearPendingCrash(dirOverride);
    }

    public static PendingCrash? ReadPendingCrash(string? dirOverride = null)
    {
        var path = BreadcrumbPath(dirOverride);
        try
        {
            if (!File.Exists(path)) return null;
            return JsonSerializer.Deserialize<PendingCrash>(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return null;
        }
    }

    public static void ClearPendingCrash(string? dirOverride = null)
    {
        var path = BreadcrumbPath(dirOverride);
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppDialog.TraceCatch(ex, "VstCrashGuard.ClearPendingCrash");
        }
    }

    public static IReadOnlyList<string> ListQuarantined(string? dirOverride = null)
    {
        var path = QuarantinePath(dirOverride);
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

    public static bool IsQuarantined(string? pluginPath, string? dirOverride = null)
    {
        if (string.IsNullOrWhiteSpace(pluginPath)) return false;
        var full = NormalizePath(pluginPath);
        return ListQuarantined(dirOverride).Any(p => string.Equals(NormalizePath(p), full, StringComparison.OrdinalIgnoreCase));
    }

    public static void Quarantine(string pluginPath, string? dirOverride = null)
    {
        if (string.IsNullOrWhiteSpace(pluginPath)) return;
        var path = QuarantinePath(dirOverride);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var full = NormalizePath(pluginPath);
            var items = ListQuarantined(dirOverride).ToList();
            if (!items.Any(p => string.Equals(NormalizePath(p), full, StringComparison.OrdinalIgnoreCase)))
            {
                items.Add(full);
                File.WriteAllText(path, JsonSerializer.Serialize(items, new JsonSerializerOptions { WriteIndented = true }));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppDialog.TraceCatch(ex, "VstCrashGuard.Quarantine");
        }
    }

    public static void Unquarantine(string pluginPath, string? dirOverride = null)
    {
        if (string.IsNullOrWhiteSpace(pluginPath)) return;
        var path = QuarantinePath(dirOverride);
        try
        {
            var full = NormalizePath(pluginPath);
            var items = ListQuarantined(dirOverride)
                .Where(p => !string.Equals(NormalizePath(p), full, StringComparison.OrdinalIgnoreCase))
                .ToList();
            File.WriteAllText(path, JsonSerializer.Serialize(items, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppDialog.TraceCatch(ex, "VstCrashGuard.Unquarantine");
        }
    }

    private static string NormalizePath(string path)
    {
        try { return Path.GetFullPath(path); }
        catch (ArgumentException) { return path.Trim(); }
    }
}