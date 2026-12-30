using System;
using System.IO;
using System.Linq;
using FluentAssertions;
using WaveBenchPro.Mcp;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class CrashLogAndMcpBackupTests
{
    [Fact]
    public void LogCrash_AppendsBelowLimit_AndRotatesToDotOneAboveOneMegabyte()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"wb-crash-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var logPath = Path.Combine(dir, "crash.log");
            var backupPath = logPath + ".1";

            // Below 1 MiB threshold: appends in place, no backup created.
            App.LogCrash("TestKind1", new InvalidOperationException("first error"), logPath);
            File.Exists(logPath).Should().BeTrue();
            File.Exists(backupPath).Should().BeFalse();

            // Grow past 1 MiB to trigger rotation.
            var seed = new string('X', 1024 * 1024 + 128);
            File.WriteAllText(logPath, seed);

            var nested = new InvalidOperationException("outer failure", new IOException("inner disk error"));
            var returnedPath = App.LogCrash("TestKind2", nested, logPath);

            returnedPath.Should().Be(logPath);
            File.Exists(backupPath).Should().BeTrue();
            File.ReadAllText(backupPath).Should().Be(seed);

            var rotatedContent = File.ReadAllText(logPath);
            rotatedContent.Length.Should().BeLessThan(8192);
            rotatedContent.Should().Contain("TestKind2");
            rotatedContent.Should().Contain("outer failure");
            rotatedContent.Should().Contain("inner disk error");
            rotatedContent.Should().NotContain(seed);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void McpClientInstaller_CreatesExactBackupAndPreservesExistingEntries_Json()
    {
        var userRoot = Path.Combine(Path.GetTempPath(), $"wb-mcp-bak-{Guid.NewGuid():N}");
        var configDir = Path.Combine(userRoot, ".gemini", "antigravity");
        Directory.CreateDirectory(configDir);
        try
        {
            var configPath = Path.Combine(configDir, "mcp_config.json");
            const string original = """{"mcpServers":{"other":{"command":"other-exe","args":[]}}}""";
            File.WriteAllText(configPath, original);

            var result = McpClientInstaller.Install(McpClientTarget.Antigravity, userProfileOverride: userRoot, appDataOverride: userRoot);
            result.ConfigPath.Should().Be(configPath);

            var backups = Directory.GetFiles(configDir, "mcp_config.json.bak-*");
            backups.Should().ContainSingle();
            File.ReadAllText(backups[0]).Should().Be(original);

            var updated = File.ReadAllText(configPath);
            updated.Should().Contain("\"other\"");
            updated.Should().Contain("\"wavebench\"");
            Directory.GetFiles(configDir, "*.tmp").Should().BeEmpty();
        }
        finally
        {
            Directory.Delete(userRoot, recursive: true);
        }
    }

    [Fact]
    public void McpClientInstaller_CreatesExactBackupAndPreservesExistingEntries_TomlAndYaml()
    {
        var userRoot = Path.Combine(Path.GetTempPath(), $"wb-mcp-bak2-{Guid.NewGuid():N}");
        var codexDir = Path.Combine(userRoot, ".codex");
        var hermesDir = Path.Combine(userRoot, ".hermes");
        Directory.CreateDirectory(codexDir);
        Directory.CreateDirectory(hermesDir);
        try
        {
            var tomlPath = Path.Combine(codexDir, "config.toml");
            const string originalToml = "model = \"gpt-5\"\n";
            File.WriteAllText(tomlPath, originalToml);
            McpClientInstaller.Install(McpClientTarget.Codex, userProfileOverride: userRoot, appDataOverride: userRoot);

            var tomlBackups = Directory.GetFiles(codexDir, "config.toml.bak-*");
            tomlBackups.Should().ContainSingle();
            File.ReadAllText(tomlBackups[0]).Should().Be(originalToml);
            var updatedToml = File.ReadAllText(tomlPath);
            updatedToml.Should().Contain("model = \"gpt-5\"");
            updatedToml.Should().Contain("mcp_servers.wavebench");
            Directory.GetFiles(codexDir, "*.tmp").Should().BeEmpty();

            var yamlPath = Path.Combine(hermesDir, "config.yaml");
            const string originalYaml = "theme: dark\nmcp_servers:\n  existing:\n    command: foo\n";
            File.WriteAllText(yamlPath, originalYaml);
            McpClientInstaller.Install(McpClientTarget.Hermes, userProfileOverride: userRoot, appDataOverride: userRoot);

            var yamlBackups = Directory.GetFiles(hermesDir, "config.yaml.bak-*");
            yamlBackups.Should().ContainSingle();
            File.ReadAllText(yamlBackups[0]).Should().Be(originalYaml);
            var updatedYaml = File.ReadAllText(yamlPath);
            updatedYaml.Should().Contain("theme: dark");
            updatedYaml.Should().Contain("existing:");
            updatedYaml.Should().Contain("wavebench:");
            Directory.GetFiles(hermesDir, "*.tmp").Should().BeEmpty();
        }
        finally
        {
            Directory.Delete(userRoot, recursive: true);
        }
    }
}
