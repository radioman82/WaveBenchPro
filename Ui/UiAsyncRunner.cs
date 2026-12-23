using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace WaveBenchPro;

/// <summary>
/// Centralizes async execution from WPF UI event handlers and commands so exceptions are logged
/// and surfaced cleanly instead of escaping from <c>async void</c> methods.
/// </summary>
internal static class UiAsyncRunner
{
    internal static Action<string, Exception>? ErrorReporter { get; set; }

    internal static async Task RunSafeAsync(
        Func<Task> action,
        string operationName,
        Window? owner = null,
        Action? finallyAction = null)
    {
        ArgumentNullException.ThrowIfNull(action);

        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            // Expected cancellation should not surface as an error dialog.
        }
        catch (Exception ex)
        {
            if (ErrorReporter is not null)
            {
                ErrorReporter(operationName, ex);
            }
            else
            {
                App.LogCrash($"UiAsyncRunner:{operationName}", ex);
                if (Application.Current?.Dispatcher is { } dispatcher)
                {
                    if (dispatcher.CheckAccess())
                        ShowErrorDialog(owner, ex);
                    else
                        dispatcher.Invoke(() => ShowErrorDialog(owner, ex));
                }
            }
        }
        finally
        {
            finallyAction?.Invoke();
        }
    }

    internal static void FireAndForget(
        Func<Task> action,
        string operationName,
        Window? owner = null,
        Action? finallyAction = null)
    {
        _ = RunSafeAsync(action, operationName, owner, finallyAction);
    }

    private static void ShowErrorDialog(Window? owner, Exception ex)
    {
        AppDialog.ShowError(owner, ex.Message);
    }
}

/// <summary>
/// <see cref="ICommand"/> implementation for async UI actions with built-in re-entrancy protection
/// and centralized error reporting.
/// </summary>
internal sealed class AsyncRelayCommand : ICommand
{
    private readonly Func<object?, Task> executeAsync;
    private readonly Func<object?, bool>? canExecute;
    private readonly string operationName;
    private readonly Window? owner;
    private bool isExecuting;

    public AsyncRelayCommand(
        Func<object?, Task> executeAsync,
        string operationName,
        Func<object?, bool>? canExecute = null,
        Window? owner = null)
    {
        this.executeAsync = executeAsync ?? throw new ArgumentNullException(nameof(executeAsync));
        this.operationName = string.IsNullOrWhiteSpace(operationName) ? nameof(AsyncRelayCommand) : operationName;
        this.canExecute = canExecute;
        this.owner = owner;
    }

    public AsyncRelayCommand(
        Func<Task> executeAsync,
        string operationName,
        Func<bool>? canExecute = null,
        Window? owner = null)
        : this(
            _ => executeAsync(),
            operationName,
            canExecute is null ? null : _ => canExecute(),
            owner)
    {
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => !isExecuting && (canExecute?.Invoke(parameter) ?? true);

    public void Execute(object? parameter)
    {
        if (!CanExecute(parameter)) return;
        isExecuting = true;
        RaiseCanExecuteChanged();
        UiAsyncRunner.FireAndForget(
            () => executeAsync(parameter),
            operationName,
            owner,
            () =>
            {
                isExecuting = false;
                RaiseCanExecuteChanged();
            });
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}