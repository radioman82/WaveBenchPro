using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;

namespace WaveBenchPro;

public partial class App : Application
{
    internal const string GitHubIssuesUrl = "https://github.com/radioman82/WaveBenchPro/issues";
    internal static string CrashLogPath => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WaveBenchPro", "crash.log");

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int dwProcessId);
    private const int ATTACH_PARENT_PROCESS = -1;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var vstJobIndex = Array.FindIndex(e.Args, a => a.Equals("--vst-job", StringComparison.OrdinalIgnoreCase));
        bool isVstJob = vstJobIndex >= 0 && vstJobIndex + 1 < e.Args.Length;
        var vstBatchIndex = Array.FindIndex(e.Args, a => a.Equals("--vst-batch", StringComparison.OrdinalIgnoreCase));
        bool isVstBatch = vstBatchIndex >= 0 && vstBatchIndex + 1 < e.Args.Length;
        var vstCaptureIndex = Array.FindIndex(e.Args, a => a.Equals("--vst-capture", StringComparison.OrdinalIgnoreCase));
        bool isVstCapture = vstCaptureIndex >= 0 && vstCaptureIndex + 1 < e.Args.Length;
        var vstKeyMapIndex = Array.FindIndex(e.Args, a => a.Equals("--vst-keymap", StringComparison.OrdinalIgnoreCase));
        bool isVstKeyMap = vstKeyMapIndex >= 0 && vstKeyMapIndex + 1 < e.Args.Length;
        var vstMidiTrackIndex = Array.FindIndex(e.Args, a => a.Equals("--vst-midi-track", StringComparison.OrdinalIgnoreCase));
        bool isVstMidiTrack = vstMidiTrackIndex >= 0 && vstMidiTrackIndex + 1 < e.Args.Length;
        var drumExtractIndex = Array.FindIndex(e.Args, a => a.Equals("--drum-extract", StringComparison.OrdinalIgnoreCase));
        bool isDrumExtract = drumExtractIndex >= 0 && drumExtractIndex + 1 < e.Args.Length;
        bool isMcp = e.Args.Any(a =>
            a.Equals("--mcp", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("mcp", StringComparison.OrdinalIgnoreCase));
        // MCP is headless unless the operator explicitly requests a visible host.
        bool isHeadless = !e.Args.Any(a => a.Equals("--show-ui", StringComparison.OrdinalIgnoreCase)) ||
            e.Args.Any(a => a.Equals("--headless", StringComparison.OrdinalIgnoreCase));
        bool suppressCrashDialog = isVstJob || isVstBatch || isVstCapture || isVstKeyMap || isVstMidiTrack || isDrumExtract || (isMcp && isHeadless);

        // Absturzursache protokollieren statt still zu sterben: in Datei + Debug-Ausgabe.
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            LogCrash("AppDomain.UnhandledException", (Exception)args.ExceptionObject);
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            LogCrash("TaskScheduler.UnobservedTaskException", args.Exception);
            args.SetObserved();
        };
        DispatcherUnhandledException += (_, args) =>
        {
            var logPath = LogCrash("DispatcherUnhandledException", args.Exception);
            if (suppressCrashDialog)
            {
                Console.Error.WriteLine($"Fatal UI exception logged to {logPath}: {args.Exception.Message}");
                args.Handled = true;
                Shutdown(1);
                return;
            }
            var answer = MessageBox.Show(
                UiLocalization.Format("App_AnUnexpectedErrorOccurred", args.Exception.Message, logPath, GitHubIssuesUrl),
                AppDialog.FormatTitle(UiLocalization.GetResource("App_UnexpectedError")),
                MessageBoxButton.YesNo,
                MessageBoxImage.Error);
            args.Handled = answer == MessageBoxResult.Yes;
            if (!args.Handled) Shutdown(1);
        };

        if (isVstJob)
        {
            var exitCode = WaveBenchPro.Mcp.VstJobRunner.ExecuteJobFile(e.Args[vstJobIndex + 1]);
            Shutdown(exitCode);
            return;
        }

        if (isVstBatch)
        {
            var exitCode = WaveBenchPro.Mcp.VstJobRunner.ExecuteBatchFile(e.Args[vstBatchIndex + 1]);
            Shutdown(exitCode);
            return;
        }

        if (isVstCapture)
        {
            var exitCode = WaveBenchPro.Mcp.VstKeyMapCaptureHost.ExecuteCaptureFile(e.Args[vstCaptureIndex + 1]);
            Shutdown(exitCode);
            return;
        }

        if (isVstKeyMap)
        {
            var exitCode = WaveBenchPro.Mcp.VstKeyMapRunner.ExecuteExtractFile(e.Args[vstKeyMapIndex + 1]);
            Shutdown(exitCode);
            return;
        }

        if (isVstMidiTrack)
        {
            var exitCode = WaveBenchPro.Mcp.VstMidiTrackRunner.ExecuteMidiTrackFile(e.Args[vstMidiTrackIndex + 1]);
            Shutdown(exitCode);
            return;
        }

        if (isDrumExtract)
        {
            var mode = e.Args[drumExtractIndex + 1].Trim().ToLowerInvariant();
            _ = System.Threading.Tasks.Task.Run(async () =>
            {
                int code = 0;
                try
                {
                    SampleFactoryWorkspace.EnsureInitialized();
                    var cat = SampleFactoryWorkspace.LoadCatalogSnapshot();
                    var vsts = Vst3InstrumentCatalog.LoadCache();
                    if (vsts.Count == 0) vsts = Vst3InstrumentCatalog.Scan();
                    var plan = ArturiaDrumAdapter.BuildPlan(cat, vsts);
                    ArturiaDrumAdapter.SavePlanJsonl(plan);
                    Console.WriteLine($"PLAN_SAVED: {ArturiaDrumAdapter.PlanFilePath} ({plan.Count} jobs)");

                    if (mode == "plan")
                    {
                        foreach (var g in plan.GroupBy(j => (j.BatchGroup, j.Strategy)).OrderBy(g => g.Key.BatchGroup).ThenBy(g => g.Key.Strategy))
                            Console.WriteLine($"  {g.Key.BatchGroup,-25} {g.Key.Strategy,-18} {g.Count(),4}");
                    }
                    else
                    {
                        var selected = mode switch
                        {
                            "batch1" => plan.Where(j => j.BatchGroup == "batch1_cmi_v").ToList(),
                            "batch2" => plan.Where(j => j.BatchGroup == "batch2_emulator_ii_v").ToList(),
                            "batch3" => plan.Where(j => j.BatchGroup == "batch3_explicit_oneshots").ToList(),
                            "all" => plan,
                            _ => throw new ArgumentException($"Unknown --drum-extract mode: {mode} (use plan|batch1|batch2|batch3|all)")
                        };
                        var summary = await DrumExtractionOrchestrator.ExecuteAsync(selected, onProgress: msg => Console.WriteLine(msg));
                        Console.WriteLine($"DONE: total={summary.TotalJobs} ok={summary.Ok} skipped_idemp={summary.SkippedIdempotent} skipped_strat={summary.SkippedStrategy} missing={summary.Missing} failed={summary.Failed} quarantined={summary.Quarantined}");
                        Console.WriteLine($"MANIFEST: {summary.ManifestPath}");
                        Console.WriteLine($"LOG: {summary.LogPath}");
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"DRUM_EXTRACT_ERROR: {ex.Message}");
                    code = 1;
                }
                finally
                {
                    Dispatcher.Invoke(() => Shutdown(code));
                }
            });
            return;
        }

        if (isMcp)
        {
            AttachConsole(ATTACH_PARENT_PROCESS);

            MainWindow? mcpWindow = null;
            if (!isHeadless)
            {
                mcpWindow = new MainWindow();
                MainWindow = mcpWindow;
                mcpWindow.Show();
                mcpWindow.Activate();
            }

            WaveBench.Mcp.McpToolset toolset;
            try { toolset = WaveBench.Mcp.McpServer.ParseToolsetFromArgs(e.Args); }
            catch (ArgumentException ex)
            {
                Console.Error.WriteLine(ex.Message);
                Shutdown(2);
                return;
            }

            var server = new WaveBench.Mcp.McpServer(mcpWindow, toolset: toolset);

            _ = System.Threading.Tasks.Task.Run(async () =>
            {
                try
                {
                    Console.Error.WriteLine($"WaveBench Pro {BuildIdentity.InformationalVersion} (MCP Server Mode)");
                    Console.Error.WriteLine($"Protocol: JSON-RPC 2.0 over stdio (toolset: {toolset.ToString().ToLowerInvariant()})");
                    await server.RunAsync();
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"MCP Server Error: {ex}");
                }
                finally
                {
                    server.Dispose();
                    Dispatcher.Invoke(() => Shutdown(0));
                }
            });

            return;
        }

        if (VstCrashGuard.ReadPendingCrash() is { } pendingCrash)
        {
            var quarantine = MessageBox.Show(
                UiLocalization.Format("VstCrashGuard_QuarantinePrompt", pendingCrash.PluginName),
                AppDialog.FormatTitle(UiLocalization.GetResource("VstCrashGuard_Title")),
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (quarantine == MessageBoxResult.Yes)
                VstCrashGuard.Quarantine(pendingCrash.PluginPath);
            VstCrashGuard.ClearPendingCrash();
        }

        var guiWindow = new MainWindow();
        MainWindow = guiWindow;
        guiWindow.Show();
    }

    internal static string LogCrash(string kind, Exception ex, string? pathOverride = null)
    {
        var path = pathOverride ?? CrashLogPath;
        var dir = System.IO.Path.GetDirectoryName(path)!;
        try
        {
            System.IO.Directory.CreateDirectory(dir);
            const long maxLogBytes = 1024 * 1024;
            if (System.IO.File.Exists(path) && new System.IO.FileInfo(path).Length > maxLogBytes)
            {
                var backup = path + ".1";
                System.IO.File.Move(path, backup, overwrite: true);
            }
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"=== {DateTime.Now:yyyy-MM-dd HH:mm:ss} {kind} ===");
            var cur = ex;
            while (cur != null)
            {
                sb.AppendLine($"Typ:       {cur.GetType().FullName}");
                sb.AppendLine($"Nachricht: {cur.Message}");
                sb.AppendLine($"Stack:\n{cur.StackTrace}");
                cur = cur.InnerException;
                if (cur != null) sb.AppendLine("--- inner ---");
            }
            sb.AppendLine();
            System.IO.File.AppendAllText(path, sb.ToString());
            System.Diagnostics.Debug.WriteLine(sb.ToString());
        }
        catch (Exception logEx) when (logEx is System.IO.IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"Crash log write failed: {logEx.Message}");
        }
        return path;
    }
}