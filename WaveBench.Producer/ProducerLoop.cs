using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WaveBenchPro;

namespace WaveBench.Producer;

public enum ProducerPhase
{
    Core8Bars,
    Render,
    Evaluate,
    Patch,
    Arrange,
    FinalCheck,
    Completed
}

public sealed record RenderedCandidate(
    string WavPath,
    float[] Samples,
    int Channels,
    int SampleRate,
    float[]? KickStemSamples = null,
    int KickChannels = 1,
    float[]? BassStemSamples = null,
    int BassChannels = 1);

public interface IProducerRenderer
{
    Task<RenderedCandidate> RenderPlanAsync(string planJson, string label, CancellationToken cancellationToken = default);
}

public sealed record ProducerIterationRecord(
    int Iteration,
    string PlanJson,
    string WavPath,
    AudioCriticReport DspReport,
    LowEndMaskingResult? Masking,
    AudioAnalyzerResponse? AnalyzerResponse,
    bool IsBestSoFar);

public sealed record ProducerLoopResult(
    bool Converged,
    string StopReason,
    ProducerIterationRecord BestCore,
    string? FinalArrangementPlanJson,
    AudioCriticReport? FinalArrangementReport,
    IReadOnlyList<ProducerIterationRecord> History,
    AudioAnalyzerResponse? FinalAuditResponse = null);

/// <summary>
/// Deterministic closed-loop state machine:
/// 8-bar core -> Render -> C# DSP gates (+ optional IAudioAnalyzer) -> Targeted Patch (Best-of-N rollback) -> Arrange -> Final check.
/// Does NOT rely on noisy LLM 1-10 self-scores for stopping or selecting the winner.
/// </summary>
public sealed class ProducerLoop
{
    private const string SystemPrompt =
        "You are a music production planner emitting strict JSON only. " +
        "Keep drums/FX as sample placements and harmonic/melodic parts (bass, chords, lead) as MIDI+VST3 instructions. " +
        "Address concrete DSP measurements and analyzer observations; respect stated analyzer limitations.";

    private readonly IPlannerClient _planner;
    private readonly IProducerRenderer _renderer;
    private readonly IAudioAnalyzer? _analyzer;
    private readonly LoopPolicyConfig _policy;

    public ProducerLoop(
        IPlannerClient planner,
        IProducerRenderer renderer,
        LoopPolicyConfig policy,
        IAudioAnalyzer? analyzer = null)
    {
        _planner = planner ?? throw new ArgumentNullException(nameof(planner));
        _renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
        _policy = policy ?? throw new ArgumentNullException(nameof(policy));
        _analyzer = analyzer;
    }

    public async Task<ProducerLoopResult> RunAsync(
        string userBrief,
        Action<ProducerPhase, string>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        var history = new List<ProducerIterationRecord>();
        onProgress?.Invoke(ProducerPhase.Core8Bars, $"Planning {_policy.CoreBars}-bar core...");

        var currentPlan = await _planner.CompleteJsonAsync(
            SystemPrompt,
            $"Brief: {userBrief}\nCreate a {_policy.CoreBars}-bar core section JSON plan " +
            $"(genre: {_policy.TargetGenre ?? "unspecified"}, bpm: {_policy.TargetBpm?.ToString("0.#") ?? "auto"}, key: {_policy.TargetKey ?? "auto"}).",
            cancellationToken).ConfigureAwait(false);

        ProducerIterationRecord? best = null;
        int stagnation = 0;
        bool converged = false;
        string stopReason = "max_iterations";

        for (int iter = 1; iter <= _policy.MaxIterations; iter++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            onProgress?.Invoke(ProducerPhase.Render, $"Iteration {iter}/{_policy.MaxIterations}: rendering core...");
            var rendered = await _renderer.RenderPlanAsync(currentPlan, $"core_iter_{iter}", cancellationToken).ConfigureAwait(false);

            onProgress?.Invoke(ProducerPhase.Evaluate, $"Iteration {iter}/{_policy.MaxIterations}: running C# DSP gates...");
            var criticReq = new AudioCriticRequest(
                Mode: "master",
                TargetGenre: _policy.TargetGenre,
                TargetBpm: _policy.TargetBpm,
                TargetKey: _policy.TargetKey,
                MaxGridDriftMs: _policy.MaxGridDriftMs,
                EnableAudioLlm: _analyzer is not null);
            var dspReport = AudioCritic.Evaluate(rendered.Samples, rendered.Channels, rendered.SampleRate, criticReq);

            LowEndMaskingResult? masking = null;
            if (rendered.KickStemSamples is { Length: > 0 } k && rendered.BassStemSamples is { Length: > 0 } b)
                masking = AudioCritic.AnalyzeLowEndMasking(k, rendered.KickChannels, b, rendered.BassChannels, rendered.SampleRate);

            AudioAnalyzerResponse? earRes = null;
            if (_analyzer is not null && !_policy.Stage2FinalAuditOnly)
            {
                var dspJson = JsonSerializer.Serialize(new
                {
                    pass = dspReport.Pass,
                    dsp = dspReport.Dsp,
                    masking,
                    issues = dspReport.Issues
                });
                earRes = await _analyzer.AnalyzeAsync(new AudioAnalyzerRequest(
                    AudioPath: rendered.WavPath,
                    Mode: "master",
                    TargetGenre: _policy.TargetGenre,
                    TargetBpm: _policy.TargetBpm,
                    TargetKey: _policy.TargetKey,
                    DspSummaryJson: dspJson), cancellationToken).ConfigureAwait(false);
            }

            bool isNewBest = best is null || IsBetterCandidate(dspReport, masking, best.DspReport, best.Masking);
            var record = new ProducerIterationRecord(iter, currentPlan, rendered.WavPath, dspReport, masking, earRes, isNewBest);
            history.Add(record);

            if (isNewBest)
            {
                best = record;
                stagnation = 0;
            }
            else
            {
                stagnation++;
            }

            bool allDspGatesGreen = dspReport.Pass && masking?.IsMasking != true;
            bool hasActionableEarFix = earRes is { Available: true } &&
                                       earRes.Observations.Any(o => !string.IsNullOrWhiteSpace(o.SuggestedAction));

            if (allDspGatesGreen && !hasActionableEarFix)
            {
                converged = true;
                stopReason = "dsp_gates_passed";
                break;
            }

            if (stagnation >= _policy.StagnationLimit)
            {
                stopReason = "stagnation_limit";
                break;
            }

            if (iter == _policy.MaxIterations)
            {
                stopReason = "max_iterations";
                break;
            }

            onProgress?.Invoke(ProducerPhase.Patch, $"Iteration {iter}/{_policy.MaxIterations}: requesting targeted patch from best snapshot...");
            var feedbackJson = JsonSerializer.Serialize(new
            {
                best_plan_json = best!.PlanJson,
                latest_dsp_pass = dspReport.Pass,
                latest_dsp = dspReport.Dsp,
                dsp_issues = dspReport.Issues,
                dsp_actions = dspReport.SuggestedActions,
                low_end_masking = masking,
                audio_analyzer = earRes is null ? null : new
                {
                    earRes.AnalyzerId,
                    earRes.Available,
                    earRes.Observations,
                    earRes.Limitations
                }
            });
            currentPlan = await _planner.CompleteJsonAsync(
                SystemPrompt,
                $"Revise the best {_policy.CoreBars}-bar core plan to fix ONLY the reported concrete issues.\n{feedbackJson}",
                cancellationToken).ConfigureAwait(false);
        }

        // Roll forward strictly from the BEST snapshot (never from a regressed final iteration).
        onProgress?.Invoke(ProducerPhase.Arrange, "Expanding best core snapshot into full arrangement...");
        var arrangementPlan = await _planner.CompleteJsonAsync(
            SystemPrompt,
            $"Expand this verified {_policy.CoreBars}-bar core plan into a full arrangement " +
            $"(Intro -> Verse -> Build -> Drop -> Break -> Finale) while preserving its verified sounds and key.\nCore plan: {best!.PlanJson}",
            cancellationToken).ConfigureAwait(false);

        onProgress?.Invoke(ProducerPhase.FinalCheck, "Rendering and checking final arrangement...");
        var arrangedRender = await _renderer.RenderPlanAsync(arrangementPlan, "final_arrangement", cancellationToken).ConfigureAwait(false);
        var finalReport = AudioCritic.Evaluate(
            arrangedRender.Samples,
            arrangedRender.Channels,
            arrangedRender.SampleRate,
            new AudioCriticRequest(
                Mode: "master",
                TargetGenre: _policy.TargetGenre,
                TargetBpm: _policy.TargetBpm,
                TargetKey: _policy.TargetKey,
                MaxGridDriftMs: _policy.MaxGridDriftMs,
                EnableAudioLlm: _analyzer is not null));

        AudioAnalyzerResponse? finalAudit = null;
        if (_analyzer is not null && _policy.Stage2FinalAuditOnly)
        {
            var finalDspJson = JsonSerializer.Serialize(new
            {
                pass = finalReport.Pass,
                dsp = finalReport.Dsp,
                issues = finalReport.Issues,
                best_core_iteration = best.Iteration,
                best_core_masking = best.Masking
            });
            finalAudit = await _analyzer.AnalyzeAsync(new AudioAnalyzerRequest(
                AudioPath: arrangedRender.WavPath,
                Mode: "master",
                TargetGenre: _policy.TargetGenre,
                TargetBpm: _policy.TargetBpm,
                TargetKey: _policy.TargetKey,
                DspSummaryJson: finalDspJson), cancellationToken).ConfigureAwait(false);
        }

        onProgress?.Invoke(ProducerPhase.Completed, $"Completed ({stopReason}, best iteration #{best.Iteration}).");
        return new ProducerLoopResult(converged, stopReason, best, arrangementPlan, finalReport, history, finalAudit);
    }

    internal static bool IsBetterCandidate(
        AudioCriticReport candidateDsp,
        LowEndMaskingResult? candidateMasking,
        AudioCriticReport currentBestDsp,
        LowEndMaskingResult? currentBestMasking)
    {
        int candIssues = candidateDsp.Issues.Count + (candidateMasking?.IsMasking == true ? 1 : 0);
        int bestIssues = currentBestDsp.Issues.Count + (currentBestMasking?.IsMasking == true ? 1 : 0);
        bool candPass = candIssues == 0;
        bool bestPass = bestIssues == 0;

        if (candPass != bestPass) return candPass;
        if (candIssues != bestIssues) return candIssues < bestIssues;

        double candDrift = candidateDsp.Dsp.GridDriftMs ?? double.MaxValue;
        double bestDrift = currentBestDsp.Dsp.GridDriftMs ?? double.MaxValue;
        if (Math.Abs(candDrift - bestDrift) > 0.5) return candDrift < bestDrift;

        return false;
    }
}