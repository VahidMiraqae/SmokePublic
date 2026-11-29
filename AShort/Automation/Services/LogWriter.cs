using System.IO;
using Microsoft.Extensions.Logging;

namespace AutomationService.Services;

public class LogWriter
{
    private readonly string _logDir;
    private readonly ILogger<LogWriter> _logger;

    public LogWriter(ILogger<LogWriter> logger)
    {
        _logDir = Path.Combine(AShort.Automation.AutomationDbMigration.GetDataDir(), "logs");
        _logger = logger;
        Directory.CreateDirectory(_logDir);
    }

    public void WriteTaskLog(string sessionId, string taskId, string taskName, string stdOut, string stdErr)
    {
        try
        {
            var filePath = GetLogFilePath();
            var entry = $"[{DateTime.UtcNow:O}] SESSION:{sessionId} TASK:{taskId} NAME:{taskName}\n" +
                        $"STDOUT:\n{stdOut}\n" +
                        $"STDERR:\n{stdErr}\n" +
                        $"---\n";
            File.AppendAllText(filePath, entry);
        }
        catch (Exception ex)
        {
            // Disk-full safety: log the error but don't crash
            _logger.LogWarning(ex, "Failed to write task log to disk for session {SessionId}", sessionId);
        }
    }

    public void DeleteLogsOlderThan(int days)
    {
        try
        {
            var cutoff = DateTime.UtcNow.AddDays(-days);
            foreach (var file in Directory.GetFiles(_logDir, "*.log"))
            {
                if (File.GetLastWriteTimeUtc(file) < cutoff)
                {
                    File.Delete(file);
                    _logger.LogInformation("Deleted old log file: {File}", file);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error cleaning old log files");
        }
    }

    private string GetLogFilePath()
    {
        var date = DateTime.UtcNow.ToString("yyyy-MM-dd");
        return Path.Combine(_logDir, $"{date}.log");
    }
}
