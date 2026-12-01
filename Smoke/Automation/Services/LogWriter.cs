using System.IO;
using System.Text;
using Microsoft.Extensions.Logging;

namespace AutomationService.Services;

public class LogWriter
{
    // Daily cap for one day's task log file. Once reached, further entries for that day are skipped.
    private const long MaxDailyLogBytes = 100L * 1024 * 1024;

    private readonly string _logDir;
    private readonly ILogger<LogWriter> _logger;
    private readonly object _lock = new();
    private StreamWriter? _writer;
    private string? _writerDate;
    private long _bytesWritten;
    private bool _capReached;

    public LogWriter(ILogger<LogWriter> logger)
    {
        _logDir = Path.Combine(Smoke.Automation.AutomationDbMigration.GetDataDir(), "logs");
        _logger = logger;
        Directory.CreateDirectory(_logDir);
    }

    public void WriteTaskLog(string sessionId, string taskId, string taskName, string stdOut, string stdErr)
    {
        try
        {
            var entry = $"[{DateTime.UtcNow:O}] SESSION:{sessionId} TASK:{taskId} NAME:{taskName}\n" +
                        $"STDOUT:\n{stdOut}\n" +
                        $"STDERR:\n{stdErr}\n" +
                        $"---\n";

            lock (_lock)
            {
                var date = DateTime.UtcNow.ToString("yyyy-MM-dd");
                if (_writer == null || _writerDate != date)
                    OpenWriter(date);

                if (_capReached) return;

                var bytes = Encoding.UTF8.GetByteCount(entry);
                if (_bytesWritten + bytes > MaxDailyLogBytes)
                {
                    _capReached = true;
                    _writer!.Write($"[{DateTime.UtcNow:O}] Daily task log size cap reached; further entries for this day are not written.\n");
                    _writer.Flush();
                    return;
                }

                // One buffered writer per day; flushed per entry so each entry is on disk when the call returns.
                _writer!.Write(entry);
                _writer.Flush();
                _bytesWritten += bytes;
            }
        }
        catch (Exception ex)
        {
            // Disk-full safety: log the error but don't crash. Reopen the file on the next write.
            lock (_lock) CloseWriter();
            _logger.LogWarning(ex, "Failed to write task log to disk for session {SessionId}", sessionId);
        }
    }

    public void DeleteLogsOlderThan(int days)
    {
        try
        {
            // Release the open day file so it can be deleted if it is old; it reopens on the next write.
            lock (_lock) CloseWriter();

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

    private void OpenWriter(string date)
    {
        CloseWriter();

        var path = Path.Combine(_logDir, $"{date}.log");
        var existingBytes = File.Exists(path) ? new FileInfo(path).Length : 0;
        _writer = new StreamWriter(
            new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read),
            new UTF8Encoding(false));
        _writerDate = date;
        _bytesWritten = existingBytes;
        _capReached = existingBytes >= MaxDailyLogBytes;
    }

    private void CloseWriter()
    {
        _writer?.Dispose();
        _writer = null;
        _writerDate = null;
    }
}
