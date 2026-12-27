namespace Smoke.Common.WinCmd;

public class CommandResult
{
    public int ExitCode { get; set; }
    public string Output { get; set; } = string.Empty;

    /// <summary>Standard error. Git writes most of its diagnostics here, including on success.</summary>
    public string? Error { get; set; }

    public bool Succeeded => ExitCode == 0;

    /// <summary>True when the process did not exit within the timeout and was stopped. The only failure that is retried.</summary>
    public bool TimedOut { get; set; }

    /// <summary>Best available explanation of a failure, for showing to the user.</summary>
    public string Message
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Error)) return Error.Trim();
            if (!string.IsNullOrWhiteSpace(Output)) return Output.Trim();
            return $"exit code {ExitCode}";
        }
    }

    public static CommandResult Failure(string? error = null)
    {
        return new CommandResult()
        {
            ExitCode = -1,
            // Not null: some callers (e.g. GitRepo.IsGitRepo) call .Output.TrimStart() unconditionally,
            // having only ever seen a real (if empty) completed-process Output before.
            Output = "",
            Error = error
        };
    }

    internal void EnsureSuccess()
    {
        if (ExitCode != 0)
        {
            throw new Exception(Message);
        }
    }
}
