using System.Diagnostics;
using System.Text;

namespace Svm.Common.WinCmd;

public class Cmd
{
    private const int TimeoutMs = 5000;

    /// <summary>
    /// Longer default for commands that talk to a remote (fetch/push/pull) or otherwise
    /// legitimately take a while (rebase, large status). The plain 5s default is fine for
    /// local bookkeeping commands but far too short for a network round-trip.
    /// </summary>
    public const int LongTimeoutMs = 120_000;

    public static CommandResult Run(string filename, string argument, string workingDirectory, int timeoutMs = TimeoutMs)
    {
        using var process = new Process();

        process.StartInfo.FileName = filename;

        process.StartInfo.Arguments = argument;
        process.StartInfo.UseShellExecute = false;
        process.StartInfo.RedirectStandardOutput = true;
        process.StartInfo.RedirectStandardError = true;
        process.StartInfo.CreateNoWindow = true;
        process.StartInfo.WorkingDirectory = workingDirectory;

        var output = new StringBuilder();
        var error = new StringBuilder();

        process.OutputDataReceived += (sender, e) => output.AppendLine(e.Data);
        process.ErrorDataReceived += (sender, e) => error.AppendLine(e.Data);

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        bool finished = process.WaitForExit(timeoutMs);


        if (!finished)
        {
            // A timeout is just another way a command can fail, same as a non-zero exit code --
            // it must not throw. This used to throw TimeoutException, which propagated past every
            // caller (none of which catch it) up to WPF's dispatcher, surfacing as a raw
            // unhandled-exception MessageBox with a full stack trace instead of the app's normal
            // "Command failed: ..." reporting. It also skipped RunWithRetry's retry loop entirely,
            // since that loop only re-runs on a returned failure, not a thrown one -- a transient
            // timeout (a slow disk, antivirus scanning git.exe, a cold cache) never got a second try.
            try { process.Kill(); } catch { /* already exited between WaitForExit and here */ }
            return CommandResult.Failure($"'{filename} {argument}' timed out after {timeoutMs}ms and was stopped.");

        }
        var outPut1 = string.Empty;
        try
        {
            outPut1 = output.ToString();
        }
        catch (Exception ex)
        {

        }
        var error1 = string.Empty;
        try
        {
            error1 = error.ToString();
        }
        catch (Exception ex)
        {

        }

        return new CommandResult()
        {
            ExitCode = process.ExitCode,
            Output = outPut1,
            Error = error1
        };
    }

    public static CommandResult RunWithRetry(string filename, string argument, string workingDirectory, int retryCount, bool outputCouldBeEmpty, int timeoutMs = TimeoutMs)
    {
        CommandResult last = null;
        for (int i = 0; i < retryCount; i++)
        {
            var result = Run(filename, argument, workingDirectory, timeoutMs);

            if (result.ExitCode == 0 && (outputCouldBeEmpty || !string.IsNullOrWhiteSpace(result.Output)))
            {
                return result;
            }
            else
            {
                last = result;
                Thread.Sleep(100);
            }
        }
        // Keep the last failure's message so callers can report something useful.
        return CommandResult.Failure(last?.Message);
    }
}
