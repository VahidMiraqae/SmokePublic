using System.Text;
using System.Text.Json;
using AutomationService.Models;

namespace AutomationService.Services;

public class NotificationService
{
    private readonly ILogger<NotificationService> _logger;
    private readonly Dictionary<string, DateTime> _lastSent = new();
    private readonly object _lock = new();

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
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            var payload = new
            {
                title = jobName,
                body
            };
            var json = JsonSerializer.Serialize(payload);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");

            var response = client.PostAsync("http://127.0.0.1:5253/toast", content).GetAwaiter().GetResult();
            if (response.IsSuccessStatusCode)
            {
                _logger.LogInformation("Toast request sent for job {JobName}: {Body}", jobName, body);
            }
            else
            {
                _logger.LogWarning("Toast helper returned {StatusCode} for job {JobName}", (int)response.StatusCode, jobName);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send toast request for job {JobName}. Is the AShort host running?", jobName);
        }
    }

    private void WriteToEventLog(string jobName, string body, string result)
    {
        try
        {
            var source = "AutomationService";
            if (!System.Diagnostics.EventLog.SourceExists(source))
            {
                System.Diagnostics.EventLog.CreateEventSource(source, "Application");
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
