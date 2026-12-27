using System.Text.Json;

using Smoke.Storage;

namespace Smoke.Files;

/// <summary>
/// One step of a plan: take <see cref="Source"/> and put it at <see cref="Destination"/>, copying it or moving it.
/// The source is one file or a whole folder; a folder is walked and every file inside it travels the same way, into
/// the same place under <see cref="Destination"/>.
/// </summary>
public sealed class FileStep
{
    public const string ModeCopy = "copy";
    public const string ModeMove = "move";

    public string Id { get; set; } = string.Empty;

    /// <summary>A file or a folder on this PC or on another drive.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>
    /// Where the step puts its source: the path the file gets when the source is one file, and the folder that
    /// receives it when the source is a folder. The runner creates it when it is not there yet.
    /// </summary>
    public string Destination { get; set; } = string.Empty;

    /// <summary><see cref="ModeCopy"/> keeps the source where it is; <see cref="ModeMove"/> removes it once its copy is complete.</summary>
    public string Mode { get; set; } = ModeCopy;

    /// <summary>
    /// Replace a destination file that is already there. Off by default: a copy whose destination already holds a file
    /// of the same length is left alone and counted as skipped, and a move whose destination already holds a complete
    /// copy of the source has its source taken away and is counted as skipped too - which is what makes an interrupted
    /// run cheap to start again. A destination that is not that file is refused until this is turned on.
    /// </summary>
    public bool Overwrite { get; set; }

    public bool IsMove => string.Equals(Mode, ModeMove, StringComparison.OrdinalIgnoreCase);
}

/// <summary>A named, ordered list of steps the user can start, stop and start again.</summary>
public sealed class FilePlan
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public List<FileStep> Steps { get; set; } = new();
    public DateTime CreatedUtc { get; set; }
    public DateTime UpdatedUtc { get; set; }
}

/// <summary>
/// Keeps the copy/move plans as one stored item of the workspace, <c>smoke.files.plans</c>: a bare JSON array, the way
/// the notes and the shortcuts are kept. A plan names absolute paths on this PC, so it is never synced to GitHub and
/// never transferred with a workspace (see <see cref="Smoke.Sync.DataSync.MachineLocal"/>) - another PC would be told
/// to move a folder it does not have.
/// </summary>
public sealed class FilePlanStore
{
    public const string Key = "smoke.files.plans";

    private readonly Smoke.Storage.IKvStore _kv;
    private readonly object _lock = new();
    private readonly List<FilePlan> _items;

    public FilePlanStore() : this(Smoke.Data.KvStore.Shared) { }

    /// <summary>The store the plans live in, so a test can hand it a temporary one.</summary>
    internal FilePlanStore(Smoke.Storage.IKvStore store)
    {
        _kv = store;
        _items = Load();
    }

    private List<FilePlan> Load()
    {
        var (value, _) = _kv.Get(Key);
        if (value.ValueKind != JsonValueKind.Array) return new List<FilePlan>();
        try { return JsonSerializer.Deserialize<List<FilePlan>>(value.GetRawText()) ?? new List<FilePlan>(); }
        catch (JsonException) { return new List<FilePlan>(); } // damaged text: the plans start over rather than block the section
    }

    public IReadOnlyList<FilePlan> GetAll()
    {
        lock (_lock) return _items.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public FilePlan? Find(string id)
    {
        lock (_lock) return _items.FirstOrDefault(p => p.Id == id);
    }

    /// <summary>
    /// Saves a plan. A null id makes a new one; an id that is not there is refused rather than recreating the plan
    /// under a new id, the way the notes store does. Throws <see cref="ArgumentException"/> when the name or a step is
    /// not usable, so the caller can hand the message to the user instead of storing a plan that cannot run.
    /// </summary>
    public FilePlan? Upsert(string? id, FilePlan? input)
    {
        lock (_lock)
        {
            var plan = id == null ? null : _items.FirstOrDefault(p => p.Id == id);
            if (plan == null && id != null) return null; // an update for a missing id must not re-create it under a new id
            if (input == null) throw new ArgumentException("No plan was sent.");

            var name = (input.Name ?? string.Empty).Trim();
            if (name.Length == 0) throw new ArgumentException("Give the plan a name.");
            var steps = input.Steps ?? new List<FileStep>();
            if (steps.Count == 0) throw new ArgumentException("A plan needs at least one step.");

            var cleaned = new List<FileStep>(steps.Count);
            foreach (var step in steps)
            {
                if (step == null) throw new ArgumentException("A step cannot be empty.");
                var source = (step.Source ?? string.Empty).Trim();
                var destination = (step.Destination ?? string.Empty).Trim();
                if (source.Length == 0) throw new ArgumentException("Every step needs a source.");
                if (destination.Length == 0) throw new ArgumentException($"Every step needs a destination - \"{source}\" has nowhere to go.");
                var mode = (step.Mode ?? FileStep.ModeCopy).Trim().ToLowerInvariant();
                if (mode is not (FileStep.ModeCopy or FileStep.ModeMove))
                    throw new ArgumentException($"A step is a copy or a move, not \"{step.Mode}\".");

                cleaned.Add(new FileStep
                {
                    Id = string.IsNullOrWhiteSpace(step.Id) ? Guid.NewGuid().ToString("N") : step.Id,
                    Source = source,
                    Destination = destination,
                    Mode = mode,
                    Overwrite = step.Overwrite,
                });
            }

            if (plan == null)
            {
                plan = new FilePlan { Id = Guid.NewGuid().ToString("N"), CreatedUtc = DateTime.UtcNow };
                _items.Add(plan);
            }
            plan.Name = name;
            plan.Steps = cleaned;
            plan.UpdatedUtc = DateTime.UtcNow;
            Save();
            return plan;
        }
    }

    /// <summary>Removes a plan. Returns false when there is no such plan.</summary>
    public bool Delete(string id)
    {
        lock (_lock)
        {
            var plan = _items.FirstOrDefault(p => p.Id == id);
            if (plan == null) return false;
            _items.Remove(plan);
            Save();
            return true;
        }
    }

    private void Save() => _kv.Put(Key, JsonSerializer.SerializeToElement(_items));
}
