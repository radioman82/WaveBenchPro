using System;
using System.Collections.Generic;

namespace WellenEditor;

public sealed record QualityAssessment(
    string Genre,
    int Iteration,
    AudioAnalysisResult TechnicalMetrics,
    IReadOnlyList<string> TechnicalWarnings,
    IReadOnlyDictionary<string, string> ReviewRubric);

/// <summary>
/// Technical quality assessment and structured creative rubric for iterative composition (P4).
/// Separates objective DSP measurements from human listening evaluation.
/// </summary>
public static class CreativeQualityControl
{
    public static QualityAssessment Evaluate(AudioAnalysisResult metrics, string genre = "Italo-Disco", int iteration = 1)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        var warnings = new List<string>();

        if (metrics.Frames == 0)
            warnings.Add("Kein Audiosignal vorhanden (0 Frames).");
        if (metrics.ClippingSamples > 0)
            warnings.Add($"Digitales Clipping erkannt: {metrics.ClippingSamples} Samples >= 0 dBFS.");
        if (metrics.PeakDbfs > -0.3 && metrics.ClippingSamples == 0)
            warnings.Add($"Sehr geringer Headroom (Peak {metrics.PeakDbfs:0.0} dBFS).");
        if (metrics.RmsDbfs < -28.0 && metrics.Frames > 0)
            warnings.Add($"Sehr niedriger Durchschnittspegel (RMS {metrics.RmsDbfs:0.0} dBFS).");
        if (metrics.StereoCorrelation is < 0.0)
            warnings.Add($"Negative Stereokorrelation ({metrics.StereoCorrelation:0.00}) – Phasenauslöschungsrisiko.");
        if (Math.Abs(metrics.DcOffset) > 0.01)
            warnings.Add($"Erhöhter DC-Offset ({metrics.DcOffset:0.0000}).");

        var rubric = new Dictionary<string, string>
        {
            ["Stiltreue"] = $"Prüfen gegen Genre-Skill '{genre}' (Tempo/Harmonik/Soundauswahl)",
            ["Hook & Melodie"] = "Einprägsamkeit und Lead-Präsenz im menschlichen Hörtest bewerten",
            ["Groove & Bassline"] = "Tightness von Kick/Bass/Hi-Hat im Hörtest bewerten",
            ["Arrangement & Variation"] = "Spannungsbogen, Übergänge und Breaks alle 8/16 Takte prüfen",
            ["Mix & Dynamik"] = $"Peak {metrics.PeakDbfs:0.1} dBFS, RMS {metrics.RmsDbfs:0.1} dBFS, Crest {metrics.CrestFactorDb:0.1} dB"
        };

        return new QualityAssessment(genre, iteration, metrics, warnings, rubric);
    }
}
