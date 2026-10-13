using System.ComponentModel;
using System.Windows.Input;

namespace FastToobar;

public class RelayCommand : ICommand
{
    private Action<object> action;

    public event EventHandler? CanExecuteChanged;

    public RelayCommand(Action<object> action)
    {
        this.action = action;
    }

    public bool CanExecute(object? parameter)
    {
        return true;
    }

    public void Execute(object? parameter)
    {
        action(parameter);
    }
}

/// <summary>
/// An async-aware ICommand implementation that supports cancellation and automatic CanExecute updates.
/// Provides both parameterless and parameterized versions via generics.
/// </summary>
public abstract class AsyncRelayCommandBase : ICommand, INotifyPropertyChanged
{
    private bool _isRunning;
    private CancellationTokenSource? _cts;

    public event EventHandler? CanExecuteChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// True while the command's task is running.
    /// </summary>
    public bool IsRunning
    {
        get => _isRunning;
        protected set
        {
            if (_isRunning == value) return;
            _isRunning = value;
            OnPropertyChanged(nameof(IsRunning));
            OnPropertyChanged(nameof(CanExecuteChanged));
            RaiseCanExecuteChanged();
        }
    }

    public bool CanExecuteOperation => !IsRunning;

    /// <summary>
    /// If true, the command supports cancelling the currently running operation.
    /// </summary>
    public bool CanCancel => _cts != null && !_cts.IsCancellationRequested && IsRunning;

    protected CancellationToken CancellationToken => _cts?.Token ?? CancellationToken.None;

    protected CancellationTokenSource CreateCancellationTokenSource()
    {
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        return _cts;
    }

    /// <summary>
    /// Request cancellation of the running task (if supported).
    /// </summary>
    public void Cancel()
    {
        if (_cts == null) return;
        try { _cts.Cancel(); } catch { /* ignored */ }
        RaiseCanExecuteChanged();
    }

    protected void RaiseCanExecuteChanged()
    {
        System.Windows.Application.Current?.Dispatcher?.Invoke(() =>
        {
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        });
    }

    protected void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public abstract bool CanExecute(object? parameter);
    public abstract void Execute(object? parameter);
}

/// <summary>
/// Non-generic AsyncRelayCommand for parameterless commands.
/// </summary>
public class AsyncRelayCommand : AsyncRelayCommandBase
{
    private readonly Func<CancellationToken, Task> _executeAsync;
    private readonly Func<bool>? _canExecute;

    public AsyncRelayCommand(Func<Task> execute, Func<bool>? canExecute = null)
        : this(ct => execute(), canExecute) { }

    public AsyncRelayCommand(Func<CancellationToken, Task> executeAsync, Func<bool>? canExecute = null)
    {
        _executeAsync = executeAsync ?? throw new ArgumentNullException(nameof(executeAsync));
        _canExecute = canExecute;
    }

    public override bool CanExecute(object? parameter)
    {
        if (IsRunning) return false; // default: disable while running
        return _canExecute?.Invoke() ?? true;
    }

    public override async void Execute(object? parameter)
    {
        if (!CanExecute(parameter)) return;
        IsRunning = true;
        using (CreateCancellationTokenSource())
        {
            try
            {
                await _executeAsync(CancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { /* expected on cancel */ }
            catch (Exception ex)
            {
                // Optionally rethrow or handle: for WPF, marshal exceptions to UI/logging as needed.
                // For now, rethrow on UI thread:
                System.Windows.Application.Current?.Dispatcher?.Invoke(() => throw ex);
            }
            finally
            {
                IsRunning = false;
            }
        }
    }
}

/// <summary>
/// Generic AsyncRelayCommand that accepts a parameter of type T.
/// </summary>
public class AsyncRelayCommand<T> : AsyncRelayCommandBase
{
    private readonly Func<T?, CancellationToken, Task> _executeAsync;
    private readonly Predicate<T?>? _canExecute;

    public AsyncRelayCommand(Func<T?, Task> execute, Predicate<T?>? canExecute = null)
        : this((p, ct) => execute(p), canExecute) { }

    public AsyncRelayCommand(Func<T?, CancellationToken, Task> executeAsync, Predicate<T?>? canExecute = null)
    {
        _executeAsync = executeAsync ?? throw new ArgumentNullException(nameof(executeAsync));
        _canExecute = canExecute;
    }

    public override bool CanExecute(object? parameter)
    {
        if (IsRunning) return false;
        if (_canExecute == null) return true;

        if (parameter == null && default(T) != null)
        {
            // If T is non-nullable value type and parameter is null, cannot execute
            return false;
        }

        return _canExecute((T?)parameter);
    }

    public override async void Execute(object? parameter)
    {
        if (!CanExecute(parameter)) return;
        IsRunning = true;
        using (CreateCancellationTokenSource())
        {
            try
            {
                await _executeAsync((T?)parameter, CancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                System.Windows.Application.Current?.Dispatcher?.Invoke(() => throw ex);
            }
            finally
            {
                IsRunning = false;
            }
        }
    }
}