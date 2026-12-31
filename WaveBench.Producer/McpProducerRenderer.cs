using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using WaveBench.Mcp;
using WaveBenchPro;

namespace WaveBench.Producer;

public sealed record ProducerSampleClipPlan
{
    [JsonPropertyName("wav_path")]
    public string WavPath { get; init; } = string.Empty;

    [JsonPropertyName("start_beat")]
    public double StartBeat { get; init; }

    [JsonPropertyName("duration_beats")]
    public double? DurationBeats { get; init; }

    [JsonPropertyName("gain_db")]
    public double GainDb { get; init; }

    [JsonPropertyName("fade_out_ms")]
    public double FadeOutMs { get; init; } = 15.0;
}

public sealed record ProducerSampleTrackPlan
{
    [JsonPropertyName("track_name")]
    public string TrackName { get; init; } = string.Empty;

    [JsonPropertyName("role")]
    public string? Role { get; init; }

    [JsonPropertyName("gain_db")]
    public double? GainDb { get; init; }

    [JsonPropertyName("clips")]
    public IReadOnlyList<ProducerSampleClipPlan> Clips { get; init; } = Array.Empty<ProducerSampleClipPlan>();
}

public sealed record ProducerMidiNotePlan
{
    [JsonPropertyName("pitch")]
    public int Pitch { get; init; }

    [JsonPropertyName("start_beat")]
    public double StartBeat { get; init; }

    [JsonPropertyName("duration_beats")]
    public double DurationBeats { get; init; }

    [JsonPropertyName("velocity")]
    public int Velocity { get; init; } = 100;
}

public sealed record ProducerMidiTrackPlan
{
    [JsonPropertyName("track_name")]
    public string TrackName { get; init; } = string.Empty;

    [JsonPropertyName("style_id")]
    public string? StyleId { get; init; }

    [JsonPropertyName("role")]
    public string Role { get; init; } = string.Empty;

    [JsonPropertyName("total_beats")]
    public double TotalBeats { get; init; } = 32.0;

    [JsonPropertyName("gain_db")]
    public double? GainDb { get; init; }

    [JsonPropertyName("loop_exact")]
    public bool LoopExact { get; init; } = true;

    [JsonPropertyName("notes")]
    public IReadOnlyList<ProducerMidiNotePlan> Notes { get; init; } = Array.Empty<ProducerMidiNotePlan>();
}

public sealed record ProducerPlan
{
    [JsonPropertyName("name")]
    public string Name { get; init; } = "ProducerProject";

    [JsonPropertyName("bpm")]
    public double Bpm { get; init; } = 128.0;

    [JsonPropertyName("style_id")]
    public string? StyleId { get; init; }

    [JsonPropertyName("sample_tracks")]
    public IReadOnlyList<ProducerSampleTrackPlan> SampleTracks { get; init; } = Array.Empty<ProducerSampleTrackPlan>();

    [JsonPropertyName("midi_tracks")]
    public IReadOnlyList<ProducerMidiTrackPlan> MidiTracks { get; init; } = Array.Empty<ProducerMidiTrackPlan>();
}

public interface IMcpToolClient : IDisposable
{
    Task<JsonElement> CallToolAsync(string toolName, object arguments, CancellationToken cancellationToken = default);
}

/// <summary>Direct in-process adapter over <see cref="McpServer"/> (fast deterministic tests and zero-overhead local runs).</summary>
public sealed class InProcessMcpToolClient : IMcpToolClient
{
    private readonly McpServer _server;
    private readonly bool _ownsServer;
    private int _nextId;

    public InProcessMcpToolClient(McpServer? server = null, McpToolset toolset = McpToolset.Producer)
    {
        _ownsServer = server is null;
        _server = server ?? new McpServer(toolset: toolset);
    }

    public async Task<JsonElement> CallToolAsync(string toolName, object arguments, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var req = new JsonRpcRequest
        {
            Id = Interlocked.Increment(ref _nextId).ToString(),
            Method = "tools/call",
            Params = JsonSerializer.SerializeToElement(new { name = toolName, arguments })
        };
        var res = await _server.HandleRequest(req).ConfigureAwait(false);
        var wire = JsonSerializer.SerializeToElement(res);
        if (wire.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.Object)
            throw new InvalidOperationException($"MCP error in '{toolName}': {err.GetRawText()}");
        var result = wire.GetProperty("result");
        if (result.TryGetProperty("isError", out var isErr) && isErr.ValueKind == JsonValueKind.True)
        {
            var msg = result.TryGetProperty("content", out var c) && c.GetArrayLength() > 0
                ? c[0].GetProperty("text").GetString()
                : result.GetRawText();
            throw new InvalidOperationException($"MCP tool '{toolName}' failed: {msg}");
        }
        return result.Clone();
    }

    public void Dispose()
    {
        if (_ownsServer) _server.Dispose();
    }
}

/// <summary>Spawns WaveBenchPro.exe --mcp --toolset producer (or WaveBench.Mcp.exe) and talks JSON-RPC 2.0 over stdio.</summary>
public sealed class StdioMcpToolClient : IMcpToolClient
{
    private readonly Process _process;
    private readonly StreamWriter _stdin;
    private readonly StreamReader _stdout;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private int _nextId;
    private bool _initialized;

    public StdioMcpToolClient(string executablePath, string[] args)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
            throw new FileNotFoundException($"MCP server executable not found: {executablePath}");

        var psi = new ProcessStartInfo(executablePath)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = new UTF8Encoding(false)
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        _process = Process.Start(psi) ?? throw new InvalidOperationException($"Failed to launch MCP server: {executablePath}");
        _stdin = _process.StandardInput;
        _stdout = _process.StandardOutput;
    }

    public async Task EnsureInitializedAsync(CancellationToken cancellationToken = default)
    {
        if (_initialized) return;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_initialized) return;
            _ = await SendRawAsync("initialize", new
            {
                protocolVersion = "2024-11-05",
                capabilities = new { },
                clientInfo = new { name = "WaveBench.Producer", version = "1.0" }
            }, cancellationToken).ConfigureAwait(false);
            _initialized = true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<JsonElement> CallToolAsync(string toolName, object arguments, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await SendRawAsync("tools/call", new { name = toolName, arguments }, cancellationToken).ConfigureAwait(false);
            if (result.TryGetProperty("isError", out var isErr) && isErr.ValueKind == JsonValueKind.True)
            {
                var msg = result.TryGetProperty("content", out var c) && c.GetArrayLength() > 0
                    ? c[0].GetProperty("text").GetString()
                    : result.GetRawText();
                throw new InvalidOperationException($"MCP tool '{toolName}' failed: {msg}");
            }
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<JsonElement> SendRawAsync(string method, object @params, CancellationToken cancellationToken)
    {
        int id = Interlocked.Increment(ref _nextId);
        var line = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = id.ToString(), method, @params });
        await _stdin.WriteLineAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
        await _stdin.FlushAsync(cancellationToken).ConfigureAwait(false);

        var reply = await _stdout.ReadLineAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new IOException($"MCP server closed stdout unexpectedly while handling '{method}'.");
        using var doc = JsonDocument.Parse(reply);
        var root = doc.RootElement;
        if (root.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.Object)
            throw new InvalidOperationException($"MCP error in '{method}': {err.GetRawText()}");
        return root.GetProperty("result").Clone();
    }

    public void Dispose()
    {
        try
        {
            _stdin.Close();
            if (!_process.HasExited && !_process.WaitForExit(3000))
                _process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            DiagnosticsLog.TraceCatch(ex, "StdioMcpToolClient.Dispose");
        }
        finally
        {
            _stdin.Dispose();
            _stdout.Dispose();
            _process.Dispose();
            _gate.Dispose();
        }
    }
}

/// <summary>
/// Real MCP renderer bridge executing a <see cref="ProducerPlan"/> against WaveBench Pro:
/// creates project, places sample clips, renders MIDI tracks, saves .wbproj, exports WAV + optional kick/bass stems.
/// </summary>
public sealed class McpProducerRenderer : IProducerRenderer
{
    private static readonly JsonSerializerOptions PlanJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly IMcpToolClient _mcp;
    private readonly string _outputDir;

    public McpProducerRenderer(IMcpToolClient mcp, string outputDir)
    {
        _mcp = mcp ?? throw new ArgumentNullException(nameof(mcp));
        _outputDir = outputDir ?? throw new ArgumentNullException(nameof(outputDir));
        Directory.CreateDirectory(_outputDir);
    }

    public async Task<RenderedCandidate> RenderPlanAsync(string planJson, string label, CancellationToken cancellationToken = default)
    {
        var plan = ParsePlan(planJson);
        var safeLabel = SampleFactoryWorkspace.SafeSegment(label);
        var projectPath = Path.Combine(_outputDir, $"{safeLabel}.wbproj");
        var mixWavPath = Path.Combine(_outputDir, $"{safeLabel}.wav");

        await _mcp.CallToolAsync("create_project", new
        {
            name = string.IsNullOrWhiteSpace(plan.Name) ? safeLabel : plan.Name,
            bpm = plan.Bpm > 0 ? plan.Bpm : 128.0
        }, cancellationToken).ConfigureAwait(false);

        string? kickTrackName = null;
        string? bassTrackName = null;

        foreach (var st in plan.SampleTracks)
        {
            if (st.Clips.Count == 0) continue;
            await _mcp.CallToolAsync("place_sample_clips", new
            {
                track_name = st.TrackName,
                clips = st.Clips.Select(c => new
                {
                    wav_path = c.WavPath,
                    start_beat = c.StartBeat,
                    duration_beats = c.DurationBeats,
                    gain_db = c.GainDb,
                    fade_out_ms = c.FadeOutMs
                }).ToArray()
            }, cancellationToken).ConfigureAwait(false);

            if (st.GainDb.HasValue)
            {
                await _mcp.CallToolAsync("update_track", new
                {
                    track_name = st.TrackName,
                    gain_db = st.GainDb.Value
                }, cancellationToken).ConfigureAwait(false);
            }

            if (kickTrackName is null && IsKickNameOrRole(st.Role, st.TrackName)) kickTrackName = st.TrackName;
            if (bassTrackName is null && IsBassNameOrRole(st.Role, st.TrackName)) bassTrackName = st.TrackName;
        }

        foreach (var mt in plan.MidiTracks)
        {
            var styleId = string.IsNullOrWhiteSpace(mt.StyleId) ? plan.StyleId : mt.StyleId;
            if (string.IsNullOrWhiteSpace(styleId))
                throw new InvalidOperationException($"MIDI track '{mt.TrackName}' requires style_id.");

            await _mcp.CallToolAsync("render_midi_track", new
            {
                style_id = styleId,
                role = mt.Role,
                track_name = mt.TrackName,
                total_beats = mt.TotalBeats > 0 ? mt.TotalBeats : 32.0,
                gain_db = mt.GainDb,
                loop_exact = mt.LoopExact,
                notes = mt.Notes.Select(n => new
                {
                    pitch = n.Pitch,
                    start_beat = n.StartBeat,
                    duration_beats = n.DurationBeats,
                    velocity = n.Velocity
                }).ToArray()
            }, cancellationToken).ConfigureAwait(false);

            if (kickTrackName is null && IsKickNameOrRole(mt.Role, mt.TrackName)) kickTrackName = mt.TrackName;
            if (bassTrackName is null && IsBassNameOrRole(mt.Role, mt.TrackName)) bassTrackName = mt.TrackName;
        }

        await _mcp.CallToolAsync("save_project", new
        {
            file_path = projectPath,
            portable = false
        }, cancellationToken).ConfigureAwait(false);

        await _mcp.CallToolAsync("render_mixdown", new
        {
            output_path = mixWavPath
        }, cancellationToken).ConfigureAwait(false);

        using var mixDoc = AudioDocument.Load(mixWavPath);
        mixDoc.EnsureMaterialized();

        float[]? kickSamples = null;
        int kickCh = 1;
        float[]? bassSamples = null;
        int bassCh = 1;

        if (!string.IsNullOrWhiteSpace(kickTrackName) && !string.IsNullOrWhiteSpace(bassTrackName))
        {
            var kickWav = Path.Combine(_outputDir, $"{safeLabel}_kick_stem.wav");
            var bassWav = Path.Combine(_outputDir, $"{safeLabel}_bass_stem.wav");
            await _mcp.CallToolAsync("render_mixdown", new { output_path = kickWav, only_track_name = kickTrackName }, cancellationToken).ConfigureAwait(false);
            await _mcp.CallToolAsync("render_mixdown", new { output_path = bassWav, only_track_name = bassTrackName }, cancellationToken).ConfigureAwait(false);
            using var kd = AudioDocument.Load(kickWav);
            kd.EnsureMaterialized();
            kickSamples = (float[])kd.Samples.Clone();
            kickCh = kd.Channels;
            using var bd = AudioDocument.Load(bassWav);
            bd.EnsureMaterialized();
            bassSamples = (float[])bd.Samples.Clone();
            bassCh = bd.Channels;
        }

        return new RenderedCandidate(
            WavPath: mixWavPath,
            Samples: (float[])mixDoc.Samples.Clone(),
            Channels: mixDoc.Channels,
            SampleRate: mixDoc.SampleRate,
            KickStemSamples: kickSamples,
            KickChannels: kickCh,
            BassStemSamples: bassSamples,
            BassChannels: bassCh);
    }

    public static ProducerPlan ParsePlan(string planJson)
    {
        if (string.IsNullOrWhiteSpace(planJson))
            throw new InvalidDataException("Producer plan JSON is empty.");

        var trimmed = planJson.Trim();
        int start = trimmed.IndexOf('{');
        int end = trimmed.LastIndexOf('}');
        if (start >= 0 && end > start)
            trimmed = trimmed[start..(end + 1)];

        return JsonSerializer.Deserialize<ProducerPlan>(trimmed, PlanJsonOptions)
            ?? throw new InvalidDataException("Failed to deserialize ProducerPlan JSON.");
    }

    private static bool IsKickNameOrRole(string? role, string trackName) =>
        string.Equals(role, "kick", StringComparison.OrdinalIgnoreCase) ||
        trackName.Contains("kick", StringComparison.OrdinalIgnoreCase);

    private static bool IsBassNameOrRole(string? role, string trackName) =>
        string.Equals(role, "bass", StringComparison.OrdinalIgnoreCase) ||
        trackName.Contains("bass", StringComparison.OrdinalIgnoreCase);
}