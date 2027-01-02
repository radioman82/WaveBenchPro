using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using WaveBenchPro;

namespace WaveBench.Producer;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Length == 0 || args.Contains("--help") || args.Contains("-h"))
        {
            PrintUsage();
            return 0;
        }

        try
        {
            var initIdx = Array.FindIndex(args, a => string.Equals(a, "--init-config", StringComparison.OrdinalIgnoreCase));
            if (initIdx >= 0 && initIdx + 1 < args.Length)
            {
                var path = args[initIdx + 1];
                new ProducerConfig().Save(path);
                Console.WriteLine($"Wrote template config: {path}");
                Console.WriteLine("Set planner.model and api_key_env (or api_key_dpapi_file) before running.");
                return 0;
            }

            if (args.Contains("--status"))
            {
                var manifests = AudioAnalyzerManifestLoader.LoadAll();
                var clapReady = File.Exists(AudioCriticRunner.DefaultVenvPython);
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    dsp_stage1 = true,
                    clap_stage2_ready = clapReady,
                    audio_models_dir = AudioAnalyzerManifestLoader.DefaultDirectory,
                    configured_models = manifests.Select(m => new
                    {
                        m.Manifest.Id,
                        runner = m.Manifest.Runner.ToString(),
                        m.Manifest.License,
                        license_tier = m.Manifest.LicenseTier.ToString(),
                        commercially_cleared = m.Manifest.IsCommerciallyCleared,
                        m.Manifest.IsNonCommercial,
                        m.IsReady,
                        m.ReadinessReason,
                        m.Warnings
                    })
                }, new JsonSerializerOptions { WriteIndented = true }));
                return 0;
            }

            var indexIdx = Array.FindIndex(args, a => string.Equals(a, "--index-samples", StringComparison.OrdinalIgnoreCase));
            if (indexIdx >= 0 && indexIdx + 1 < args.Length)
            {
                var dir = args[indexIdx + 1];
                var role = GetArgValue(args, "--role");
                var outPath = GetArgValue(args, "--out") ?? Path.Combine(dir, SampleEmbeddingIndex.DefaultFileName);
                var (_, added, skipped, failed, err) = await SampleEmbeddingIndex.IndexDirectoryAsync(dir, outPath, role);
                Console.WriteLine($"Indexed: +{added} added, {skipped} skipped, {failed} failed -> {outPath}");
                if (err is not null)
                {
                    Console.Error.WriteLine($"Note: {err}");
                    return 2;
                }
                return 0;
            }

            var configPath = GetArgValue(args, "--config");
            if (string.IsNullOrWhiteSpace(configPath))
            {
                Console.Error.WriteLine("Missing --config <path>. Run with --help for usage.");
                return 2;
            }

            var config = ProducerConfig.Load(configPath);
            ProducerConfig.Validate(config);
            if (ProducerConfig.IsRemoteEndpoint(config.Planner))
                Console.Error.WriteLine($"[Privacy] Sending planner prompts to remote endpoint: {config.Planner.BaseUrl}");

            var prompt = GetArgValue(args, "--prompt");
            if (string.IsNullOrWhiteSpace(prompt))
            {
                Console.WriteLine($"Config validated: planner={config.Planner.Model} ({config.Planner.BaseUrl}), core_bars={config.Loop.CoreBars}, max_iterations={config.Loop.MaxIterations}.");
                Console.WriteLine("Pass --prompt \"...\" [--out-dir <dir>] to run the closed production loop.");
                return 0;
            }

            var outDir = GetArgValue(args, "--out-dir") ?? Path.Combine(Environment.CurrentDirectory, $"wb_run_{DateTime.UtcNow:yyyyMMdd_HHmmss}");
            Directory.CreateDirectory(outDir);

            using var planner = new OpenAiPlannerClient(config.Planner);
            using var mcp = CreateMcpClient(GetArgValue(args, "--mcp-exe"));
            var renderer = new McpProducerRenderer(mcp, outDir);

            IAudioAnalyzer? analyzer = TryLoadConfiguredAnalyzer(config.AudioAnalyzer);
            using var disposableAnalyzer = analyzer as IDisposable;

            var loop = new ProducerLoop(planner, renderer, config.Loop, analyzer);
            var result = await loop.RunAsync(prompt, (phase, msg) => Console.Error.WriteLine($"[{phase}] {msg}"));

            var reportPath = Path.Combine(outDir, "producer_report.json");
            File.WriteAllText(reportPath, JsonSerializer.Serialize(new
            {
                converged = result.Converged,
                stop_reason = result.StopReason,
                best_iteration = result.BestCore.Iteration,
                best_wav = result.BestCore.WavPath,
                dsp_pass = result.BestCore.DspReport.Pass,
                dsp_issues = result.BestCore.DspReport.Issues,
                final_arrangement_pass = result.FinalArrangementReport?.Pass,
                iterations = result.History.Count
            }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"Done: converged={result.Converged}, reason={result.StopReason}, best=#{result.BestCore.Iteration}, report={reportPath}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
    }

    private static string? GetArgValue(string[] args, string flag)
    {
        var idx = Array.FindIndex(args, a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));
        return idx >= 0 && idx + 1 < args.Length ? args[idx + 1] : null;
    }

    private static IMcpToolClient CreateMcpClient(string? mcpExeOverride)
    {
        if (!string.IsNullOrWhiteSpace(mcpExeOverride))
            return new StdioMcpToolClient(mcpExeOverride, new[] { "--toolset", "producer" });

        var baseDir = AppContext.BaseDirectory;
        var mcpExe = Path.Combine(baseDir, "WaveBench.Mcp.exe");
        if (File.Exists(mcpExe))
            return new StdioMcpToolClient(mcpExe, new[] { "--toolset", "producer" });

        var appExe = Path.Combine(baseDir, "WaveBenchPro.exe");
        if (File.Exists(appExe))
            return new StdioMcpToolClient(appExe, new[] { "--mcp", "--toolset", "producer" });

        return new InProcessMcpToolClient();
    }

    private static IAudioAnalyzer? TryLoadConfiguredAnalyzer(AudioAnalyzerSelectionConfig cfg)
    {
        if (!cfg.Enabled) return null;
        var manifests = !string.IsNullOrWhiteSpace(cfg.ManifestPath) && File.Exists(cfg.ManifestPath)
            ? new[] { AudioAnalyzerManifestLoader.Validate(JsonSerializer.Deserialize<AudioAnalyzerManifest>(File.ReadAllText(cfg.ManifestPath))!, commercialOnly: cfg.CommercialOnly) }
            : AudioAnalyzerManifestLoader.LoadAll(commercialOnly: cfg.CommercialOnly);
        var ready = manifests.FirstOrDefault(m => m.IsReady);
        if (ready is null) return null;
        return ready.Manifest.Runner switch
        {
            AudioAnalyzerRunnerKind.OpenAiHttp => new OpenAiHttpAudioAnalyzer(ready.Manifest),
            AudioAnalyzerRunnerKind.CliProcess => new CliAudioAnalyzer(ready.Manifest),
            AudioAnalyzerRunnerKind.PythonJsonl => new ClapAudioAnalyzerAdapter(new AudioCriticRunner(ready.Manifest.HfRepoId), ready.Manifest),
            _ => null
        };
    }

    private static void PrintUsage()
    {
        Console.WriteLine("WaveBench.Producer — Provider-neutral closed-loop CLI (built on WaveBench.Core)");
        Console.WriteLine("Usage:");
        Console.WriteLine("  WaveBench.Producer --init-config <producer.json>");
        Console.WriteLine("  WaveBench.Producer --status");
        Console.WriteLine("  WaveBench.Producer --index-samples <dir> [--role kick] [--out index.json]");
        Console.WriteLine("  WaveBench.Producer --config <producer.json> [--prompt \"...\"] [--out-dir <dir>] [--mcp-exe <path>]");
    }
}