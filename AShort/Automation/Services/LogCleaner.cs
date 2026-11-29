using AutomationService.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Timer = System.Threading.Timer;

namespace AutomationService.Services;

public class LogCleaner : IHostedService, IDisposable
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly LogWriter _logWriter;
    private readonly ILogger<LogCleaner> _logger;
    private Timer? _timer;

    public LogCleaner(IServiceScopeFactory scopeFactory, LogWriter logWriter, ILogger<LogCleaner> logger)
    {
        _scopeFactory = scopeFactory;
        _logWriter = logWriter;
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
            _logWriter.DeleteLogsOlderThan(30);

            using var scope = _scopeFactory.CreateScope();
            var sessionRepo = scope.ServiceProvider.GetRequiredService<SessionRepository>();
            sessionRepo.DeleteSessionsOlderThan(DateTime.UtcNow.AddDays(-30));

            _logger.LogInformation("LogCleaner cleanup completed");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "LogCleaner cleanup failed");
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
    }
}
