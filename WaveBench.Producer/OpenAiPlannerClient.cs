using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace WaveBench.Producer;

public interface IPlannerClient
{
    Task<string> CompleteJsonAsync(string systemPrompt, string userPrompt, CancellationToken cancellationToken = default);
}

/// <summary>
/// Provider-neutral OpenAI-compatible chat-completions client (works with Ollama, LM Studio,
/// llama-server, vLLM, OpenRouter, OpenAI, Gemini, or any local proxy). Supports fallback models.
/// </summary>
public sealed class OpenAiPlannerClient : IPlannerClient, IDisposable
{
    private readonly PlannerConfig _config;
    private readonly HttpClient _http;
    private readonly bool _ownsClient;
    private readonly string? _apiKey;

    public OpenAiPlannerClient(PlannerConfig config, HttpMessageHandler? handler = null, string? apiKeyOverride = null)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _apiKey = apiKeyOverride ?? ProducerConfig.ResolveApiKey(config);
        _ownsClient = handler is null;
        _http = handler is null
            ? new HttpClient { Timeout = TimeSpan.FromSeconds(180) }
            : new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(180) };
    }

    public async Task<string> CompleteJsonAsync(string systemPrompt, string userPrompt, CancellationToken cancellationToken = default)
    {
        var endpoint = _config.BaseUrl.TrimEnd('/');
        if (!endpoint.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            endpoint += "/chat/completions";

        var candidates = new List<string> { _config.Model };
        if (_config.FallbackModels is { Count: > 0 })
            candidates.AddRange(_config.FallbackModels.Where(m => !string.IsNullOrWhiteSpace(m)));

        var errors = new List<string>();
        foreach (var model in candidates.Distinct(StringComparer.Ordinal))
        {
            var payload = new
            {
                model,
                temperature = 0.3,
                response_format = new { type = "json_object" },
                messages = new[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = userPrompt }
                }
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            if (!string.IsNullOrWhiteSpace(_apiKey))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

            try
            {
                using var res = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
                var body = await res.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                if (!res.IsSuccessStatusCode)
                {
                    errors.Add($"{model}: HTTP {(int)res.StatusCode}");
                    continue;
                }

                using var doc = JsonDocument.Parse(body);
                var content = doc.RootElement
                    .GetProperty("choices")[0]
                    .GetProperty("message")
                    .GetProperty("content")
                    .GetString();

                if (!string.IsNullOrWhiteSpace(content))
                    return content;

                errors.Add($"{model}: empty response");
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
            {
                errors.Add($"{model}: {ex.Message}");
            }
        }

        throw new InvalidOperationException($"All planner models failed: {string.Join(" | ", errors)}");
    }

    public void Dispose()
    {
        if (_ownsClient) _http.Dispose();
    }
}