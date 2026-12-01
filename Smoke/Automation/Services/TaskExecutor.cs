using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using AutomationService.Models;

namespace AutomationService.Services;

public class TaskExecutor
{
    // Task processes that are running now, so app exit can end them.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, Process> Running = new();

    // Captured output per stream is capped; the rest is still drained so the process cannot block on a full pipe.
    private const int MaxCapturedChars = 1024 * 1024;
    private const string TruncationMarker = "\n[output truncated: exceeded 1 MB]";

    public static void KillAll()
    {
        foreach (var process in Running.Values.ToArray())
        {
            try
            {
                if (!process.HasExited)
                    Process.Start("taskkill", $"/PID {process.Id} /T /F")?.WaitForExit(3000);
            }
            catch { }
        }
    }

    public async Task<TaskResult> ExecuteAsync(TaskDefinition task, CancellationToken cancellationToken, SessionContext? context = null)
    {
        var result = new TaskResult();
        var startInfo = new ProcessStartInfo
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        if (task.Type == "RunCommand")
        {
            startInfo.FileName = "cmd.exe";
            startInfo.Arguments = $"/c {task.Config.Command}";
        }
        else if (task.Type == "RunPowerShellScript")
        {
            startInfo.FileName = "powershell.exe";
            var script = task.Config.ScriptType == "File"
                ? $"& '{task.Config.ScriptFilePath}'"
                : task.Config.Script ?? "";
            var args = task.Config.Arguments ?? "";
            // Encoded so script text may contain double quotes without breaking the command line.
            var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes($"{script} {args}"));
            startInfo.Arguments = $"-NoProfile -ExecutionPolicy Bypass -EncodedCommand {encoded}";
        }
        else
        {
            result.Success = false;
            result.StdErr = $"Unknown task type: {task.Type}";
            return result;
        }

        if (!string.IsNullOrEmpty(task.Config.WorkingDirectory))
            startInfo.WorkingDirectory = task.Config.WorkingDirectory;

        if (context != null)
        {
            startInfo.Environment["AUTOMATION_CONTEXT_JSON"] = JsonSerializer.Serialize(context);
            startInfo.Environment["AUTOMATION_SESSION_ID"] = context.Session.SessionId;
            startInfo.Environment["AUTOMATION_JOB_ID"] = context.Session.JobId;
            startInfo.Environment["AUTOMATION_JOB_NAME"] = context.Session.JobName;
            startInfo.Environment["AUTOMATION_TRIGGER_TYPE"] = context.Session.TriggerType;
            startInfo.Environment["AUTOMATION_TRIGGER_JSON"] = JsonSerializer.Serialize(context.Trigger);
            startInfo.Environment["AUTOMATION_TASK_OUTPUTS_JSON"] = JsonSerializer.Serialize(context.TaskOutputs);
        }

        Process? process = null;
        try
        {
            process = new Process { StartInfo = startInfo };
            process.Start();
            Running.TryAdd(process.Id, process);

            var stdoutTask = ReadCappedAsync(process.StandardOutput);
            var stderrTask = ReadCappedAsync(process.StandardError);

            var completed = await Task.Run(() => process.WaitForExit(task.TimeoutSeconds > 0 ? task.TimeoutSeconds * 1000 : -1));

            if (!completed)
            {
                KillProcessTree(process);
                result.Success = false;
                result.StdErr = "Task timed out.";
                return result;
            }

            await Task.WhenAll(stdoutTask, stderrTask);

            result.ExitCode = process.ExitCode;
            result.StdOut = (await stdoutTask) ?? "";
            result.StdErr = (await stderrTask) ?? "";
            result.Success = IsSuccessExitCode(task.Type, task.Config.Command ?? "", process.ExitCode, task.Config.SuccessExitCodes);

            if (result.Success)
                ParseTaskOutputs(task, result);
        }
        catch (OperationCanceledException)
        {
            result.Success = false;
            result.StdErr = "Task was cancelled.";
        }
        catch (Exception ex)
        {
            result.Success = false;
            result.StdErr = ex.Message;
        }
        finally
        {
            if (process is not null)
            {
                Running.TryRemove(process.Id, out _);
                process.Dispose();
            }
        }

        return result;
    }

    private static async Task<string> ReadCappedAsync(StreamReader reader)
    {
        var captured = new StringBuilder();
        var buffer = new char[8192];
        bool truncated = false;
        int read;
        while ((read = await reader.ReadAsync(buffer, 0, buffer.Length)) > 0)
        {
            if (truncated) continue;

            int room = MaxCapturedChars - captured.Length;
            if (read <= room)
            {
                captured.Append(buffer, 0, read);
            }
            else
            {
                captured.Append(buffer, 0, room);
                truncated = true;
            }
        }

        if (truncated) captured.Append(TruncationMarker);
        return captured.ToString();
    }

    private static void ParseTaskOutputs(TaskDefinition task, TaskResult result)
    {
        var outputs = task.Config.Outputs;
        if (outputs == null || outputs.Count == 0) return;

        try
        {
            using var doc = JsonDocument.Parse(result.StdOut);

            if (outputs.Count == 1)
            {
                result.Outputs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                {
                    [outputs[0].Name] = doc.RootElement.Clone()
                };
                return;
            }

            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                throw new JsonException("Expected a JSON object with one property per declared output.");

            var outputNames = outputs.Select(o => o.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var parsed = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

            foreach (var property in doc.RootElement.EnumerateObject())
            {
                if (outputNames.Contains(property.Name))
                    parsed[property.Name] = property.Value.Clone();
            }

            foreach (var output in outputs)
            {
                if (!parsed.ContainsKey(output.Name))
                    throw new JsonException($"Missing declared output '{output.Name}' in task stdout.");
            }

            result.Outputs = parsed;
        }
        catch (JsonException ex)
        {
            result.Success = false;
            result.StdErr = (string.IsNullOrEmpty(result.StdErr) ? string.Empty : result.StdErr + "\n") +
                $"Task output parsing failed: {ex.Message}";
        }
    }

    private static bool IsSuccessExitCode(string taskType, string command, int exitCode, string? successExitCodes)
    {
        if (!string.IsNullOrEmpty(successExitCodes))
        {
            var codes = successExitCodes.Split(',', StringSplitOptions.RemoveEmptyEntries);
            foreach (var codeStr in codes)
            {
                if (int.TryParse(codeStr.Trim(), out int code) && code == exitCode)
                    return true;
            }
            return false;
        }
        return exitCode == 0;
    }

    private void KillProcessTree(Process process)
    {
        try
        {
            Process.Start("taskkill", $"/PID {process.Id} /T /F")?.WaitForExit(3000);
        }
        catch { }
        if (!process.HasExited)
            process.Kill();
    }
}
