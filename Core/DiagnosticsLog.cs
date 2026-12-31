using System.Diagnostics;

namespace WaveBenchPro;

/// <summary>WPF-free diagnostic logging helper used across Core and UI layers.</summary>
internal static class DiagnosticsLog
{
    internal static void TraceCatch(Exception exception, string context) =>
        Trace.TraceWarning($"[{context}] {exception.GetType().Name}: {exception.Message}");
}