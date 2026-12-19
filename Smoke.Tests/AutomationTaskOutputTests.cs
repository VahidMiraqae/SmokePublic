using System.IO;
using AutomationService.Data;
using AutomationService.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// What an automation run leaves behind. A task's full output used to be written a second time into a per-day file under
/// <c>Automation\logs</c>, which nothing read and which every copy of the workspace carried; the row of the session's
/// task is the one copy now, so it has to hold what the task printed.
/// </summary>
public sealed class AutomationTaskOutputTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "smoke-autotask-" + Guid.NewGuid().ToString("N"));
    private string DbPath => Path.Combine(_dir, "automation.db");

    private AutomationDbContext Db() => new(new DbContextOptionsBuilder<AutomationDbContext>()
        .UseSqlite($"Data Source={DbPath}").Options);

    public AutomationTaskOutputTests()
    {
        Directory.CreateDirectory(_dir);
        using var db = Db();
        db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>One job with one task, and a session whose task printed <paramref name="stdOut"/> and
    /// <paramref name="stdErr"/>, written the way the runner writes it. Returns the session id.</summary>
    private string Run(string stdOut, string stdErr)
    {
        using var db = Db();
        var jobId = new JobRepository(db).CreateJob(new JobDefinition
        {
            Name = "a job",
            Tasks = { new TaskDefinition { Name = "a task", Config = new TaskConfig { Command = "echo hi" } } }
        });
        var taskId = db.Tasks.Single(t => t.JobId == jobId).Id;

        var sessions = new SessionRepository(db);
        var sessionId = sessions.CreateSession(new SessionRecord { JobId = jobId, TriggerType = "Manual" });
        sessions.UpdateSession(sessionId, "Success", DateTime.UtcNow.ToString("O"), new List<TaskLogRecord>
        {
            new()
            {
                TaskId = taskId,
                TaskName = "a task",
                StartTime = DateTime.UtcNow.ToString("O"),
                EndTime = DateTime.UtcNow.ToString("O"),
                Result = "Success",
                ExitCode = 0,
                StdOut = stdOut,
                StdErr = stdErr,
                OrderInSession = 0,
            }
        });
        return sessionId;
    }

    [Fact]
    public void What_a_task_printed_is_kept_whole()
    {
        // Well past what the row used to hold: a long single line and a long block of short ones.
        var outText = new string('x', 20_000) + "\n" +
                      string.Join("\n", Enumerable.Range(0, 500).Select(i => $"line {i} of what the task printed"));
        var errText = new string('y', 5_000);

        var sessionId = Run(outText, errText);

        using var db = Db();
        var row = db.TaskLogs.Single(t => t.SessionId == sessionId);
        Assert.Equal(outText, row.StdOut);
        Assert.Equal(errText, row.StdErr);
    }

    /// <summary>The Sessions page searches the recorded output, so a line in the middle of a long printout still finds
    /// its session - which it could not when only the first kilobyte was kept.</summary>
    [Fact]
    public void A_session_is_found_by_a_line_in_the_middle_of_a_long_output()
    {
        var marker = "the line nobody expects " + Guid.NewGuid().ToString("N");
        var outText = string.Join("\n", Enumerable.Range(0, 800)
            .Select(i => i == 700 ? marker : $"filler output line {i} that pushes the interesting part down the page"));
        var sessionId = Run(outText, "");

        using var db = Db();
        var sessions = new SessionRepository(db);
        var found = sessions.GetSessions(null, null, null, null, marker, 1, 10, out var total);
        Assert.Equal(1, total);
        Assert.Equal(sessionId, found.Single().SessionId);

        // And the detail page gets the whole text back, not the head of it.
        var detail = sessions.GetSessionDetail(sessionId)!;
        Assert.Equal(outText, detail.Tasks.Single().StdOut);
    }

    /// <summary>One task cannot be allowed to fill the database by printing forever; what is kept is cut, with the cut
    /// said out loud, and the rest of the row survives.</summary>
    [Fact]
    public void Output_far_beyond_the_cap_is_cut_and_says_so()
    {
        var sessionId = Run(new string('z', 4_000_000), "");

        using var db = Db();
        var row = db.TaskLogs.Single(t => t.SessionId == sessionId);
        Assert.NotNull(row.StdOut);
        Assert.True(row.StdOut!.Length < 200_000, $"kept {row.StdOut.Length} characters");
        Assert.Contains("stopped", row.StdOut, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Output is also bounded in total, oldest first: the recent runs are the ones someone is looking at, and a
    /// chatty task on a busy schedule must not fill the database and every copy of it.</summary>
    [Fact]
    public void The_oldest_output_is_dropped_first_when_the_total_grows_past_the_cap()
    {
        var first = Run(new string('a', 4_000), "");
        var second = Run(new string('b', 4_000), "");
        var third = Run(new string('c', 4_000), "");

        using var db = Db();
        new SessionRepository(db).TrimTaskOutput(5_000);

        var rows = db.TaskLogs.OrderBy(t => t.Id).ToList();
        Assert.Equal(3, rows.Count); // the runs are all still there
        Assert.Contains("dropped", rows[0].StdOut);
        Assert.Contains("dropped", rows[1].StdOut);
        Assert.Equal(new string('c', 4_000), rows[2].StdOut); // the newest keeps its printout
        Assert.NotEmpty(rows[0].SessionId);
        Assert.Equal(3, db.Sessions.Count());
        Assert.NotEqual(first, third); // and it was the oldest two that went
        Assert.Equal(second, rows[1].SessionId);
    }

    /// <summary>Nothing under the cap is touched, so an ordinary month of runs is left alone.</summary>
    [Fact]
    public void Output_under_the_cap_is_left_alone()
    {
        var sessionId = Run("a short printout", "a short complaint");

        using var db = Db();
        new SessionRepository(db).TrimTaskOutput(1_000_000);
        Assert.Equal("a short printout", db.TaskLogs.Single(t => t.SessionId == sessionId).StdOut);
    }

    /// <summary>The per-day output files an older version wrote are cleared, and the folder with them once it is empty.
    /// What is recent is left, so a person who was reading yesterday's printout still has it.</summary>
    [Fact]
    public void Old_output_files_from_earlier_versions_are_cleared()
    {
        var folder = Path.Combine(_dir, "logs");
        Directory.CreateDirectory(folder);
        var old = Path.Combine(folder, "2026-11-01.log");
        var recent = Path.Combine(folder, "2026-12-18.log");
        File.WriteAllText(old, "yesterday's printout");
        File.WriteAllText(recent, "today's printout");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-40));
        File.SetLastWriteTimeUtc(recent, DateTime.UtcNow);

        AutomationService.Services.LogCleaner.DeleteOldTaskLogFiles(folder, 30);

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(recent));
        Assert.True(Directory.Exists(folder));

        File.Delete(recent);
        AutomationService.Services.LogCleaner.DeleteOldTaskLogFiles(folder, 30);
        Assert.False(Directory.Exists(folder));

        // And a workspace that never had the folder is not a problem.
        AutomationService.Services.LogCleaner.DeleteOldTaskLogFiles(Path.Combine(_dir, "no-such-folder"), 30);
    }

    [Fact]
    public void Old_sessions_take_their_task_output_with_them()
    {
        var sessionId = Run("printed", "failed");

        using (var backdated = Db())
        {
            var session = backdated.Sessions.Single(s => s.Id == sessionId);
            session.StartTime = DateTime.UtcNow.AddDays(-40).ToString("O");
            backdated.SaveChanges();
        }

        using var db = Db();
        new SessionRepository(db).DeleteSessionsOlderThan(DateTime.UtcNow.AddDays(-30));
        Assert.Empty(db.TaskLogs.ToList());
        Assert.Empty(db.Sessions.ToList());
    }
}
