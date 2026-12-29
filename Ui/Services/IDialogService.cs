namespace WaveBenchPro;

/// <summary>Abstraction for user-facing dialogs so ViewModels can be unit-tested without WPF windows.</summary>
internal interface IDialogService
{
    void ShowInfo(string message, string? title = null);
    void ShowWarning(string message, string? title = null);
    void ShowError(string message, string? title = null);
    bool ConfirmYesNo(string message, string? title = null);
}