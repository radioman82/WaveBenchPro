using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace WaveBenchPro.Mcp;

public enum McpClientTarget
{
    Hermes,
    Codex,
    Antigravity,
    ClaudeDesktop,
    ClaudeCode
}

public sealed record McpInstallResult(string ClientName, string ConfigPath, string CommandLine);

public static class McpClientInstaller
{
    public static (string Command, string[] Args) ResolveServerCommand(WaveBench.Mcp.McpToolset toolset = WaveBench.Mcp.McpToolset.Full)
    {
        var toolsetArgs = toolset == WaveBench.Mcp.McpToolset.Full
            ? Array.Empty<string>()
            : new[] { "--toolset", toolset.ToString().ToLowerInvariant() };
        var baseDir = AppContext.BaseDirectory;
        var mcpExe = Path.Combine(baseDir, "WaveBench.Mcp.exe");
        if (File.Exists(mcpExe))
            return (mcpExe, toolsetArgs);

        var processExe = Environment.ProcessPath ?? Path.Combine(baseDir, "WaveBenchPro.exe");
        var args = new List<string> { "--mcp" };
        args.AddRange(toolsetArgs);
        return (processExe, args.ToArray());
    }

    public static McpInstallResult PreviewInstall(McpClientTarget target, string? userProfileOverride = null, string? appDataOverride = null)
    {
        var userProfile = userProfileOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var appData = appDataOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var (command, args) = ResolveServerCommand();
        var cmdDisplay = args.Length == 0 ? $"\"{command}\"" : $"\"{command}\" {string.Join(" ", args)}";
        return target switch
        {
            McpClientTarget.Antigravity => new("Antigravity", Path.Combine(userProfile, ".gemini", "antigravity", "mcp_config.json"), cmdDisplay),
            McpClientTarget.ClaudeDesktop => new("Claude Desktop", Path.Combine(appData, "Claude", "claude_desktop_config.json"), cmdDisplay),
            McpClientTarget.ClaudeCode => new("Claude Code", Path.Combine(userProfile, ".claude.json"), cmdDisplay),
            McpClientTarget.Codex => new("Codex", Path.Combine(userProfile, ".codex", "config.toml"), cmdDisplay),
            McpClientTarget.Hermes => new("Hermes", Path.Combine(userProfile, ".hermes", "config.yaml"), cmdDisplay),
            _ => throw new ArgumentOutOfRangeException(nameof(target))
        };
    }

    private static void WriteFileAtomicallyWithBackup(string configPath, string content)
    {
        var dir = Path.GetDirectoryName(configPath)!;
        Directory.CreateDirectory(dir);
        if (File.Exists(configPath))
        {
            var backupPath = $"{configPath}.bak-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Copy(configPath, backupPath, overwrite: true);
        }
        var tempPath = Path.Combine(dir, $".{Path.GetFileName(configPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(tempPath, content, new UTF8Encoding(false));
            if (File.Exists(configPath)) File.Replace(tempPath, configPath, null);
            else File.Move(tempPath, configPath);
        }
        finally
        {
            if (File.Exists(tempPath)) try { File.Delete(tempPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    public static McpInstallResult Install(McpClientTarget target, string? userProfileOverride = null, string? appDataOverride = null)
    {
        var userProfile = userProfileOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var appData = appDataOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var (command, args) = ResolveServerCommand();
        var cmdDisplay = args.Length == 0 ? $"\"{command}\"" : $"\"{command}\" {string.Join(" ", args)}";

        return target switch
        {
            McpClientTarget.Antigravity => InstallJsonMcpServer(
                "Antigravity",
                Path.Combine(userProfile, ".gemini", "antigravity", "mcp_config.json"),
                command, args, cmdDisplay),
            McpClientTarget.ClaudeDesktop => InstallJsonMcpServer(
                "Claude Desktop",
                Path.Combine(appData, "Claude", "claude_desktop_config.json"),
                command, args, cmdDisplay),
            McpClientTarget.ClaudeCode => InstallJsonMcpServer(
                "Claude Code",
                Path.Combine(userProfile, ".claude.json"),
                command, args, cmdDisplay),
            McpClientTarget.Codex => InstallCodexToml(
                Path.Combine(userProfile, ".codex", "config.toml"),
                command, args, cmdDisplay),
            McpClientTarget.Hermes => InstallHermes(
                Path.Combine(userProfile, ".hermes", "config.yaml"),
                command, args, cmdDisplay),
            _ => throw new ArgumentOutOfRangeException(nameof(target))
        };
    }

    private static McpInstallResult InstallJsonMcpServer(string clientName, string configPath, string command, string[] args, string cmdDisplay)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
        JsonObject root;
        if (File.Exists(configPath))
        {
            var existing = File.ReadAllText(configPath, Encoding.UTF8);
            try
            {
                root = string.IsNullOrWhiteSpace(existing)
                    ? new JsonObject()
                    : JsonNode.Parse(existing) as JsonObject ?? throw new InvalidDataException("The configuration file does not contain a JSON object.");
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException)
            {
                throw new InvalidDataException($"Invalid JSON configuration in '{configPath}': {ex.Message}", ex);
            }
        }
        else
        {
            root = new JsonObject();
        }

        if (root["mcpServers"] is not JsonObject mcpServers)
        {
            mcpServers = new JsonObject();
            root["mcpServers"] = mcpServers;
        }

        var argsArray = new JsonArray();
        foreach (var a in args) argsArray.Add(a);

        mcpServers["wavebench"] = new JsonObject
        {
            ["command"] = command,
            ["args"] = argsArray
        };

        var options = new JsonSerializerOptions { WriteIndented = true };
        WriteFileAtomicallyWithBackup(configPath, root.ToJsonString(options) + Environment.NewLine);
        return new McpInstallResult(clientName, configPath, cmdDisplay);
    }

    private static McpInstallResult InstallCodexToml(string configPath, string command, string[] args, string cmdDisplay)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
        var existing = File.Exists(configPath) ? File.ReadAllText(configPath, Encoding.UTF8) : "";
        var escapedCmd = command.Replace("\\", "\\\\").Replace("\"", "\\\"");
        var argsToml = args.Length == 0
            ? "[]"
            : "[" + string.Join(", ", Array.ConvertAll(args, a => $"\"{a.Replace("\"", "\\\"")}\"")) + "]";

        var section = $"[mcp_servers.wavebench]\ncommand = \"{escapedCmd}\"\nargs = {argsToml}\n";

        // Remove any existing [mcp_servers.wavebench] section before appending
        var pattern = new Regex(@"(?ms)^\[mcp_servers\.wavebench\]\r?\n.*?(?=^\[|\z)");
        var cleaned = pattern.Replace(existing, "").TrimEnd();
        var updated = string.IsNullOrEmpty(cleaned) ? section : cleaned + Environment.NewLine + Environment.NewLine + section;
        WriteFileAtomicallyWithBackup(configPath, updated);
        return new McpInstallResult("Codex", configPath, cmdDisplay);
    }

    private static McpInstallResult InstallHermes(string configPath, string command, string[] args, string cmdDisplay)
    {
        // Try hermes CLI first if available on PATH, otherwise update ~/.hermes/config.yaml directly
        try
        {
            var cliArgs = args.Length == 0
                ? $"mcp add wavebench --command \"{command}\""
                : $"mcp add wavebench --command \"{command}\" --args {string.Join(" ", args)}";
            var psi = new ProcessStartInfo
            {
                FileName = "hermes",
                Arguments = cliArgs,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var proc = Process.Start(psi);
            if (proc is not null && proc.WaitForExit(5000) && proc.ExitCode == 0)
            {
                return new McpInstallResult("Hermes (CLI)", configPath, $"hermes {cliArgs}");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Hermes CLI fallback to config.yaml: {ex.Message}");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
        var existing = File.Exists(configPath) ? File.ReadAllText(configPath, Encoding.UTF8) : "";
        var escapedCmd = command.Replace("\\", "\\\\").Replace("\"", "\\\"");
        var yamlArgs = args.Length == 0
            ? "[]"
            : "[" + string.Join(", ", Array.ConvertAll(args, a => $"\"{a}\"")) + "]";
        var entry = $"  wavebench:\n    command: \"{escapedCmd}\"\n    args: {yamlArgs}\n";

        if (!Regex.IsMatch(existing, @"(?m)^mcp_servers:\s*$"))
        {
            var prefix = string.IsNullOrWhiteSpace(existing) ? "" : existing.TrimEnd() + Environment.NewLine + Environment.NewLine;
            WriteFileAtomicallyWithBackup(configPath, prefix + "mcp_servers:\n" + entry);
        }
        else
        {
            var withoutOld = Regex.Replace(existing, @"(?ms)^  wavebench:\r?\n(?:    .*\r?\n)*", "");
            var updated = Regex.Replace(withoutOld, @"(?m)^mcp_servers:\s*\r?\n", "mcp_servers:\n" + entry);
            WriteFileAtomicallyWithBackup(configPath, updated);
        }

        return new McpInstallResult("Hermes", configPath, cmdDisplay);
    }
}