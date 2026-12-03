using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace WellenEditor.Mcp;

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
    public static (string Command, string[] Args) ResolveServerCommand()
    {
        var baseDir = AppContext.BaseDirectory;
        var mcpExe = Path.Combine(baseDir, "WaveBench.Mcp.exe");
        if (File.Exists(mcpExe))
            return (mcpExe, Array.Empty<string>());

        var processExe = Environment.ProcessPath ?? Path.Combine(baseDir, "WaveBenchPro.exe");
        return (processExe, new[] { "--mcp" });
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
            root = string.IsNullOrWhiteSpace(existing)
                ? new JsonObject()
                : JsonNode.Parse(existing) as JsonObject ?? new JsonObject();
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
        File.WriteAllText(configPath, root.ToJsonString(options) + Environment.NewLine, Encoding.UTF8);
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
        File.WriteAllText(configPath, updated, Encoding.UTF8);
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
        catch { }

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
            File.WriteAllText(configPath, prefix + "mcp_servers:\n" + entry, Encoding.UTF8);
        }
        else
        {
            var withoutOld = Regex.Replace(existing, @"(?ms)^  wavebench:\r?\n(?:    .*\r?\n)*", "");
            var updated = Regex.Replace(withoutOld, @"(?m)^mcp_servers:\s*\r?\n", "mcp_servers:\n" + entry);
            File.WriteAllText(configPath, updated, Encoding.UTF8);
        }

        return new McpInstallResult("Hermes", configPath, cmdDisplay);
    }
}
