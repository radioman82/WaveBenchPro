using System;
using System.Threading.Tasks;

namespace WaveBench.Mcp
{
    class Program
    {
        static async Task Main(string[] args)
        {
            Console.Error.WriteLine("WaveBench.Mcp v0.4.1 (2026-12-01) - MCP-Server fuer WaveBench Pro");
            Console.Error.WriteLine("Protokoll: JSON-RPC 2.0 ueber stdio");

            using var mcpServer = new McpServer();
            await mcpServer.RunAsync();
        }
    }
}
