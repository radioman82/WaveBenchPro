using System.Windows.Input;

namespace WaveBenchPro;

/// <summary>WPF-free async ICommand for ViewModels with reentrancy protection and structured error forwarding.</summary>
internal sealed class ViewModelAsyncCommand : ICommand
{
    private readonly Func<object?, Task> execute;
    private readonly Func<object?, bool>? canExecute;
    private readonly Action<Exception>? onError;
    private bool isExecuting;

    internal ViewModelAsyncCommand(Func<Task> execute, Func<bool>? canExecute = null, Action<Exception>? onError = null)
        : this(_ => execute(), canExecute is null ? null : _ => canExecute(), onError)
    {
    }

    internal ViewModelAsyncCommand(Func<object?, Task> execute, Func<object?, bool>? canExecute = null, Action<Exception>? onError = null)
    {
        this.execute = execute ?? throw new ArgumentNullException(nameof(execute));
        this.canExecute = canExecute;
        this.onError = onError;
    }

    public event EventHandler? CanExecuteChanged;

    public bool IsExecuting => isExecuting;

    public bool CanExecute(object? parameter) => !isExecuting && (canExecute?.Invoke(parameter) ?? true);

    public void Execute(object? parameter) => _ = ExecuteSafeAsync(parameter);

    private async Task ExecuteSafeAsync(object? parameter)
    {
        try
        {
            await ExecuteAsync(parameter).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError($"[ViewModelAsyncCommand] {ex}");
        }
    }

    public async Task ExecuteAsync(object? parameter = null)
    {
        if (!CanExecute(parameter)) return;
        isExecuting = true;
        RaiseCanExecuteChanged();
        try
        {
            await execute(parameter).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (onError is not null) onError(ex);
            else throw;
        }
        finally
        {
            isExecuting = false;
            RaiseCanExecuteChanged();
        }
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}