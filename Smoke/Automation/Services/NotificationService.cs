using System.Text.Json;
using AutomationService.Models;
using Microsoft.Extensions.Logging;

namespace AutomationService.Services;

public class NotificationService
{
    private readonly ILogger<NotificationService> _logger;
    private readonly Dictionary<string, DateTime> _lastSent = new();
    private readonly object _lock = new();

    // The event log source is checked once per process, not on every completion.
    private static volatile bool _eventSourceReady;

    public NotificationService(ILogger<NotificationService> logger)
    {
        _logger = logger;
    }

    public void Send(JobDefinition job, SessionResult session)
    {
        var ns = job.Notifications;
        bool shouldSend = (session.Result == "Success" && ns.OnSuccess) ||
                          (session.Result == "Failure" && ns.OnFailure);
        if (!shouldSend) return;

        lock (_lock)
        {
            if (_lastSent.TryGetValue(job.Id, out var last) &&
                ns.ThrottleSeconds > 0 &&
                (DateTime.UtcNow - last).TotalSeconds < ns.ThrottleSeconds)
            {
                _logger.LogDebug("Throttled notification for job {JobId}", job.Id);
                return;
            }
            _lastSent[job.Id] = DateTime.UtcNow;
        }

        var body = ResolveTemplate(session.Result == "Success" ? ns.SuccessText : ns.FailureText, session);
        if (string.IsNullOrWhiteSpace(body))
            body = $"Result: {session.Result}";

        SendToast(job.Name, body);

        if (ns.EventLog)
        {
            WriteToEventLog(job.Name, body, session.Result);
        }
    }

    private string ResolveTemplate(string? template, SessionResult session)
    {
        if (string.IsNullOrWhiteSpace(template)) return string.Empty;

        try
        {
            using var doc = JsonSerializer.SerializeToDocument(session.Context);
            return System.Text.RegularExpressions.Regex.Replace(template, @"\{\{([^}]+)\}\}", match =>
            {
                var path = match.Groups[1].Value.Trim();
                var current = doc.RootElement;
                foreach (var segment in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (current.ValueKind == JsonValueKind.Object && current.TryGetProperty(segment, out var next))
                        current = next;
                    else
                        return string.Empty;
                }
                if (current.ValueKind == JsonValueKind.String) return current.GetString() ?? string.Empty;
                if (current.ValueKind is JsonValueKind.Array or JsonValueKind.Object)
                    return current.GetRawText();
                return current.ToString();
            });
        }
        catch
        {
            return template;
        }
    }

    private void SendToast(string jobName, string body)
    {
        try
        {
            var title = string.IsNullOrWhiteSpace(jobName) ? "Smoke" : jobName;
            var messageId = Smoke.Services.ToastStore.Save(title, body, "/automation");
            Smoke.Data.NotificationLog.Add(title, body);
            Smoke.Services.ToastService.Show(title, body, messageId);
            _logger.LogInformation("Toast shown for job {JobName}: {Body}", jobName, body);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to show toast for job {JobName}", jobName);
        }
    }

    private void WriteToEventLog(string jobName, string body, string result)
    {
        try
        {
            var source = "AutomationService";
            if (!_eventSourceReady)
            {
                if (!System.Diagnostics.EventLog.SourceExists(source))
                {
                    System.Diagnostics.EventLog.CreateEventSource(source, "Application");
                }
                _eventSourceReady = true;
            }
            var entryType = result == "Success"
                ? System.Diagnostics.EventLogEntryType.Information
                : System.Diagnostics.EventLogEntryType.Error;
            System.Diagnostics.EventLog.WriteEntry(source, $"Job: {jobName} | {body}", entryType);
            _logger.LogInformation("EventLog entry written for job {JobName}: {Body}", jobName, body);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to write to Event Log for job {JobName}", jobName);
        }
    }
}
