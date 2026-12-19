using System.Windows;

namespace WellenEditor;

/// <summary>Zentrale MessageBox-Hilfe mit einheitlichen Titeln und konsistentem Diagnose-/Melde-Hinweis.</summary>
internal static class AppDialog
{
    internal static string FormatTitle(string? section = null)
    {
        if (string.IsNullOrWhiteSpace(section)) return "WaveBench Pro";
        var trimmed = section.Trim();
        if (trimmed.StartsWith("WaveBench Pro", StringComparison.Ordinal)) return trimmed;
        return $"WaveBench Pro – {trimmed}";
    }

    internal static string AppendErrorHelp(string message)
    {
        var hint = UiLocalization.T(
            "Bei wiederholten Fehlern: Hilfe → Info zu WaveBench Pro (Diagnose & crash.log).",
            "For recurring errors: Help → About WaveBench Pro (Diagnostics & crash.log).");
        if (message.Contains("crash.log", StringComparison.OrdinalIgnoreCase)) return message;
        return $"{message}\n\n{hint}";
    }

    internal static void ShowError(Window? owner, string message, string? section = null) =>
        Show(owner, AppendErrorHelp(message), FormatTitle(section ?? UiLocalization.T("Fehler", "Error")), MessageBoxButton.OK, MessageBoxImage.Error);

    internal static void ShowWarning(Window? owner, string message, string? section = null) =>
        Show(owner, message, FormatTitle(section), MessageBoxButton.OK, MessageBoxImage.Warning);

    internal static void ShowInfo(Window? owner, string message, string? section = null) =>
        Show(owner, message, FormatTitle(section), MessageBoxButton.OK, MessageBoxImage.Information);

    internal static MessageBoxResult ConfirmYesNo(Window? owner, string message, string? section = null, MessageBoxImage icon = MessageBoxImage.Question) =>
        Show(owner, message, FormatTitle(section), MessageBoxButton.YesNo, icon);

    internal static MessageBoxResult ConfirmYesNoCancel(Window? owner, string message, string? section = null, MessageBoxImage icon = MessageBoxImage.Question) =>
        Show(owner, message, FormatTitle(section), MessageBoxButton.YesNoCancel, icon);

    internal static void TraceCatch(Exception exception, string context) =>
        System.Diagnostics.Trace.TraceWarning($"[{context}] {exception.GetType().Name}: {exception.Message}");

    private static MessageBoxResult Show(Window? owner, string message, string title, MessageBoxButton buttons, MessageBoxImage icon) =>
        owner is not null ? MessageBox.Show(owner, message, title, buttons, icon) : MessageBox.Show(message, title, buttons, icon);
}
