using System.Text.Json;

using Smoke.Files;
using Smoke.Storage;

using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The plan store over a temporary key/value folder: what it saves, what it refuses to save, and that a store opened
/// again over the same folder reads back what was written.
/// </summary>
public sealed class FilePlanStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "smoke-files-store-" + Guid.NewGuid().ToString("N"));

    public FilePlanStoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { }
    }

    private FilePlanStore Store() => new(new KvFileStore(_dir));

    private static FileStep Step(string source, string destination, string mode = FileStep.ModeCopy) =>
        new() { Source = source, Destination = destination, Mode = mode };

    private static FilePlan Plan(string name, params FileStep[] steps) =>
        new() { Name = name, Steps = steps.ToList() };

    [Fact]
    public void A_new_plan_gets_an_id_and_keeps_its_steps()
    {
        var store = Store();
        var saved = store.Upsert(null, Plan("To the drive", Step(@"C:\in", @"D:\in")));

        Assert.NotNull(saved);
        Assert.False(string.IsNullOrWhiteSpace(saved!.Id));
        Assert.Equal("To the drive", saved.Name);
        Assert.Single(saved.Steps);
        Assert.False(string.IsNullOrWhiteSpace(saved.Steps[0].Id), "A step without an id gets one.");
        Assert.Equal(FileStep.ModeCopy, saved.Steps[0].Mode);
        Assert.NotEqual(default, saved.CreatedUtc);

        var listed = store.GetAll();
        Assert.Single(listed);
        Assert.Equal(saved.Id, listed[0].Id);
        Assert.Same(saved.Id, store.Find(saved.Id)!.Id);
    }

    [Fact]
    public void An_update_replaces_the_name_and_the_steps()
    {
        var store = Store();
        var saved = store.Upsert(null, Plan("One", Step(@"C:\a", @"D:\a")))!;

        var updated = store.Upsert(saved.Id, Plan("Two", Step(@"C:\b", @"D:\b", FileStep.ModeMove), Step(@"C:\c", @"D:\c")));

        Assert.NotNull(updated);
        Assert.Equal(saved.Id, updated!.Id);
        Assert.Equal("Two", updated.Name);
        Assert.Equal(2, updated.Steps.Count);
        Assert.Equal(FileStep.ModeMove, updated.Steps[0].Mode);
        Assert.Single(store.GetAll());
    }

    [Fact]
    public void An_update_of_a_plan_that_is_not_there_is_refused_rather_than_recreated()
    {
        var store = Store();
        Assert.Null(store.Upsert("no-such-id", Plan("Ghost", Step(@"C:\a", @"D:\a"))));
        Assert.Empty(store.GetAll());
    }

    [Fact]
    public void Delete_removes_the_plan_and_says_when_there_was_nothing_to_remove()
    {
        var store = Store();
        var saved = store.Upsert(null, Plan("Gone", Step(@"C:\a", @"D:\a")))!;

        Assert.True(store.Delete(saved.Id));
        Assert.False(store.Delete(saved.Id));
        Assert.Empty(store.GetAll());
    }

    [Fact]
    public void A_plan_without_a_name_is_refused()
    {
        var store = Store();
        var error = Assert.Throws<ArgumentException>(() => store.Upsert(null, Plan("   ", Step(@"C:\a", @"D:\a"))));
        Assert.Contains("name", error.Message);
        Assert.Empty(store.GetAll());
    }

    [Fact]
    public void A_plan_without_steps_is_refused()
    {
        var store = Store();
        Assert.Throws<ArgumentException>(() => store.Upsert(null, Plan("Empty")));
    }

    [Fact]
    public void A_step_without_a_source_or_a_destination_is_refused()
    {
        var store = Store();
        Assert.Throws<ArgumentException>(() => store.Upsert(null, Plan("Bad", Step("", @"D:\a"))));
        Assert.Throws<ArgumentException>(() => store.Upsert(null, Plan("Bad", Step(@"C:\a", "  "))));
        Assert.Empty(store.GetAll());
    }

    [Fact]
    public void A_step_that_is_neither_a_copy_nor_a_move_is_refused()
    {
        var store = Store();
        var error = Assert.Throws<ArgumentException>(() => store.Upsert(null, Plan("Bad", Step(@"C:\a", @"D:\a", "duplicate"))));
        Assert.Contains("copy or a move", error.Message);
    }

    [Fact]
    public void The_plans_are_read_back_by_a_store_opened_over_the_same_folder()
    {
        var saved = Store().Upsert(null, Plan("Kept", Step(@"C:\a", @"D:\a", FileStep.ModeMove), Step(@"C:\b", @"D:\b")))!;

        var again = Store();
        var listed = again.GetAll();
        Assert.Single(listed);
        Assert.Equal(saved.Id, listed[0].Id);
        Assert.Equal("Kept", listed[0].Name);
        Assert.Equal(2, listed[0].Steps.Count);
        Assert.Equal(FileStep.ModeMove, listed[0].Steps[0].Mode);
    }

    [Fact]
    public void An_empty_step_or_a_missing_body_is_refused_rather_than_crashing()
    {
        var store = Store();
        Assert.Throws<ArgumentException>(() => store.Upsert(null, null!));

        // {"steps":[null]} binds to a list holding one null, which used to reach the step's own fields.
        var body = JsonSerializer.Deserialize<FilePlan>("""{"name":"x","steps":[null]}""", Wire)!;
        var error = Assert.Throws<ArgumentException>(() => store.Upsert(null, body));
        Assert.Contains("empty", error.Message);
        Assert.Empty(store.GetAll());
    }

    [Fact]
    public void The_key_is_one_this_pc_keeps_for_itself()
    {
        // A plan names absolute paths, so it is never offered to the GitHub sync and never travels with a workspace.
        Assert.True(Smoke.Sync.DataSync.MachineLocal(FilePlanStore.Key));
        Assert.True(Smoke.Sync.DataSync.LocalOnly(FilePlanStore.Key));
    }

    // The exact body the Files page sends, and the exact names it reads back: what the API puts on the wire has to be
    // what the page sends and what it expects, or the plan saves empty and the progress never moves.
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    [Fact]
    public void The_body_the_page_sends_binds_to_a_plan()
    {
        const string body = """
          {"name":"Big folder to the drive","steps":[{"id":"","source":"C:\\Users\\me\\Videos","destination":"E:\\Backup","mode":"move","overwrite":false}]}
          """;

        var input = JsonSerializer.Deserialize<FilePlan>(body, Wire)!;
        var saved = Store().Upsert(null, input)!;

        Assert.Equal("Big folder to the drive", saved.Name);
        Assert.Single(saved.Steps);
        Assert.Equal(@"C:\Users\me\Videos", saved.Steps[0].Source);
        Assert.Equal(@"E:\Backup", saved.Steps[0].Destination);
        Assert.Equal(FileStep.ModeMove, saved.Steps[0].Mode);
        Assert.False(saved.Steps[0].Overwrite);
        Assert.False(string.IsNullOrWhiteSpace(saved.Steps[0].Id), "A step the page left blank gets an id.");
    }

    [Fact]
    public void The_run_status_carries_every_field_the_page_reads()
    {
        var json = JsonSerializer.Serialize(new FileRunStatus
        {
            State = FileRunState.Running,
            PauseRequested = true,
            PlanId = "p1",
            PlanName = "plan",
            StepCount = 1,
            StepIndex = 0,
            FilesDone = 2,
            FilesTotal = 9,
            BytesDone = 20,
            BytesTotal = 90,
            Skipped = 1,
            BytesPerSecond = 1024,
            EtaSeconds = 7,
            CurrentFile = @"C:\a.txt",
            Steps = new List<FileStepProgress> { new() { Id = "s1", Source = @"C:\a", Destination = @"D:\a", Mode = FileStep.ModeMove, State = FileStepState.Running, FilesTotal = 9, BytesTotal = 90, FilesDone = 2, BytesDone = 20, Skipped = 1, Note = "note", Error = "error" } },
        }, Wire);

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        foreach (var name in new[]
        {
            "state", "pauseRequested", "planId", "planName", "stepCount", "stepIndex", "filesDone", "filesTotal",
            "bytesDone", "bytesTotal", "skipped", "bytesPerSecond", "etaSeconds", "currentFile", "startedUtc",
            "finishedUtc", "error", "failedStepId", "failedPath", "steps",
        })
            Assert.True(root.TryGetProperty(name, out _), $"The run status has no '{name}'.");

        var step = root.GetProperty("steps")[0];
        foreach (var name in new[] { "id", "source", "destination", "mode", "state", "filesTotal", "bytesTotal", "filesDone", "bytesDone", "skipped", "currentFile", "note", "error" })
            Assert.True(step.TryGetProperty(name, out _), $"A step has no '{name}'.");
        Assert.Equal(90, step.GetProperty("bytesTotal").GetInt64());
    }
}
