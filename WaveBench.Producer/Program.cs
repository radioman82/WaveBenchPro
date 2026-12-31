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

            Console.WriteLine($"Config validated: planner={config.Planner.Model} ({config.Planner.BaseUrl}), core_bars={config.Loop.CoreBars}, max_iterations={config.Loop.MaxIterations}.");
            Console.WriteLine("Note: Live VST3 rendering bridge connects via WaveBenchPro.exe --mcp --toolset producer.");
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

    private static void PrintUsage()
    {
        Console.WriteLine("WaveBench.Producer — Provider-neutral closed-loop CLI (built on WaveBench.Core)");
        Console.WriteLine("Usage:");
        Console.WriteLine("  WaveBench.Producer --init-config <producer.json>");
        Console.WriteLine("  WaveBench.Producer --status");
        Console.WriteLine("  WaveBench.Producer --index-samples <dir> [--role kick] [--out index.json]");
        Console.WriteLine("  WaveBench.Producer --config <producer.json>");
    }
}