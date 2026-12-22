using System.Diagnostics;

using Smoke.Files;

using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The runner over a temporary folder: what a copy leaves behind, what a move does to its source, what happens when a
/// destination is already there, and how the run stops when something goes wrong, is paused or is cancelled. A move
/// stopped between its copy and its source has to be finished off by a re-run rather than refused, which is the case
/// the skip rule has to get right. Nothing here needs a second drive - the cross-volume half of a move is reached
/// through the runner's own hooks.
/// </summary>
public sealed class FilePlanRunnerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "smoke-files-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _links = new();

    public FilePlanRunnerTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        foreach (var link in _links)
            try { Directory.Delete(link); } catch { /* the junction goes with the folder */ }

        // A read-only source a move could not take away is left behind in the temporary folder, and a folder holding
        // one will not go either.
        try { Directory.Delete(_root, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Makes a junction, which is what a profile or a OneDrive folder often turns out to be. Unlike a symlink it needs
    /// no rights, so a test can make one.
    /// </summary>
    private string Junction(string name, string target)
    {
        Directory.CreateDirectory(target);
        var link = PathOf(name);
        var info = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        using var process = Process.Start(info)!;
        var made = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (!Directory.Exists(link))
            throw new IOException($"The junction could not be made: {made} {process.StandardError.ReadToEnd()}");

        _links.Add(link);
        return link;
    }

    private string Write(string relative, string text = "abc")
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private string PathOf(string relative) => Path.Combine(_root, relative);

    private static FileStep Step(string source, string destination, string mode = FileStep.ModeCopy, bool overwrite = false) =>
        new() { Id = Guid.NewGuid().ToString("N"), Source = source, Destination = destination, Mode = mode, Overwrite = overwrite };

    private static FilePlan Plan(params FileStep[] steps) =>
        new() { Id = Guid.NewGuid().ToString("N"), Name = "test plan", Steps = steps.ToList() };

    /// <summary>Waits for something to come true, and fails the test with what it saw when it does not.</summary>
    private static async Task UntilAsync(string what, Func<bool> condition, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (condition()) return;
            await Task.Delay(20);
        }
        Assert.Fail($"Timed out waiting for {what}.");
    }

    [Fact]
    public async Task Copy_leaves_the_source_alone_and_the_bytes_behind()
    {
        var source = Write(@"in\a.txt");
        var destination = PathOf(@"out\a.txt");

        var runner = new FilePlanRunner();
        runner.Start(Plan(Step(source, destination)));
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Done, status.State);
        Assert.True(File.Exists(destination));
        Assert.Equal("abc", File.ReadAllText(destination));
        Assert.True(File.Exists(source), "A copy keeps the source.");
        Assert.Equal(1, status.FilesDone);
        Assert.Equal(3, status.BytesDone); // "abc"
        Assert.Equal(0, status.Skipped);
    }

    [Fact]
    public async Task Copy_of_a_folder_keeps_the_shape_under_the_destination()
    {
        Write(@"in\a.txt");
        Write(@"in\sub\b.txt");
        Write(@"in\sub\deeper\c.txt");
        var destination = PathOf("out");

        var runner = new FilePlanRunner();
        runner.Start(Plan(Step(PathOf("in"), destination)));
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Done, status.State);
        Assert.Equal(3, status.FilesDone);
        Assert.True(File.Exists(PathOf(@"out\a.txt")));
        Assert.True(File.Exists(PathOf(@"out\sub\b.txt")));
        Assert.True(File.Exists(PathOf(@"out\sub\deeper\c.txt")));
        Assert.Equal(3, status.Steps[0].FilesTotal);
    }

    [Fact]
    public async Task Move_on_one_volume_renames_and_leaves_nothing_behind()
    {
        Write(@"in\a.txt");
        var destination = PathOf(@"out\a.txt");

        var runner = new FilePlanRunner();
        runner.Start(Plan(Step(PathOf(@"in\a.txt"), destination, FileStep.ModeMove)));
        await runner.UntilFinishedAsync();

        Assert.Equal(FileRunState.Done, runner.Status().State);
        Assert.True(File.Exists(destination));
        Assert.False(File.Exists(PathOf(@"in\a.txt")), "A move takes the source away.");
        // Only a step whose source is a folder removes the folders it leaves empty; a file's folder is the user's.
        Assert.True(Directory.Exists(PathOf("in")));
    }

    [Fact]
    public async Task Move_of_a_folder_takes_its_files_and_removes_the_folder_it_emptied()
    {
        Write(@"in\a.txt");
        Write(@"in\sub\b.txt");

        var runner = new FilePlanRunner();
        runner.Start(Plan(Step(PathOf("in"), PathOf("out"), FileStep.ModeMove)));
        await runner.UntilFinishedAsync();

        Assert.Equal(FileRunState.Done, runner.Status().State);
        Assert.True(File.Exists(PathOf(@"out\a.txt")));
        Assert.True(File.Exists(PathOf(@"out\sub\b.txt")));
        Assert.False(Directory.Exists(PathOf("in")), "The folder the move emptied is gone.");
    }

    [Fact]
    public async Task Move_across_volumes_copies_first_and_deletes_the_source_afterwards()
    {
        var source = Write(@"in\a.txt", "hello");
        var destination = PathOf(@"out\a.txt");

        // The hook says the two paths are not on one volume, which is what an external drive looks like.
        var runner = new FilePlanRunner(hooks: new FilePlanRunnerHooks { OnSameVolume = (_, _) => false });
        runner.Start(Plan(Step(source, destination, FileStep.ModeMove)));
        await runner.UntilFinishedAsync();

        Assert.Equal(FileRunState.Done, runner.Status().State);
        Assert.Equal("hello", File.ReadAllText(destination));
        Assert.False(File.Exists(source), "The source goes once its copy is complete and in place.");
    }

    [Fact]
    public async Task A_destination_of_the_same_length_is_skipped_and_left_alone()
    {
        var source = Write(@"in\a.txt", "newer");
        var destination = Write(@"out\a.txt", "older"); // the same length, so the runner takes it for the copy it already made

        var runner = new FilePlanRunner();
        runner.Start(Plan(Step(source, destination)));
        await runner.UntilFinishedAsync();

        Assert.Equal(FileRunState.Done, runner.Status().State);
        Assert.Equal("older", File.ReadAllText(destination)); // skip means the file is not touched
        Assert.Equal(1, runner.Status().Skipped);
        Assert.True(File.Exists(source));
    }

    [Fact]
    public async Task Overwrite_replaces_a_destination_that_differs()
    {
        var source = Write(@"in\a.txt", "newer");
        var destination = Write(@"out\a.txt", "already there");

        var runner = new FilePlanRunner();
        runner.Start(Plan(Step(source, destination, overwrite: true)));
        await runner.UntilFinishedAsync();

        Assert.Equal(FileRunState.Done, runner.Status().State);
        Assert.Equal("newer", File.ReadAllText(destination));
        Assert.Equal(0, runner.Status().Skipped);
    }

    [Fact]
    public async Task A_destination_of_a_different_length_is_refused_unless_overwrite_is_on()
    {
        Write(@"in\a.txt", "newer");
        Write(@"out\a.txt", "already there");

        var runner = new FilePlanRunner();
        runner.Start(Plan(Step(PathOf(@"in\a.txt"), PathOf(@"out\a.txt"))));
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Failed, status.State);
        Assert.Contains("different size", status.Error);
        Assert.Equal("already there", File.ReadAllText(PathOf(@"out\a.txt")));
    }

    [Fact]
    public async Task A_failed_step_stops_the_run_and_costs_nobody_their_file()
    {
        Write(@"in\a.txt");
        Write(@"in\b.txt");
        // A destination inside its own source is refused before a single byte moves.
        var runner = new FilePlanRunner();
        runner.Start(Plan(
            Step(PathOf("in"), PathOf(@"in\out")),
            Step(PathOf("in"), PathOf("out2"))));
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Failed, status.State);
        Assert.Contains("inside", status.Error);
        Assert.Equal(0, status.StepIndex); // the first step is the one that failed
        Assert.Equal(0, status.FilesDone); // the walk was refused before any file moved
        Assert.False(Directory.Exists(PathOf("out2")), "The step after the failure does not run.");
        Assert.True(Directory.GetFiles(PathOf("in")).Length == 2, "Both source files are still there.");
        Assert.NotNull(status.FailedStepId);
    }

    [Fact]
    public async Task An_error_on_one_file_stops_the_run_and_leaves_the_sources()
    {
        Write(@"in\a.txt");
        Write(@"in\b.txt");
        var staged = false;
        var runner = new FilePlanRunner(new FilePlanRunnerHooks
        {
            CopyFile = (job, _) =>
            {
                // A copy that got as far as its staging file and then failed, the way a full disk does.
                File.WriteAllText(job.Staging, "half");
                staged = true;
                throw new IOException("the disk is full");
            },
        });
        runner.Start(Plan(Step(PathOf("in"), PathOf("out"))));
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Failed, status.State);
        Assert.Equal("the disk is full", status.Error);
        Assert.True(staged, "The copy really had begun, so the half file is what the cleanup has to take away.");
        Assert.True(Directory.GetFiles(PathOf("in")).Length == 2, "A failed copy never deletes its source.");
        // No half file is left beside a good one.
        Assert.Empty(Directory.GetFiles(PathOf("out"), "*.part", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Pause_stops_between_files_and_resume_carries_on()
    {
        for (var i = 0; i < 3; i++) Write($@"in\{i}.txt");

        // The hook holds each file until the test lets it through, so the run can be stopped exactly between two files.
        var permits = new SemaphoreSlim(0);
        var working = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = new FilePlanRunner(new FilePlanRunnerHooks
        {
            CopyFile = async (job, token) =>
            {
                working.TrySetResult(true);
                await permits.WaitAsync(token);
                File.WriteAllText(job.Staging, "x");
                return 1;
            },
        });

        runner.Start(Plan(Step(PathOf("in"), PathOf("out"))));
        await working.Task;      // the first file is in flight
        runner.Pause();
        permits.Release();       // let that file finish; the run then parks before the second

        await UntilAsync("the run to pause", () => runner.Status().State == FileRunState.Paused);
        Assert.Equal(1, runner.Status().FilesDone);

        runner.Resume();
        permits.Release();
        permits.Release();
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Done, status.State);
        Assert.Equal(3, status.FilesDone);
        Assert.Equal(3, Directory.GetFiles(PathOf("out")).Length);
    }

    [Fact]
    public async Task Cancel_stops_the_run_and_leaves_what_it_has_not_reached_alone()
    {
        Write(@"in\a.txt");
        Write(@"in\b.txt");

        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var staged = false;
        var runner = new FilePlanRunner(new FilePlanRunnerHooks
        {
            CopyFile = async (job, token) =>
            {
                // A copy in flight when the cancel lands: the staging file exists and has to be taken away.
                File.WriteAllText(job.Staging, "half");
                staged = true;
                started.TrySetResult(true);
                await Task.Delay(Timeout.Infinite, token); // held until the run is cancelled
                return 0;
            },
        });

        runner.Start(Plan(Step(PathOf("in"), PathOf("out"))));
        await started.Task;
        runner.Cancel();
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Cancelled, status.State);
        // The step the cancel landed in says Cancelled too: a cancelled run over a step still labelled "Working" is a
        // page that does not say where it stopped.
        Assert.Equal(FileStepState.Cancelled, status.Steps[0].State);
        Assert.Null(status.Steps[0].CurrentFile);
        // The run holds its own last file, and the page prints it under the state: a cancelled run has nothing to name.
        Assert.Null(status.CurrentFile);
        Assert.True(staged, "The copy really had begun, so the half file is what the cleanup has to take away.");
        Assert.True(Directory.GetFiles(PathOf("in")).Length == 2, "Nothing that had not been copied is taken away.");
        Assert.Empty(Directory.GetFiles(PathOf("out"), "*.part", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task A_move_that_died_after_its_copy_landed_is_finished_off_rather_than_refused()
    {
        // What an interrupted cross-volume move leaves behind: the copy is complete, the source is still on the drive.
        // Starting the move again has to finish it - take the source away - and not copy what already landed.
        Write(@"in\a.txt", "same");
        Write(@"out\a.txt", "same");

        var runner = new FilePlanRunner(hooks: new FilePlanRunnerHooks { OnSameVolume = (_, _) => false });
        runner.Start(Plan(Step(PathOf(@"in\a.txt"), PathOf(@"out\a.txt"), FileStep.ModeMove)));
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Done, status.State);
        Assert.Equal("same", File.ReadAllText(PathOf(@"out\a.txt")));
        Assert.False(File.Exists(PathOf(@"in\a.txt")), "The source is taken away, so the move is finished.");
        Assert.Equal(1, status.Skipped);
    }

    [Fact]
    public async Task A_move_onto_a_file_of_the_same_length_that_is_not_a_copy_is_refused()
    {
        // The same length is no proof that the file at the destination is the copy a stopped move left there, so the
        // contents are compared: a different file is refused rather than had its source taken away.
        Write(@"in\a.txt", "same");
        Write(@"out\a.txt", "diff");

        var runner = new FilePlanRunner(hooks: new FilePlanRunnerHooks { OnSameVolume = (_, _) => false });
        runner.Start(Plan(Step(PathOf(@"in\a.txt"), PathOf(@"out\a.txt"), FileStep.ModeMove)));
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Failed, status.State);
        Assert.Contains("not a copy", status.Error);
        Assert.Equal(0, status.Skipped);
        Assert.True(File.Exists(PathOf(@"in\a.txt")), "The source stays until the step can finish it.");
        Assert.Equal("diff", File.ReadAllText(PathOf(@"out\a.txt")));
    }

    [Fact]
    public async Task A_cancel_during_the_compare_of_a_move_stops_the_run()
    {
        // The file a stopped move left behind: the runner compares the two before it decides, and that comparison is
        // work the cancel has to reach - it is not a copy, so the copy hooks do not cover it.
        Write(@"in\a.txt", "same");
        Write(@"out\a.txt", "same");

        var comparing = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = new FilePlanRunner(new FilePlanRunnerHooks
        {
            OnSameVolume = (_, _) => false,
            CompareFiles = async (_, _, token) =>
            {
                comparing.TrySetResult(true);
                // Held until the run is cancelled. A cancel that never reached it would end on the timeout instead, so
                // the test fails on what the run did rather than hanging.
                await Task.WhenAny(Task.Delay(Timeout.Infinite, token), Task.Delay(TimeSpan.FromSeconds(10)));
                token.ThrowIfCancellationRequested();
                return true;
            },
        });

        runner.Start(Plan(Step(PathOf(@"in\a.txt"), PathOf(@"out\a.txt"), FileStep.ModeMove)));
        await comparing.Task;
        runner.Cancel();
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Cancelled, status.State);
        Assert.Equal(0, status.Skipped);
        Assert.True(File.Exists(PathOf(@"in\a.txt")), "A cancelled run takes no source away.");
        Assert.True(File.Exists(PathOf(@"out\a.txt")), "The file at the destination is left as it was.");
    }

    [Fact]
    public async Task With_overwrite_on_a_move_finishes_and_takes_the_source_away()
    {
        Write(@"in\a.txt", "new");
        Write(@"out\a.txt", "old!"); // the same length, which a copy would skip and a move must not

        var runner = new FilePlanRunner(hooks: new FilePlanRunnerHooks { OnSameVolume = (_, _) => false });
        runner.Start(Plan(Step(PathOf(@"in\a.txt"), PathOf(@"out\a.txt"), FileStep.ModeMove, overwrite: true)));
        await runner.UntilFinishedAsync();

        Assert.Equal(FileRunState.Done, runner.Status().State);
        Assert.Equal("new", File.ReadAllText(PathOf(@"out\a.txt")));
        Assert.False(File.Exists(PathOf(@"in\a.txt")), "The move is finished, so the source is gone.");
    }

    [Fact]
    public async Task A_read_only_source_is_moved_and_not_left_at_both_ends()
    {
        var source = Write(@"in\a.txt", "archive");
        File.SetAttributes(source, FileAttributes.ReadOnly);

        var runner = new FilePlanRunner(hooks: new FilePlanRunnerHooks { OnSameVolume = (_, _) => false });
        runner.Start(Plan(Step(source, PathOf(@"out\a.txt"), FileStep.ModeMove)));
        await runner.UntilFinishedAsync();

        Assert.Equal(FileRunState.Done, runner.Status().State);
        Assert.Equal("archive", File.ReadAllText(PathOf(@"out\a.txt")));
        Assert.False(File.Exists(source), "The source is gone, so the file is not at both ends.");
    }

    [Fact]
    public async Task A_cancel_while_paused_does_not_move_the_next_file()
    {
        for (var i = 0; i < 3; i++) Write($@"in\{i}.txt");

        var permits = new SemaphoreSlim(0);
        var working = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = new FilePlanRunner(new FilePlanRunnerHooks
        {
            OnSameVolume = (_, _) => false, // so the move goes through the copy, which the test can hold
            CopyFile = async (job, _) =>
            {
                // A copy that ignores the cancellation on purpose: the run's own check is what has to stop it.
                working.TrySetResult(true);
                await permits.WaitAsync();
                File.WriteAllText(job.Staging, "x");
                return 1;
            },
        });

        runner.Start(Plan(Step(PathOf("in"), PathOf("out"), FileStep.ModeMove)));
        await working.Task;
        runner.Pause();
        permits.Release(); // let that file finish; the run then parks before the second
        await UntilAsync("the run to pause", () => runner.Status().State == FileRunState.Paused);

        runner.Cancel();
        permits.Release(); // a run that ignored the cancel would take this file
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Cancelled, status.State);
        Assert.Equal(1, status.FilesDone);
        Assert.Equal(FileStepState.Cancelled, status.Steps[0].State);
        Assert.True(Directory.GetFiles(PathOf("in")).Length == 2, "The cancelled file was not moved.");
    }

    [Fact]
    public async Task A_single_file_step_whose_destination_is_the_source_is_refused()
    {
        var source = Write(@"in\a.txt");

        var runner = new FilePlanRunner();
        runner.Start(Plan(Step(source, source)));
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Failed, status.State);
        Assert.Contains("nothing to do", status.Error);
    }

    [Fact]
    public async Task A_source_that_will_not_go_is_left_with_the_attributes_it_came_with()
    {
        var source = Write(@"in\a.txt", "archive");
        File.SetAttributes(source, FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Archive);

        // A handle the runner cannot delete through - it was not opened for sharing deletes, so no delete goes past
        // it - while still allowing the attributes to be read and written. That is the case where the attributes must
        // not be stripped on the way out: hidden, system and archive bits belong to whatever made the file, and a
        // backup reads them.
        using var held = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

        var runner = new FilePlanRunner(hooks: new FilePlanRunnerHooks { OnSameVolume = (_, _) => false });
        runner.Start(Plan(Step(source, PathOf(@"out\a.txt"), FileStep.ModeMove)));
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Failed, status.State);
        Assert.Contains("could not be removed", status.Error);
        // What a re-run actually has to do now: the copy is already there and complete.
        Assert.Contains("the copy at the destination is complete", status.Error);
        Assert.True(File.Exists(PathOf(@"out\a.txt")), "The copy is in place, so a re-run has only the source to take.");
        Assert.True(File.Exists(source));
        Assert.Equal(FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Archive,
            File.GetAttributes(source));

        File.SetAttributes(source, FileAttributes.Normal); // so the temporary folder can be removed afterwards
    }

    [Fact]
    public async Task A_single_file_step_whose_destination_is_a_drive_root_is_refused()
    {
        // A bare drive is a folder, not a file, and Path.GetDirectoryName has nothing to give for it: the step has to
        // say so rather than crash on it.
        var source = Write(@"in\a.txt");

        var runner = new FilePlanRunner();
        runner.Start(Plan(Step(source, Path.GetPathRoot(_root)!)));
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Failed, status.State);
        Assert.Contains("drive root", status.Error);
        Assert.True(File.Exists(source), "Nothing was touched.");
    }

    [Fact]
    public async Task A_source_too_long_for_windows_is_said_to_be_too_long()
    {
        // Directory.Exists answers false for a path past MAX_PATH rather than throwing, so the step has to say the
        // source could not be read for its length - and fail, rather than finish green over a folder it never moved.
        var longSource = Path.Combine(_root, new string('d', 300), "a.txt");
        Assert.True(longSource.Length > 260); // what Windows allows in a path

        var runner = new FilePlanRunner();
        runner.Start(Plan(Step(longSource, PathOf("out"))));
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Failed, status.State);
        Assert.Contains("longer than", status.Error);
        Assert.Contains("Check the path", status.Error); // both causes are offered, neither is claimed
    }

    [Fact]
    public async Task A_copy_through_a_junction_copies_the_folder_it_points_at()
    {
        // A copy writes only to its destination, so a source that is a link is walked through and the step says so.
        Write(@"target\a.txt");
        var link = Junction("link", PathOf("target"));

        var runner = new FilePlanRunner();
        runner.Start(Plan(Step(link, PathOf("out"))));
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Done, status.State);
        Assert.Equal("abc", File.ReadAllText(PathOf(@"out\a.txt")));
        Assert.Contains("is a link", status.Steps[0].Note);
        Assert.True(File.Exists(PathOf(@"target\a.txt")), "A copy leaves the source alone.");
    }

    [Fact]
    public async Task A_copy_whose_destination_is_inside_what_a_junction_points_at_is_refused()
    {
        // The destination is measured against the folder on the other side of the link, not against the link itself:
        // inside that folder the step would copy its own output into itself, and every run would add another layer.
        Write(@"target\a.txt");
        var link = Junction("link", PathOf("target"));

        var runner = new FilePlanRunner();
        runner.Start(Plan(Step(link, PathOf(@"target\out"))));
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Failed, status.State);
        Assert.Contains("copy a folder into itself", status.Error);
        Assert.False(Directory.Exists(PathOf(@"target\out")), "Nothing was written inside the folder being copied.");
    }

    [Fact]
    public async Task A_move_whose_source_is_a_junction_is_refused()
    {
        // A move through a link takes files out of the folder on the other side, which is not what was asked for.
        Write(@"target\a.txt");
        var link = Junction("link", PathOf("target"));

        var runner = new FilePlanRunner();
        runner.Start(Plan(Step(link, PathOf("out"), FileStep.ModeMove)));
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Failed, status.State);
        Assert.Contains("other side", status.Error);
        Assert.True(File.Exists(PathOf(@"target\a.txt")), "The folder on the other side is untouched.");
    }

    [Fact]
    public async Task A_step_whose_source_is_not_a_path_is_refused_with_the_path()
    {
        // Windows will not take a source that is only spaces, and the exception that throws carries no path in it. The
        // step has not reached a file yet, so the message is the only place the source can be named.
        var runner = new FilePlanRunner();
        runner.Start(Plan(Step("   ", PathOf("out"))));
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Failed, status.State);
        Assert.Contains("could not be read as a path", status.Error);
        Assert.Contains("\"   \"", status.Error);
        Assert.False(Directory.Exists(PathOf("out")), "Nothing was written.");
    }

    [Fact]
    public async Task Only_one_run_at_a_time()
    {
        Write(@"in\a.txt");
        var runner = new FilePlanRunner(new FilePlanRunnerHooks
        {
            CopyFile = async (_, token) => { await Task.Delay(Timeout.Infinite, token); return 0; },
        });

        runner.Start(Plan(Step(PathOf(@"in\a.txt"), PathOf(@"out\a.txt"))));
        var refused = Assert.Throws<InvalidOperationException>(() =>
            runner.Start(Plan(Step(PathOf(@"in\a.txt"), PathOf(@"out2\a.txt")))));
        Assert.Contains("still running", refused.Message);

        runner.Cancel();
        await runner.UntilFinishedAsync();
        Assert.Equal(FileRunState.Cancelled, runner.Status().State);
    }

    [Fact]
    public async Task A_plan_whose_source_is_gone_runs_without_failing()
    {
        // Starting a plan whose move already finished is normal: there is nothing left to move.
        var runner = new FilePlanRunner();
        runner.Start(Plan(Step(PathOf("nowhere"), PathOf("out"))));
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Done, status.State);
        Assert.Equal("The source is not there any more.", status.Steps[0].Note);
        Assert.Equal(0, status.FilesDone);
    }

    [Fact]
    public async Task A_plan_can_be_run_again_and_the_second_run_skips_what_the_first_copied()
    {
        Write(@"in\a.txt");
        var destination = PathOf(@"out\a.txt");

        var runner = new FilePlanRunner();
        runner.Start(Plan(Step(PathOf(@"in\a.txt"), destination)));
        await runner.UntilFinishedAsync();
        Assert.Equal(FileRunState.Done, runner.Status().State);

        runner.Start(Plan(Step(PathOf(@"in\a.txt"), destination))); // re-runnable
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Done, status.State);
        Assert.Equal(1, status.Skipped); // the file the first run copied is left alone the second time
        Assert.Equal(status.BytesTotal, status.BytesDone);
        Assert.True(File.Exists(destination));
    }

    [Fact]
    public async Task The_same_plan_can_be_started_again_after_it_was_cancelled()
    {
        Write(@"in\a.txt");
        var destination = PathOf(@"out\a.txt");
        var calls = 0;

        // The first attempt is held until the test cancels it; the second one runs.
        var runner = new FilePlanRunner(new FilePlanRunnerHooks
        {
            CopyFile = async (job, token) =>
            {
                if (Interlocked.Increment(ref calls) == 1) await Task.Delay(Timeout.Infinite, token);
                File.WriteAllText(job.Staging, "abc");
                return 3;
            },
        });

        runner.Start(Plan(Step(PathOf(@"in\a.txt"), destination)));
        await UntilAsync("the run to reach its file", () => calls == 1);
        runner.Cancel();
        await runner.UntilFinishedAsync();
        Assert.Equal(FileRunState.Cancelled, runner.Status().State);

        runner.Start(Plan(Step(PathOf(@"in\a.txt"), destination)));
        await runner.UntilFinishedAsync();

        var status = runner.Status();
        Assert.Equal(FileRunState.Done, status.State);
        Assert.Equal("abc", File.ReadAllText(destination));
        Assert.True(File.Exists(PathOf(@"in\a.txt")), "A copy keeps the source.");
    }
}
