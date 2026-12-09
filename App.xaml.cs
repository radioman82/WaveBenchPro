using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;

namespace WellenEditor;

public partial class App : Application
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int dwProcessId);
    private const int ATTACH_PARENT_PROCESS = -1;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Absturzursache protokollieren statt still zu sterben: in Datei + Debug-Ausgabe.
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            LogCrash("AppDomain.UnhandledException", (Exception)args.ExceptionObject);
        DispatcherUnhandledException += (_, args) =>
        {
            LogCrash("DispatcherUnhandledException", args.Exception);
            args.Handled = true; // verhindert sofortigen Absturz, damit der Dialog lesbar bleibt
        };

        var vstJobIndex = Array.FindIndex(e.Args, a => a.Equals("--vst-job", StringComparison.OrdinalIgnoreCase));
        if (vstJobIndex >= 0 && vstJobIndex + 1 < e.Args.Length)
        {
            var exitCode = WellenEditor.Mcp.VstJobRunner.ExecuteJobFile(e.Args[vstJobIndex + 1]);
            Shutdown(exitCode);
            return;
        }

        bool isMcp = e.Args.Any(a =>
            a.Equals("--mcp", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("mcp", StringComparison.OrdinalIgnoreCase));

        // MCP is headless unless the operator explicitly requests a visible host.
        bool isHeadless = !e.Args.Any(a => a.Equals("--show-ui", StringComparison.OrdinalIgnoreCase)) ||
            e.Args.Any(a => a.Equals("--headless", StringComparison.OrdinalIgnoreCase));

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

            var server = new WaveBench.Mcp.McpServer(mcpWindow);

            _ = System.Threading.Tasks.Task.Run(async () =>
            {
                try
                {
                    Console.Error.WriteLine($"WaveBench Pro {BuildIdentity.InformationalVersion} (MCP Server Mode)");
                    Console.Error.WriteLine("Protokoll: JSON-RPC 2.0 ueber stdio");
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

        var guiWindow = new MainWindow();
        MainWindow = guiWindow;
        guiWindow.Show();
    }

    private static void LogCrash(string kind, Exception ex)
    {
        try
        {
            var dir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WaveBenchPro");
            System.IO.Directory.CreateDirectory(dir);
            var path = System.IO.Path.Combine(dir, "crash.log");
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
        catch { }
    }
}
