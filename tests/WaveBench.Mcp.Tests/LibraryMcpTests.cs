using System.Text.Json;
using NAudio.Wave;
using WaveBenchPro;
using Xunit;

namespace WaveBench.Mcp.Tests;

public sealed class LibraryMcpTests
{
    private static async Task<JsonElement> Call(McpServer server, string tool, object args)
    {
        var wire = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "tools/call",
            @params = new { name = tool, arguments = args } });
        var request = JsonSerializer.Deserialize<JsonRpcRequest>(wire, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        return JsonSerializer.SerializeToElement(await server.HandleRequest(request!), new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
    }
    private static JsonElement Payload(JsonElement value) => JsonSerializer.Deserialize<JsonElement>(value.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!);

    [Fact]
    public async Task WireLibraryRoundtripFeedbackRankingAndClipInsertionSurviveServerRestart()
    {
        var path = Path.Combine(Path.GetTempPath(), "wavebench-library-mcp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        var settings = new SampleLibrarySettings { Enabled = true, LocalPath = path, CachePath = Path.Combine(path, "cache") };
        try
        {
            using (var wav = new WaveFileWriter(Path.Combine(path, "test.wav"), WaveFormat.CreateIeeeFloatWaveFormat(44100, 1)))
                wav.WriteSamples(Enumerable.Range(0, 1000).Select(i => (float)(.2 * Math.Sin(i * .05))).ToArray(), 0, 1000);
            string id;
            using (var server = new McpServer(librarySettings: settings))
            {
                var saved = Payload(await Call(server, "save_library_sample", new { root = "local", relative_path = "test.wav", category = "kick", style = "house" }));
                id = saved.GetProperty("sample").GetProperty("id").GetString()!;
                var rejected = await Call(server, "update_library_metadata", new { id, rating = 5, operator_confirmed = false });
                Assert.True(rejected.GetProperty("result").GetProperty("isError").GetBoolean());
                var accepted = await Call(server, "update_library_metadata", new { id, rating = 5, operator_confirmed = true, style = "house", category = "snare", tags = new[] { "synthpop" } });
                Assert.Equal("saved_local", Payload(accepted).GetProperty("status").GetString());
            }
            using (var server = new McpServer(librarySettings: settings))
            {
                var found = Payload(await Call(server, "search_library", new { category = "snare", style = "synthpop" }));
                Assert.Single(found.GetProperty("samples").EnumerateArray());
                await Call(server, "create_project", new { name = "Library" });
                await Call(server, "add_track", new { name = "Sample" });
                var inserted = await Call(server, "load_library_sample", new { id, insert_into_project = true, track_index = 0 });
                Assert.False(inserted.GetProperty("result").TryGetProperty("isError", out _));
                var summary = Payload(await Call(server, "get_project_summary", new { }));
                Assert.Single(summary.GetProperty("tracks").EnumerateArray().Single().GetProperty("clips").EnumerateArray());
            }
        }
        finally { try { Directory.Delete(path, true); } catch { } }
    }

    [Fact]
    public async Task LibraryCannotReadOutsideConfiguredRoots()
    {
        using var server = new McpServer(librarySettings: new() { Enabled = true, LocalPath = Path.GetTempPath() });
        foreach (var path in new[] { "../secret.wav", "C:\\private.wav", "file.wav:secret" })
        {
            var result = await Call(server, "save_library_sample", new { root = "local", relative_path = path });
            Assert.True(result.GetProperty("result").GetProperty("isError").GetBoolean());
        }
    }

    [Fact]
    public async Task SearchSamples_And_InventoryAction_ReturnExpectedPayloads()
    {
        var dir = Path.Combine(Path.GetTempPath(), "wb-mcp-search-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var manifest = new[]
            {
                new SampleFactoryManifestEntry(
                    "s1", "Synth_Bass_C_120bpm.wav", "Synth_Bass_C_120bpm.wav", "TestSynth", "CID",
                    "Bass", "Electronic", 120, "C", "Bassline120Bpm", 8, 44100, 2, 4.0, -3.0, 120, 0.9, "C", 0.9,
                    "sha1", DateTime.UtcNow, Bucket: "Bass", ProgramName: "Sub 1", ProgramIndex: 0, Register: "C2", Bars: 2, AudioHash: "sha1", Tags: ["Analog"])
            };
            File.WriteAllText(Path.Combine(dir, "sample_manifest.json"), JsonSerializer.Serialize(manifest,
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));

            using var server = new McpServer();
            var search = Payload(await Call(server, "search_samples", new { directory = dir, bucket = "Bass", key = "C", limit = 5 }));
            Assert.Equal(1, search.GetProperty("count").GetInt32());
            Assert.Equal("Bass", search.GetProperty("results")[0].GetProperty("bucket").GetString());

            var inv = Payload(await Call(server, "sample_factory_batch", new { action = "inventory" }));
            Assert.Equal("ok", inv.GetProperty("status").GetString());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
