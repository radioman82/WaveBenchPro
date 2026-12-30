using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace WaveBench.Mcp
{
    sealed class Program
    {
        [DllImport("ucrtbase.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int _dup(int fd);

        [DllImport("ucrtbase.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int _dup2(int fd1, int fd2);

        [DllImport("ucrtbase.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr _get_osfhandle(int fd);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GetStdHandle(int nStdHandle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetStdHandle(int nStdHandle, IntPtr hHandle);

        static async Task Main(string[] args)
        {
            var vstJobIndex = Array.FindIndex(args, a => a.Equals("--vst-job", StringComparison.OrdinalIgnoreCase));
            if (vstJobIndex >= 0 && vstJobIndex + 1 < args.Length)
            {
                Environment.ExitCode = WaveBenchPro.Mcp.VstJobRunner.ExecuteJobFile(args[vstJobIndex + 1]);
                return;
            }

            // Native VST3 plugins (e.g. Arturia Analog Lab) can printf directly to C stdout (FD 1),
            // which would corrupt the JSON-RPC stdio stream. Duplicate FD 1 for MCP and redirect FD 1 -> stderr (FD 2).
            Stream? protocolOut = null;
            try
            {
                int savedStdoutFd = _dup(1);
                if (savedStdoutFd >= 0)
                {
                    IntPtr hProto = _get_osfhandle(savedStdoutFd);
                    if (hProto != IntPtr.Zero && hProto != new IntPtr(-1))
                    {
                        protocolOut = new FileStream(new SafeFileHandle(hProto, ownsHandle: true), FileAccess.Write);
                        _ = _dup2(2, 1);
                        IntPtr hErr = GetStdHandle(-12); // STD_ERROR_HANDLE
                        if (hErr != IntPtr.Zero && hErr != new IntPtr(-1)) SetStdHandle(-11, hErr);
                        Console.SetOut(Console.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[MCP] stdout redirect skipped: {ex.Message}");
            }

            McpToolset toolset;
            try { toolset = McpServer.ParseToolsetFromArgs(args); }
            catch (ArgumentException ex)
            {
                Console.Error.WriteLine(ex.Message);
                Environment.ExitCode = 2;
                return;
            }

            Console.Error.WriteLine($"WaveBench.Mcp {WaveBenchPro.BuildIdentity.InformationalVersion} - MCP Server for WaveBench Pro");
            Console.Error.WriteLine($"Protocol: JSON-RPC 2.0 over stdio (toolset: {toolset.ToString().ToLowerInvariant()})");

            using var mcpServer = new McpServer(protocolOutputStream: protocolOut, toolset: toolset);
            await mcpServer.RunAsync();
        }
    }
}
