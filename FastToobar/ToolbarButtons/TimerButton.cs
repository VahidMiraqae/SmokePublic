namespace FastToobar.ToolbarButtons;

public class TimerButton : FastButton
{
    private TimeSpan _passed;

    public bool Started { get; set; }
    public TimerButton()
    {
        var ts = AppDataContext.Instance.TimerStart;
        var now = DateTime.Now;
        if (ts is null)
        {
            AppDataContext.Instance.TimerStart = DateTime.Now;
            AppDataContext.Save();
        }
        if (!(ts.Value.Year == now.Year && ts.Value.Month == now.Month && ts.Value.Day == now.Day))
        {
            AppDataContext.Instance.Passed = TimeSpan.Zero;
            AppDataContext.Save();
        }
        CalculateName();

        Action = new AsyncRelayCommand<object?>(Action1);
    }

    private async Task Action1(object obj)
    {
        if (!Started)
        {
            Started = true;
            AppDataContext.Instance.TimerStart = DateTime.Now;
            AppDataContext.Save();
            StartTimer();
        }
        else
        {
            Started = false;
            StopTimer();
            AppDataContext.Save();
        }
    }

    private void StopTimer()
    {
        Cts?.Cancel();
    }

    private void StartTimer()
    {
        Cts = new CancellationTokenSource();
        Task.Run(async () =>
        {
            var h = new PeriodicTimer(TimeSpan.FromSeconds(1));
            try
            {
                while (await h.WaitForNextTickAsync(Cts.Token))
                {
                    Cts.Token.ThrowIfCancellationRequested();
                    App.Current.Dispatcher.Invoke(() => { CalculateName(); });
                    if (((int)_passed.TotalSeconds) % 10 == 0)
                    {
                        var oldPass = AppDataContext.Instance.Passed;
                        AppDataContext.Instance.Passed += (DateTime.Now - AppDataContext.Instance.TimerStart.Value);
                        AppDataContext.Save();
                        AppDataContext.Instance.Passed = oldPass;
                    }
                }
            }
            catch (Exception)
            {
                Started = false;
                AppDataContext.Instance.Passed += (DateTime.Now - AppDataContext.Instance.TimerStart.Value);
                AppDataContext.Save();
                Cts.Dispose();
                Cts = null;
                h.Dispose();
            }
        });
    }

    private void CalculateName()
    {
        if (Started)
        {
            _passed = ((DateTime.Now - AppDataContext.Instance.TimerStart.Value) + AppDataContext.Instance.Passed);
        }
        else
        {
            _passed = (AppDataContext.Instance.Passed);
        }
        Name = _passed.ToString("hh\\:mm\\:ss");
    }

    public CancellationTokenSource Cts { get; private set; }
}
