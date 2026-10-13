using System.Windows.Input;

namespace Svm.WpfCommon;

public class AsyncRelayCommand<T> : IBeforeAfterCommand
{
    private readonly Func<T, CancellationToken, Task> _executeAsync;
    private readonly Predicate<T> _canExecute;
    private CancellationTokenSource _lastCts;
    private CancellationTokenSource _cts;
    public bool IsExecuting { get; private set; }
    private readonly bool _allowConcurrentExecutions;
    private readonly Action<Exception> _onException;

    private Action _before;
    private Action _after;

    public AsyncRelayCommand(Func<T, Task> executeAsync) :
        this((t, ct) => executeAsync(t), _ => true, allowConcurrentExecutions: false, onException: null)
    { }

    public AsyncRelayCommand(Func<T, CancellationToken, Task> executeAsync,
                             Predicate<T> canExecute = null,
                             bool allowConcurrentExecutions = false,
                             Action<Exception> onException = null,
                             Action before = null,
                             Action after = null)
    {
        _executeAsync = executeAsync ?? throw new ArgumentNullException(nameof(executeAsync));
        _canExecute = canExecute ?? (_ => true);
        _allowConcurrentExecutions = allowConcurrentExecutions;
        _onException = onException;
        _before = before;
        _after = after;
    }

    public event EventHandler CanExecuteChanged;

    public bool CanExecute(object parameter)
    {
        if (!_allowConcurrentExecutions && IsExecuting) return false;

        T tParam = default;
        if (parameter != null || typeof(T).IsClass)
            tParam = (T)parameter;

        return _canExecute(tParam);
    }

    public async void Execute(object parameter)
    {
        if (!CanExecute(parameter)) return;

        T tParam = parameter != null ? (T)parameter : default;

        IsExecuting = true;
        Raise();
        _lastCts = _cts;
        _cts = new CancellationTokenSource();
        try
        {
            await _executeAsync(tParam, _cts.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _onException?.Invoke(ex);
            // Optionally rethrow or log
        }
        finally
        {
            IsExecuting = false;
            CanCel1();
            _cts = null;
            Raise();
        }
    }

    public void Cancel()
    {
        if (_cts != null && !_cts.IsCancellationRequested)
        {
            CanCel1();
        }
    }

    private void CanCel1()
    {
        try
        {
            _cts.Cancel();
        }
        catch { }
        try
        {
            _lastCts?.Cancel();
        }
        catch { }
    }

    public void Raise() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

    public void ExecuteBefore()
    {
        _before?.Invoke();
    }

    public void ExecuteAfter()
    {
        _after?.Invoke();
    }
}


public interface IBeforeAfterCommand : ICommand
{
    void ExecuteBefore();
    void ExecuteAfter();
}