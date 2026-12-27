using System.IO;

namespace Smoke.Files;

/// <summary>Where a run stands. The API returns this string as <c>state</c>, and the page switches on it.</summary>
public static class FileRunState
{
    public const string Idle = "idle";
    public const string Running = "running";
    public const string Paused = "paused";
    public const string Done = "done";
    public const string Failed = "failed";
    public const string Cancelled = "cancelled";

    /// <summary>True while a run holds the section: nothing else may start until this one has ended.</summary>
    public static bool Busy(string state) => state is Running or Paused;
}

/// <summary>Where one step of the running plan stands.</summary>
public static class FileStepState
{
    public const string Pending = "pending";
    public const string Running = "running";
    public const string Done = "done";
    public const string Failed = "failed";

    /// <summary>The step a cancelled run stopped in: the run says Cancelled, and so has to the step.</summary>
    public const string Cancelled = "cancelled";
}

/// <summary>One step of the plan as the run sees it: what it holds so far, and why it stopped if it stopped.</summary>
public sealed class FileStepProgress
{
    public string Id { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string Destination { get; set; } = string.Empty;
    public string Mode { get; set; } = FileStep.ModeCopy;
    public string State { get; set; } = FileStepState.Pending;

    /// <summary>Null until the step has begun: its source is walked when the step starts, not when the plan is saved.</summary>
    public long? FilesTotal { get; set; }
    public long? BytesTotal { get; set; }
    public long FilesDone { get; set; }
    public long BytesDone { get; set; }

    /// <summary>Destination files left alone: a copy whose destination already holds one of the same length, and a
    /// move whose destination already holds a complete copy of the source, whose source is then taken away.</summary>
    public long Skipped { get; set; }

    /// <summary>The file being copied or moved right now.</summary>
    public string? CurrentFile { get; set; }

    /// <summary>Something worth saying that is not a failure - a source that is not there any more, folders skipped as links.</summary>
    public string? Note { get; set; }

    public string? Error { get; set; }
}

/// <summary>The whole run, as the page reads it. Built fresh on every read, so a poll never sees half of it.</summary>
public sealed class FileRunStatus
{
    public string State { get; set; } = FileRunState.Idle;

    /// <summary>True from the moment Pause is asked for until the run has actually stopped between two files.</summary>
    public bool PauseRequested { get; set; }

    public string? PlanId { get; set; }
    public string? PlanName { get; set; }
    public int StepCount { get; set; }

    /// <summary>The step being worked on, 0-based, or -1 before the first one starts.</summary>
    public int StepIndex { get; set; }

    public long FilesDone { get; set; }

    /// <summary>Files and bytes found so far: a step is walked when it starts, so this grows through the run.</summary>
    public long FilesTotal { get; set; }
    public long BytesDone { get; set; }
    public long BytesTotal { get; set; }
    public long Skipped { get; set; }

    /// <summary>Bytes per second averaged over the run, and the seconds left at that rate when it can be worked out.</summary>
    public double BytesPerSecond { get; set; }
    public long? EtaSeconds { get; set; }

    public string? CurrentFile { get; set; }
    public DateTime? StartedUtc { get; set; }
    public DateTime? FinishedUtc { get; set; }

    /// <summary>What went wrong, and the step and the file it went wrong on. The run stops at the first failure.</summary>
    public string? Error { get; set; }
    public string? FailedStepId { get; set; }
    public string? FailedPath { get; set; }

    public List<FileStepProgress> Steps { get; set; } = new();
}

/// <summary>What one file transfer is asked to do. The staging path is not the destination: the runner writes the copy
/// there and moves it into place itself, so a run that stops mid-file leaves no half file behind.</summary>
public sealed class FileCopyJob
{
    public required string Source { get; init; }
    public required string Staging { get; init; }
}

/// <summary>
/// The knobs a test turns. Without them the runner streams every file itself; with them a test can take over how one
/// file is copied and decide exactly when the run has reached a file, which is what makes pause and cancel testable.
/// </summary>
public sealed class FilePlanRunnerHooks
{
    /// <summary>
    /// Replaces the byte-stream copy of one file. The replacement must write <see cref="FileCopyJob.Staging"/>, because
    /// the runner renames that file into place, and it returns the bytes it wrote - what the progress counts.
    /// </summary>
    public Func<FileCopyJob, CancellationToken, Task<long>>? CopyFile { get; init; }

    /// <summary>
    /// Replaces the check that decides whether two paths are on one volume. A test sets it to false to run the
    /// cross-volume half of a move - the copy and then the delete - without a second drive to move anything to.
    /// </summary>
    public Func<string, string, bool>? OnSameVolume { get; init; }

    /// <summary>
    /// Replaces the byte-for-byte comparison a move makes against a destination file that is already there. A test sets
    /// it to hold the comparison open, which is what makes a cancel during it testable.
    /// </summary>
    public Func<string, string, CancellationToken, Task<bool>>? CompareFiles { get; init; }
}

/// <summary>
/// Runs a plan's steps in order: copies and moves their files, and reports where the run has got to.
/// </summary>
/// <remarks>
/// It knows nothing about the web, the page or the store - it is given a plan and it moves files - so a test can run
/// it over a temporary folder. One run is active at a time; starting another while one is going is refused.
///
/// A copy is written beside its destination as a <c>.part</c> file and moved into place when it is complete, the way
/// the gallery backup does it, so a run that is killed never leaves a half file that the next run would take for a
/// finished one. A copy whose destination already holds a file of the same length is left alone and counted as
/// skipped, which is what makes an interrupted copy cheap to start again.
///
/// A move on one volume is a rename; across volumes it is a copy and then a delete, and the source is deleted only
/// after its copy is complete and in place - a failed copy never costs the user their file. A move stopped between the
/// two leaves both files there, so a move whose destination already holds a file is compared with its source before it
/// is refused: when the destination really is that copy the source is taken away and the file counts as skipped, so
/// starting an interrupted move again finishes it without copying what already landed. Every file of a folder is
/// handled the same way, so a folder moved to another drive shows its progress file by file.
/// </remarks>
public sealed class FilePlanRunner
{
    // A megabyte at a time: small enough that a pause or a cancel is noticed quickly on a slow drive, large enough
    // that the read is not the bottleneck.
    private const int BufferSize = 1024 * 1024;

    // What Windows allows in a path. Directory.Exists and File.Exists answer false for a longer one rather than
    // throwing, so a source past it has to be named as too long instead of reported as not being there.
    private const int MaxPathLength = 260;

    private readonly object _lock = new();
    private readonly FilePlanRunnerHooks? _hooks;
    private readonly List<FileStepProgress> _steps = new();

    private string _state = FileRunState.Idle;
    private FilePlan? _plan;
    private int _stepIndex = -1;
    private long _filesDone, _filesTotal, _bytesDone, _bytesTotal, _skipped;
    private string? _currentFile;
    private DateTime? _startedUtc, _finishedUtc;
    private bool _pauseRequested;
    private string? _error, _failedStepId, _failedPath;

    private CancellationTokenSource? _cts;
    private TaskCompletionSource<bool>? _resume;
    private Task? _work;

    public FilePlanRunner() : this(null) { }

    internal FilePlanRunner(FilePlanRunnerHooks? hooks) => _hooks = hooks;

    /// <summary>One source file and where it goes, with the size it will cost.</summary>
    private readonly record struct Pending(string Source, string Destination, long Bytes);

    /// <summary>
    /// Starts a run of <paramref name="plan"/> in the background and returns where it stands. Refused while another
    /// run is going, and when the plan has no steps. The plan is copied as it is handed over: the store keeps its plans
    /// in memory and hands out the very objects it holds, so an edit made while the run goes must not change what the
    /// run is doing.
    /// </summary>
    public FileRunStatus Start(FilePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        lock (_lock)
        {
            if (FileRunState.Busy(_state))
                throw new InvalidOperationException(
                    $"\"{NameOf(_plan)}\" is still running. Pause it, resume it or cancel it before starting another plan.");
            if (plan.Steps.Count == 0) throw new ArgumentException("That plan has no steps.");

            _plan = new FilePlan
            {
                Id = plan.Id,
                Name = plan.Name,
                CreatedUtc = plan.CreatedUtc,
                UpdatedUtc = plan.UpdatedUtc,
                Steps = plan.Steps.Select(s => new FileStep
                {
                    Id = s.Id,
                    Source = s.Source,
                    Destination = s.Destination,
                    Mode = s.Mode,
                    Overwrite = s.Overwrite,
                }).ToList(),
            };
            var running = _plan;
            _state = FileRunState.Running;
            _stepIndex = -1;
            _filesDone = _filesTotal = _bytesDone = _bytesTotal = _skipped = 0;
            _currentFile = null;
            _error = null;
            _failedStepId = null;
            _failedPath = null;
            _pauseRequested = false;
            _startedUtc = DateTime.UtcNow;
            _finishedUtc = null;

            _steps.Clear();
            foreach (var step in running.Steps)
                _steps.Add(new FileStepProgress { Id = step.Id, Source = step.Source, Destination = step.Destination, Mode = step.Mode });

            _cts = new CancellationTokenSource();
            _resume = null;
            _work = Task.Run(() => RunAsync(running, _cts.Token));
            return Snapshot();
        }
    }

    /// <summary>
    /// Asks the run to stop after the file it is working on. The state stays <c>running</c> with
    /// <see cref="FileRunStatus.PauseRequested"/> until the runner has reached the gap between two files.
    /// </summary>
    public FileRunStatus Pause()
    {
        lock (_lock)
        {
            // Asked for already, or already stopped between two files: asking again changes nothing.
            if (_state == FileRunState.Paused || _pauseRequested) return Snapshot();
            if (_state != FileRunState.Running) throw new InvalidOperationException("There is no run to pause.");
            if (!_pauseRequested)
            {
                _pauseRequested = true;
                _resume ??= new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            }
            return Snapshot();
        }
    }

    /// <summary>Carries on with a run that was paused, or with one whose pause has not taken effect yet.</summary>
    public FileRunStatus Resume()
    {
        lock (_lock)
        {
            if (!_pauseRequested && _state != FileRunState.Paused)
                throw new InvalidOperationException("There is no paused run to resume.");
            _pauseRequested = false;
            var gate = _resume;
            _resume = null;
            if (_state == FileRunState.Paused) _state = FileRunState.Running;
            gate?.TrySetResult(true);
            return Snapshot();
        }
    }

    /// <summary>Stops the run where it stands. What has already been copied stays; the file being copied is left as a .part.</summary>
    public FileRunStatus Cancel()
    {
        lock (_lock)
        {
            if (!FileRunState.Busy(_state)) throw new InvalidOperationException("There is no run to cancel.");
            return CancelCore();
        }
    }

    /// <summary>Cancels the run when there is one, and does nothing when there is not. Shutting the app down calls this.</summary>
    public void CancelIfRunning()
    {
        lock (_lock)
        {
            if (FileRunState.Busy(_state)) CancelCore();
        }
    }

    private FileRunStatus CancelCore()
    {
        _pauseRequested = false;
        var cts = _cts;
        var gate = _resume;
        _resume = null;
        gate?.TrySetResult(true); // a paused runner is waiting here, and has to wake to see the cancellation
        cts?.Cancel();
        return Snapshot();
    }

    /// <summary>Where the run stands, as the page reads it.</summary>
    public FileRunStatus Status()
    {
        lock (_lock) return Snapshot();
    }

    /// <summary>Finishes when the run ends, whatever the ending. A test waits for this instead of polling.</summary>
    public async Task UntilFinishedAsync()
    {
        Task? work;
        lock (_lock) work = _work;
        if (work != null) await work.ConfigureAwait(false);
    }

    private FileRunStatus Snapshot()
    {
        var elapsed = _startedUtc is null ? TimeSpan.Zero : (DateTime.UtcNow - _startedUtc.Value);
        var speed = elapsed.TotalSeconds > 0 ? _bytesDone / elapsed.TotalSeconds : 0;
        var remaining = _bytesTotal - _bytesDone;

        return new FileRunStatus
        {
            State = _state,
            PauseRequested = _pauseRequested,
            PlanId = _plan?.Id,
            PlanName = _plan?.Name,
            StepCount = _steps.Count,
            StepIndex = _stepIndex,
            FilesDone = _filesDone,
            FilesTotal = _filesTotal,
            BytesDone = _bytesDone,
            BytesTotal = _bytesTotal,
            Skipped = _skipped,
            BytesPerSecond = speed,
            EtaSeconds = speed > 0 && remaining > 0 ? (long)(remaining / speed) : null,
            CurrentFile = _currentFile,
            StartedUtc = _startedUtc,
            FinishedUtc = _finishedUtc,
            Error = _error,
            FailedStepId = _failedStepId,
            FailedPath = _failedPath,
            Steps = _steps.Select(Clone).ToList(),
        };
    }

    private static FileStepProgress Clone(FileStepProgress step) => new()
    {
        Id = step.Id,
        Source = step.Source,
        Destination = step.Destination,
        Mode = step.Mode,
        State = step.State,
        FilesTotal = step.FilesTotal,
        BytesTotal = step.BytesTotal,
        FilesDone = step.FilesDone,
        BytesDone = step.BytesDone,
        Skipped = step.Skipped,
        CurrentFile = step.CurrentFile,
        Note = step.Note,
        Error = step.Error,
    };

    private static string NameOf(FilePlan? plan) => string.IsNullOrWhiteSpace(plan?.Name) ? "A run" : plan!.Name;

    // ---------------------------------------------------------------- the run

    private async Task RunAsync(FilePlan plan, CancellationToken token)
    {
        try
        {
            for (var i = 0; i < plan.Steps.Count; i++)
            {
                await WaitUntilResumedAsync(token);
                // The check is after the wait, not before it: a cancel that woke a paused run must stop the run here,
                // before this step touches a file.
                token.ThrowIfCancellationRequested();

                var step = plan.Steps[i];
                BeginStep(i);
                try
                {
                    await RunStepAsync(step, token);
                    lock (_lock) _steps[i].State = FileStepState.Done;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    // The step the cancel landed in is cancelled too: a run that says Cancelled over a step still
                    // labelled "Working", with the last file it touched, is a page that lies about where it stopped.
                    lock (_lock)
                    {
                        _steps[i].State = FileStepState.Cancelled;
                        _steps[i].CurrentFile = null;
                    }
                    throw;
                }
                catch (Exception ex)
                {
                    // The run stops at the first failure: the steps after it do not run, and no source is deleted.
                    lock (_lock)
                    {
                        _steps[i].State = FileStepState.Failed;
                        _steps[i].Error = ex.Message;
                        _error = ex.Message;
                        _failedStepId = step.Id;
                        _failedPath = _currentFile;
                        _state = FileRunState.Failed;
                        _finishedUtc = DateTime.UtcNow;
                    }
                    return;
                }
            }

            lock (_lock)
            {
                _state = FileRunState.Done;
                _finishedUtc = DateTime.UtcNow;
            }
        }
        catch (OperationCanceledException)
        {
            lock (_lock)
            {
                _state = FileRunState.Cancelled;
                _finishedUtc = DateTime.UtcNow;
                _currentFile = null; // the page prints this under the state, and nothing was being moved when it stopped
            }
        }
        catch (Exception ex)
        {
            lock (_lock)
            {
                _state = FileRunState.Failed;
                _error = ex.Message;
                _failedStepId = _stepIndex >= 0 ? _steps[_stepIndex].Id : null;
                _failedPath = _currentFile;
                _finishedUtc = DateTime.UtcNow;
            }
        }
    }

    private void BeginStep(int index)
    {
        lock (_lock)
        {
            _stepIndex = index;
            _steps[index].State = FileStepState.Running;
            _steps[index].Note = null;
            _steps[index].Error = null;
        }
    }

    private async Task RunStepAsync(FileStep step, CancellationToken token)
    {
        if (!Directory.Exists(step.Source) && !File.Exists(step.Source))
        {
            // Directory.Exists and File.Exists answer false rather than throwing for a path Windows cannot name, so a
            // source too long to be read looks exactly like a source that is not there. What has to be measured is the
            // resolved path: a source that is relative or carries ".." can be short as typed and long once resolved.
            // A step that could not read its source for length fails - a run that finished green over a folder it never
            // moved is worse than one that says so.
            string resolved;
            try { resolved = Path.GetFullPath(step.Source); }
            catch (Exception ex)
            {
                // A source Windows will not take as a path at all - an empty one, or one that is only spaces - throws
                // here, and the exception carries no path in it. The step has not reached a file yet, so there is
                // nothing for the run's failed path to hold either: the message has to carry the path itself.
                throw new IOException($"\"{step.Source}\" could not be read as a path ({ex.Message}). Check the source of this step.");
            }

            if (resolved.Length >= MaxPathLength)
                throw new IOException($"\"{step.Source}\" is longer than the {MaxPathLength} characters Windows allows in a path once it is resolved, so it could not be read. Check the path: one that is wrong reads the same way here. Shorten it, or turn on long paths in Windows.");

            // Starting a plan whose move already finished is normal, not a failure: there is nothing left to move.
            lock (_lock)
            {
                _steps[_stepIndex].State = FileStepState.Done;
                _steps[_stepIndex].Note = "The source is not there any more.";
            }
            return;
        }

        // The walk adds its counts as it goes, so a run over a folder with a hundred thousand files shows the numbers
        // growing while it counts, and a cancel reaches it between two folders.
        var pending = Inventory(step, token);

        foreach (var item in pending)
        {
            await WaitUntilResumedAsync(token);
            // Again after the wait: a cancel that woke the pause must not move this file.
            token.ThrowIfCancellationRequested();

            lock (_lock)
            {
                _currentFile = item.Source;
                _steps[_stepIndex].CurrentFile = item.Source;
            }

            await TransferAsync(item, step, token);

            lock (_lock)
            {
                _steps[_stepIndex].CurrentFile = null;
            }
        }

        if (step.IsMove && Directory.Exists(step.Source)) RemoveEmptyTree(step.Source);
    }

    /// <summary>
    /// Puts one file where it belongs. A copy whose destination already holds a file of the same length is left alone.
    /// A move whose destination already holds a file is compared with its source first: when that file really is the
    /// copy the stopped move left there, the source is taken away and the file counts as skipped, so starting an
    /// interrupted move again finishes it instead of refusing it. Anything else at the destination - a different
    /// length, a length that cannot be read, a file of the same length that is not a copy - is refused unless the step
    /// was told to overwrite it, because a move that leaves its source behind never finishes.
    /// </summary>
    private async Task TransferAsync(Pending item, FileStep step, CancellationToken token)
    {
        if (File.Exists(item.Destination))
        {
            var existing = LengthOf(item.Destination); // null when its size cannot be read
            if (existing is not null && existing == item.Bytes)
            {
                // The length alone is no proof for a move: the file at the destination could be a different file that
                // happens to be the same size, and taking its source away on a guess is how a file is lost. The two are
                // read and compared a buffer at a time, which costs a read pass and never a byte written.
                if (!step.IsMove || await CompareAsync(item.Source, item.Destination, token))
                {
                    lock (_lock)
                    {
                        _skipped++;
                        _filesDone++;
                        _bytesDone += item.Bytes;
                        _steps[_stepIndex].Skipped++;
                        _steps[_stepIndex].FilesDone++;
                        _steps[_stepIndex].BytesDone += item.Bytes;
                    }
                    if (step.IsMove) RemoveSource(item.Source); // the copy that was interrupted is finished off
                    return;
                }
            }

            if (!step.Overwrite)
            {
                var what = existing is null
                    ? "a file whose size could not be read"
                    : existing == item.Bytes ? "a file of the same size that is not a copy of it" : "a file of a different size";
                throw new IOException(step.IsMove
                    ? $"\"{item.Destination}\" already holds {what}. Turn on overwrite for this step to replace it and take the source away."
                    : $"\"{item.Destination}\" already holds {what}. Turn on overwrite for this step to replace it.");
            }
        }

        // A destination with no folder part is a drive root: it is a folder, not a file, so a single-file step has
        // nowhere to put the file. Path.GetDirectoryName answers null or empty for one, and handing that to
        // Directory.CreateDirectory is a crash rather than a refusal.
        var folder = Path.GetDirectoryName(item.Destination);
        if (string.IsNullOrEmpty(folder))
            throw new IOException($"\"{item.Destination}\" is a drive root, so it is a folder and not a file. Give the step a full file name to put it under.");
        Directory.CreateDirectory(folder);

        // A rename moves no bytes, so a move inside one volume costs nothing but the directory entry.
        if (step.IsMove && IsOnOneVolume(item.Source, item.Destination))
        {
            File.Move(item.Source, item.Destination, overwrite: true);
            lock (_lock)
            {
                _filesDone++;
                _steps[_stepIndex].FilesDone++;
            }
            return;
        }

        var staging = item.Destination + ".part";
        long copied;
        try
        {
            copied = await CopyAsync(item.Source, staging, token);
            try { File.SetLastWriteTimeUtc(staging, LastWriteTimeUtcOf(item.Source)); } catch { /* the timestamp is a nicety */ }
            File.Move(staging, item.Destination, overwrite: true);
        }
        catch
        {
            // Never leave the half file beside a good one: the next run would take it for the finished copy.
            try { if (File.Exists(staging)) File.Delete(staging); } catch { /* the caller reports the real failure */ }
            throw;
        }

        lock (_lock)
        {
            _filesDone++;
            _bytesDone += copied;
            _steps[_stepIndex].FilesDone++;
            _steps[_stepIndex].BytesDone += copied;
        }

        // Only here, with the copy complete and in place, does the source go.
        if (step.IsMove) RemoveSource(item.Source);
    }

    /// <summary>
    /// Takes the source of a move away. A read-only source - an archive, an ISO, a backed-up profile - is cleared and
    /// tried once more; when it still will not go the run says so, rather than leaving the file at both ends and
    /// calling the step finished. Only the read-only bit is ever cleared, and the attributes are put back when the
    /// step cannot take the file away: hidden, system and archive bits belong to whatever made the file, not to this.
    /// </summary>
    private static void RemoveSource(string source)
    {
        string why;
        try
        {
            File.Delete(source);
            return;
        }
        catch (Exception ex) { why = ex.Message; } // the attribute is worth one more try before the run gives up

        FileAttributes attributes;
        try { attributes = File.GetAttributes(source); }
        catch (Exception) { throw CouldNotRemove(source, why); }

        try
        {
            if ((attributes & FileAttributes.ReadOnly) != 0)
                File.SetAttributes(source, attributes & ~FileAttributes.ReadOnly);
            File.Delete(source);
            return;
        }
        catch (Exception inner)
        {
            // Leave the file exactly as it was found, so a move that failed does not quietly strip its attributes.
            try { File.SetAttributes(source, attributes); } catch { /* the message below is what the run reports */ }
            throw CouldNotRemove(source, inner.Message);
        }
    }

    private static IOException CouldNotRemove(string source, string why) => new(
        $"\"{source}\" was copied to its destination but could not be removed ({why}). Whatever holds it has to go first - a program with the file open, or its permissions - and then run the step again: the copy at the destination is complete, so all a re-run has to do is take the source away.");

    private async Task<long> CopyAsync(string source, string staging, CancellationToken token)
    {
        if (_hooks?.CopyFile != null) return await _hooks.CopyFile(new FileCopyJob { Source = source, Staging = staging }, token);

        long written = 0;
        var buffer = new byte[BufferSize];
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var output = new FileStream(staging, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous);

        while (true)
        {
            token.ThrowIfCancellationRequested();
            var read = await input.ReadAsync(buffer, token);
            if (read == 0) break;
            await output.WriteAsync(buffer.AsMemory(0, read), token);
            written += read;
        }
        await output.FlushAsync(token);
        return written;
    }

    /// <summary>Whether the file at the destination is the copy a stopped move left there: the hook a test sets, or the bytes.</summary>
    private async Task<bool> CompareAsync(string source, string destination, CancellationToken token) =>
        _hooks?.CompareFiles != null
            ? await _hooks.CompareFiles(source, destination, token)
            : await SameContentAsync(source, destination, token);

    /// <summary>
    /// True when the two files hold the same bytes, read a buffer at a time. Their lengths are already known to match,
    /// which is not proof that the file at a destination is the copy a stopped move left there, and taking its source
    /// away on a guess is how a file is lost - so the contents are compared. It costs a read pass over both files and
    /// writes nothing, and it stops when the run is cancelled.
    /// </summary>
    private static async Task<bool> SameContentAsync(string a, string b, CancellationToken token)
    {
        var left = new byte[BufferSize];
        var right = new byte[BufferSize];
        using var first = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var second = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);

        while (true)
        {
            token.ThrowIfCancellationRequested();
            var readFirst = await first.ReadAsync(left.AsMemory(0, BufferSize), token);
            var readSecond = await second.ReadAsync(right.AsMemory(0, BufferSize), token);
            if (readFirst != readSecond) return false; // one of the two changed under the run
            if (readFirst == 0) return true;
            if (!left.AsSpan(0, readFirst).SequenceEqual(right.AsSpan(0, readSecond))) return false;
        }
    }

    /// <summary>Waits here while the run is paused, and wakes on a resume or a cancel.</summary>
    private async Task WaitUntilResumedAsync(CancellationToken token)
    {
        while (true)
        {
            TaskCompletionSource<bool>? gate;
            lock (_lock)
            {
                if (!_pauseRequested)
                {
                    if (_state == FileRunState.Paused) _state = FileRunState.Running;
                    return;
                }
                _state = FileRunState.Paused;
                gate = _resume;
            }
            if (gate is null) return; // a cancel woke the loop; the token check stops the run
            await gate.Task;
        }
    }

    // ---------------------------------------------------------------- the plan's files

    /// <summary>
    /// Walks the step's source into the list of files it holds and where each of them goes, adding the counts to the
    /// step as it goes so a long walk shows progress and can be cancelled. A folder is walked rather than handed to one
    /// call so a link is not followed, or a junction pointing back up the tree would walk for ever.
    /// </summary>
    /// <remarks>
    /// A path past MAX_PATH is an error for the step, not an empty folder: this build is not long-path aware, so a
    /// subtree too deep to name would otherwise be counted as nothing and the run would say it finished.
    /// </remarks>
    private List<Pending> Inventory(FileStep step, CancellationToken token)
    {
        var root = Path.GetFullPath(step.Source);
        var destination = Path.GetFullPath(step.Destination);

        if (File.Exists(step.Source))
        {
            if (string.Equals(root, destination, StringComparison.OrdinalIgnoreCase))
                throw new IOException($"\"{step.Destination}\" is \"{step.Source}\" itself, so this step has nothing to do.");

            var size = SizeOf(root);
            lock (_lock)
            {
                var progress = _steps[_stepIndex];
                progress.FilesTotal = 1;
                progress.BytesTotal = size;
                _filesTotal++;
                _bytesTotal += size;
            }
            return new List<Pending> { new(root, destination, size) };
        }

        // A move must not go through a link root: the files on the other side are not the ones the user asked to move,
        // and RemoveEmptyTree will not follow the link either. A copy writes only to its destination, so it walks
        // through and says on the step what it copied.
        var rootIsLink = false;
        if (IsLink(root))
        {
            if (step.IsMove)
                throw new IOException($"\"{step.Source}\" is a link, so this step would take files out of the folder on the other side. Point the step at that folder itself.");
            rootIsLink = true;
        }

        // What the step would walk into. A copy goes through a link, so the folder on the other side of it is what the
        // destination has to be measured against: inside that folder the step would copy its own output into itself,
        // and every run after it would add another layer of the same files.
        var walked = root;
        if (rootIsLink)
        {
            walked = LinkTarget(root) ?? throw new IOException(
                $"\"{step.Source}\" is a link and the folder it points at could not be worked out, so the step cannot tell what it would copy.");
        }

        if (destination.Equals(walked, StringComparison.OrdinalIgnoreCase) ||
            destination.StartsWith(walked + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException(rootIsLink
                ? $"\"{step.Destination}\" is inside the folder \"{step.Source}\" points at, so the step would copy a folder into itself."
                : $"\"{step.Destination}\" is inside \"{step.Source}\", so the step would copy a folder into itself.");

        var found = new List<Pending>();
        var links = 0;
        var unreadable = 0;
        var stack = new Stack<string>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            token.ThrowIfCancellationRequested(); // a walk over a hundred thousand folders has to be stoppable
            var directory = stack.Pop();
            string[] files, directories;
            try
            {
                files = Directory.GetFiles(directory);
                directories = Directory.GetDirectories(directory);
            }
            catch (PathTooLongException) { throw; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                unreadable++; // a folder the account cannot read is left out, and the step says so
                continue;
            }

            foreach (var child in directories)
            {
                try
                {
                    if (IsLink(child)) { links++; continue; }
                }
                catch (PathTooLongException) { throw; }
                catch (Exception) { unreadable++; continue; }
                stack.Push(child);
            }

            var batch = new List<Pending>(files.Length);
            foreach (var file in files)
                batch.Add(new Pending(file, Path.Combine(destination, Path.GetRelativePath(root, file)), SizeOf(file)));
            found.AddRange(batch);

            lock (_lock)
            {
                var progress = _steps[_stepIndex];
                progress.FilesTotal = (progress.FilesTotal ?? 0) + batch.Count;
                progress.BytesTotal = (progress.BytesTotal ?? 0) + batch.Sum(p => p.Bytes);
                progress.CurrentFile = directory; // where the walk is, while it counts
                _filesTotal += batch.Count;
                _bytesTotal += batch.Sum(p => p.Bytes);
            }
        }

        lock (_lock)
        {
            var note = new List<string>();
            if (rootIsLink) note.Add($"\"{step.Source}\" is a link, so what was copied is the folder on the other side of it.");
            if (links > 0) note.Add($"{links} folder{(links == 1 ? "" : "s")} were left out because they are links.");
            if (unreadable > 0) note.Add($"{unreadable} folder{(unreadable == 1 ? "" : "s")} could not be read and were left out.");
            if (note.Count > 0) _steps[_stepIndex].Note = string.Join(" ", note);
        }

        return found;
    }

    /// <summary>
    /// Removes the folders a move left empty, deepest first, and the source folder itself when it is empty. A folder
    /// that still holds something - a file this run skipped, or one it could not read - is left where it is, and a link
    /// is never removed through or into: the folder on the other side is not the one the user asked to move.
    /// </summary>
    private static void RemoveEmptyTree(string root)
    {
        if (IsLink(root)) return;

        var stack = new Stack<string>();
        stack.Push(Path.GetFullPath(root));
        var visited = new List<string>();

        while (stack.Count > 0)
        {
            var directory = stack.Pop();
            visited.Add(directory);
            try
            {
                foreach (var child in Directory.GetDirectories(directory))
                {
                    if (IsLink(child)) continue;
                    stack.Push(child);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
        }

        foreach (var directory in visited.OrderByDescending(p => p.Length))
        {
            try { Directory.Delete(directory); } // only an empty folder goes
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* not empty, or not ours to remove */ }
        }
    }

    /// <summary>True for a junction or a symlink: it points somewhere else, so it is neither walked nor removed through.</summary>
    private static bool IsLink(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    /// <summary>
    /// Where a link points: the folder on the other side of a junction or a symlink, or null when it cannot be worked
    /// out. A copy through a link needs it, to know what its destination would land inside.
    /// </summary>
    private static string? LinkTarget(string path)
    {
        try { return Directory.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) { return null; }
    }

    /// <summary>
    /// True when both paths sit on one volume, which is what makes a move a rename instead of a copy and a delete.
    /// The path root decides it, so a UNC share counts as its own volume and <c>C:\a</c> to <c>D:\a</c> does not.
    /// </summary>
    private bool IsOnOneVolume(string a, string b) =>
        _hooks?.OnSameVolume?.Invoke(a, b) ??
        string.Equals(Path.GetPathRoot(Path.GetFullPath(a)), Path.GetPathRoot(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The length of a file, or null when it cannot be read. Two unknown lengths are never treated as equal: that is
    /// how a file would be skipped without anything having been copied.
    /// </summary>
    private static long? LengthOf(string path)
    {
        try { return new FileInfo(path).Length; }
        catch (PathTooLongException) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The size of a source file. A size that cannot be read fails the step rather than counting as zero.</summary>
    private static long SizeOf(string path)
    {
        var length = LengthOf(path);
        if (length is null) throw new IOException($"The size of \"{path}\" could not be read.");
        return length.Value;
    }

    private static DateTime LastWriteTimeUtcOf(string path)
    {
        try { return File.GetLastWriteTimeUtc(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return DateTime.UtcNow; }
    }
}
