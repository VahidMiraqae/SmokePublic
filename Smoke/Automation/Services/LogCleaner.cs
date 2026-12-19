using AutomationService.Data;
using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Timer = System.Threading.Timer;

namespace AutomationService.Services;

public class LogCleaner : IHostedService, IDisposable
{
    // Task output used to be written a second time into a file per day under Automation\logs. Nothing read those files and
    // every copy of the workspace carried them, so the runner stopped writing them; this clears what older versions left.
    private static string LogFolder => Path.Combine(Smoke.Automation.AutomationDbMigration.GetDataDir(), "logs");

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<LogCleaner> _logger;
    private Timer? _timer;

    public LogCleaner(IServiceScopeFactory scopeFactory, ILogger<LogCleaner> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("LogCleaner starting. Daily cleanup of logs older than 30 days.");
        // Run once at startup, then every 24 hours
        _timer = new Timer(_ => Cleanup(), null, TimeSpan.Zero, TimeSpan.FromHours(24));
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _timer?.Dispose();
        return Task.CompletedTask;
    }

    private void Cleanup()
    {
        try
        {
            _logger.LogInformation("LogCleaner running cleanup");
            DeleteOldTaskLogFiles(LogFolder, 30);

            using var scope = _scopeFactory.CreateScope();
            var sessionRepo = scope.ServiceProvider.GetRequiredService<SessionRepository>();
            sessionRepo.DeleteSessionsOlderThan(DateTime.UtcNow.AddDays(-30));
            // A task can print a great deal now that its row keeps the whole printout, so the recorded output is also
            // bounded in total, oldest first, whatever the calendar says.
            sessionRepo.TrimTaskOutput(MaxTaskOutputChars);

            _logger.LogInformation("LogCleaner cleanup completed");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "LogCleaner cleanup failed");
        }
    }

    /// <summary>Characters of task output the automation database holds at most: about 40 MB of text, which is more than
    /// thirty days of ordinary runs and less than one chatty task on a busy schedule can print.</summary>
    internal const int MaxTaskOutputChars = 20_000_000;

    /// <summary>Deletes the per-day task output files an older version wrote, and the folder once it is empty.</summary>
    internal static void DeleteOldTaskLogFiles(string folder, int days)
    {
        if (!Directory.Exists(folder)) return;
        var cutoff = DateTime.UtcNow.AddDays(-days);
        foreach (var file in Directory.GetFiles(folder, "*.log"))
            if (File.GetLastWriteTimeUtc(file) < cutoff) File.Delete(file);

        // Nothing writes here any more, so once the last file is gone the folder goes with it.
        if (Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder);
    }

    public void Dispose()
    {
        _timer?.Dispose();
    }
}
