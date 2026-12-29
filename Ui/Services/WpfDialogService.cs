using System.Windows;

namespace WaveBenchPro;

/// <summary>WPF implementation of IDialogService backed by AppDialog.</summary>
internal sealed class WpfDialogService : IDialogService
{
    private readonly Func<Window?> ownerProvider;

    internal WpfDialogService(Func<Window?> ownerProvider)
    {
        this.ownerProvider = ownerProvider ?? throw new ArgumentNullException(nameof(ownerProvider));
    }

    public void ShowInfo(string message, string? title = null) =>
        AppDialog.ShowInfo(ownerProvider(), message, title);

    public void ShowWarning(string message, string? title = null) =>
        AppDialog.ShowWarning(ownerProvider(), message, title);

    public void ShowError(string message, string? title = null) =>
        AppDialog.ShowError(ownerProvider(), message, title);

    public bool ConfirmYesNo(string message, string? title = null) =>
        AppDialog.ConfirmYesNo(ownerProvider(), message, title) == MessageBoxResult.Yes;
}