using System.IO;
using System.Text.Json;
using Smoke.Data;

namespace Smoke.ShareIt;

/// <summary>What the receiving side does with an offer.</summary>
public enum ShareDecision
{
    /// <summary>Waiting for the user to agree or decline.</summary>
    Pending,
    /// <summary>Agreed: the data was added to this PC.</summary>
    Accepted,
    /// <summary>Declined: nothing was added.</summary>
    Declined,
    /// <summary>Never answered, so the offer was dropped.</summary>
    Expired,
}

/// <summary>
/// What the receiving machine may do with the copy it agreed to. The person who shares picks it, so a note handed
/// over to be read stays readable there and cannot be changed or deleted, while an editable copy is the receiver's own.
/// </summary>
public enum ShareMode
{
    /// <summary>The copy can be read on the receiving PC but not changed or deleted there.</summary>
    ReadOnly,
    /// <summary>The copy is the receiving PC's own: it can be changed or deleted there.</summary>
    Editable,
}

/// <summary>What the owner decided about a change another machine made to a copy it holds.</summary>
public enum ShareProposalState
{
    /// <summary>Waiting for the owner to agree or refuse.</summary>
    Pending,
    /// <summary>Agreed: the owner's own copy now holds the change, and every copy it shared was sent it.</summary>
    Approved,
    /// <summary>Refused: the copy that proposed it goes back to what it was.</summary>
    Rejected,
}

/// <summary>
/// A change another machine made to a copy of something this machine shared. The copy keeps the change while it
/// waits, so its user sees it at once; the owner's answer decides whether it stays.
/// One row exists on each of the two machines: the one that changed it (sent) and the one that owns the item (received).
/// </summary>
public sealed class ShareProposal
{
    public string Id { get; set; } = string.Empty;
    public string PeerId { get; set; } = string.Empty;
    public string PeerName { get; set; } = string.Empty;
    public string Module { get; set; } = string.Empty;
    public string ModuleTitle { get; set; } = string.Empty;
    /// <summary>The item on the machine that changed it.</summary>
    public string ItemId { get; set; } = string.Empty;
    /// <summary>The item on the owning machine. Empty on the row of the machine that changed it.</summary>
    public string SourceItemId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    /// <summary>The item as the other machine now has it.</summary>
    public string Data { get; set; } = string.Empty;
    public DateTime SentUtc { get; set; } = DateTime.UtcNow;
    public ShareProposalState State { get; set; } = ShareProposalState.Pending;
    public string? Error { get; set; }
    public DateTime? DecidedUtc { get; set; }
}

/// <summary>State of a share this Smoke sent. Waiting until the other side answers.</summary>
public enum ShareStatus
{
    /// <summary>The offer reached the other Smoke and is waiting for an answer.</summary>
    Waiting,
    /// <summary>The other Smoke agreed; the data is on that PC now.</summary>
    Accepted,
    /// <summary>The other Smoke declined.</summary>
    Declined,
    /// <summary>The offer never reached the other Smoke.</summary>
    Failed,
}

/// <summary>A share this Smoke sent to another machine, and what happened to it.</summary>
public sealed class OutgoingShare
{
    public string Id { get; set; } = string.Empty;
    public string PeerId { get; set; } = string.Empty;
    public string PeerName { get; set; } = string.Empty;
    public string Module { get; set; } = string.Empty;
    public string ModuleTitle { get; set; } = string.Empty;
    public string ItemId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    /// <summary>What the other machine may do with the copy. Editable is the default, so an older Smoke still reads a row without it.</summary>
    public ShareMode Mode { get; set; } = ShareMode.Editable;
    public DateTime SentUtc { get; set; } = DateTime.UtcNow;
    public ShareStatus Status { get; set; } = ShareStatus.Waiting;
    public string? Error { get; set; }
    public DateTime? AnsweredUtc { get; set; }
}

/// <summary>
/// An offer another Smoke sent to this machine. Pending ones are the ones the page asks the user about;
/// FileName is set for an installer, whose bytes wait in the Pending folder until the user agrees.
/// </summary>
public sealed class ReceivedShare
{
    /// <summary>The id of the offer on the machine that sent it: the offer envelope carries it, so the sender's row and this
    /// one are found by the same id, and a later message about that offer names it.</summary>
    public string Id { get; set; } = string.Empty;
    public string PeerId { get; set; } = string.Empty;
    public string PeerName { get; set; } = string.Empty;
    public string Module { get; set; } = string.Empty;
    public string ModuleTitle { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    /// <summary>The captured data, as the module wrote it. Empty for an installer.</summary>
    public string Data { get; set; } = string.Empty;
    public string? FileName { get; set; }
    public long FileSize { get; set; }
    /// <summary>
    /// What this machine may do with the copy, as the sender chose. Editable when the sender said nothing. The sender can
    /// change its mind afterwards, so this is the mode the copy has now, not only the one it arrived with.
    /// </summary>
    public ShareMode Mode { get; set; } = ShareMode.Editable;
    /// <summary>The id of the item on the sending machine. A change made here names it back, so the owner knows which of its own items the change is about.</summary>
    public string ItemId { get; set; } = string.Empty;
    public DateTime ReceivedUtc { get; set; } = DateTime.UtcNow;
    public ShareDecision Decision { get; set; } = ShareDecision.Pending;
    /// <summary>Label of the row this PC created, so the page can link to it.</summary>
    public string? ResultLabel { get; set; }
    public string? Error { get; set; }
    public DateTime? DecidedUtc { get; set; }
}

/// <summary>What the page shows at one time: the shares sent and the offers received, and the changes waiting on each side.</summary>
public sealed class ShareFeed
{
    public List<OutgoingShare> Outgoing { get; set; } = new();
    public List<ReceivedShare> Incoming { get; set; } = new();
    public List<ShareProposal> Proposals { get; set; } = new();
    public List<ShareProposal> SentProposals { get; set; } = new();
}

internal sealed class ShareDocument
{
    public List<OutgoingShare> Outgoing { get; set; } = new();
    public List<ReceivedShare> Incoming { get; set; } = new();
    /// <summary>Changes other machines made to copies of this machine's items, waiting for an answer here.</summary>
    public List<ShareProposal> Proposals { get; set; } = new();
    /// <summary>Changes this machine made to copies of other machines' items, waiting for their owner.</summary>
    public List<ShareProposal> SentProposals { get; set; } = new();
}

/// <summary>
/// Keeps the ShareIt history in the workspace store: what this machine sent and the offers it was asked about.
/// The history is a key like any other, so a backup, an export and a workspace switch cover it; the installer
/// files are the part that cannot go in a database. Pending files wait in ShareIt\Pending until the user agrees,
/// agreed files are moved to ShareIt\Installers, and declined offers take their file out again.
/// </summary>
public sealed class ShareItStore
{
    /// <summary>Decided rows older than this are dropped from the history.</summary>
    public static readonly TimeSpan KeepDecidedFor = TimeSpan.FromDays(14);

    /// <summary>An offer the user has not answered by this age is dropped: the other Smoke has moved on.</summary>
    public static readonly TimeSpan PendingOfferLifetime = TimeSpan.FromMinutes(20);
    public const int MaxHistoryRows = 100;

    /// <summary>The stored key holding the history. It names machines on this LAN, so it is never synced.</summary>
    public const string Key = "smoke.shareit";

    private readonly Smoke.Storage.IKvStore _store;
    private readonly string _root;
    private readonly object _lock = new();

    private ShareDocument? _doc;

    /// <param name="root">Folder holding Pending and Installers. Defaults to %LocalAppData%\Smoke\ShareIt.</param>
    public ShareItStore(string? root = null)
        : this(Smoke.Data.KvStore.Shared, root ?? Path.Combine(AppDir.Root, "ShareIt"))
    {
    }

    /// <summary>The history goes through the store of the workspace it belongs to.</summary>
    internal ShareItStore(Smoke.Storage.IKvStore store, string root)
    {
        _store = store;
        _root = root;
    }

    public string Root => _root;

    /// <summary>Folder holding one share's file while the user has not answered yet.</summary>
    public string PendingFolderFor(string id)
    {
        if (!IsValidId(id)) throw new InvalidOperationException("Unknown share.");
        return Path.Combine(_root, "Pending", id);
    }

    /// <summary>Folder an agreed installer file is kept in, until it is removed from the page.</summary>
    public string InstallersFolder => Path.Combine(_root, "Installers");

    /// <summary>
    /// Full path of a received installer file. Each share keeps its file in its own folder, so two members offering
    /// the same file name do not overwrite each other and the page can show the name as it was sent. Ids are
    /// validated, so this cannot leave the folder.
    /// </summary>
    public string InstallerPathFor(ReceivedShare share)
    {
        if (!IsValidId(share.Id)) throw new InvalidOperationException("Unknown share.");
        var name = Path.GetFileName(share.FileName ?? string.Empty);
        if (name.Length == 0) throw new InvalidOperationException("That share has no file.");
        return Path.Combine(InstallersFolder, share.Id, name);
    }

    /// <summary>Folder one agreed share's file is kept in.</summary>
    public string InstallerFolderFor(string id)
    {
        if (!IsValidId(id)) throw new InvalidOperationException("Unknown share.");
        return Path.Combine(InstallersFolder, id);
    }

    public static bool IsValidId(string? id) =>
        !string.IsNullOrEmpty(id) && id.Length is >= 8 and <= 64 && id.All(char.IsAsciiLetterOrDigit);

    // --- Reading -----------------------------------------------------------------

    public ShareFeed Feed()
    {
        ExpireStale();
        lock (_lock) return new ShareFeed
        {
            Outgoing = Doc().Outgoing.OrderByDescending(s => s.SentUtc).ToList(),
            Incoming = Doc().Incoming.OrderByDescending(s => s.ReceivedUtc).ToList(),
            Proposals = Doc().Proposals.OrderByDescending(p => p.SentUtc).ToList(),
            SentProposals = Doc().SentProposals.OrderByDescending(p => p.SentUtc).ToList(),
        };
    }

    /// <summary>The offers this machine has not answered yet.</summary>
    public List<ReceivedShare> Pending()
    {
        ExpireStale();
        lock (_lock) return Doc().Incoming
            .Where(s => s.Decision == ShareDecision.Pending)
            .OrderBy(s => s.ReceivedUtc)
            .ToList();
    }

    public OutgoingShare? FindOutgoing(string id)
    {
        lock (_lock) return Doc().Outgoing.FirstOrDefault(s => s.Id == id);
    }

    public ReceivedShare? FindReceived(string id)
    {
        lock (_lock) return Doc().Incoming.FirstOrDefault(s => s.Id == id);
    }

    // --- Writing -----------------------------------------------------------------

    public OutgoingShare AddOutgoing(OutgoingShare share)
    {
        lock (_lock)
        {
            Doc().Outgoing.RemoveAll(s => s.Id == share.Id);
            Doc().Outgoing.Add(share);
            Save();
            return share;
        }
    }

    public ReceivedShare AddReceived(ReceivedShare share)
    {
        lock (_lock)
        {
            Doc().Incoming.RemoveAll(s => s.Id == share.Id);
            Doc().Incoming.Add(share);
            Save();
            return share;
        }
    }

    public void UpdateOutgoing(OutgoingShare share)
    {
        lock (_lock)
        {
            var item = Doc().Outgoing.FirstOrDefault(s => s.Id == share.Id) ?? throw new InvalidOperationException("Unknown share.");
            Doc().Outgoing[Doc().Outgoing.IndexOf(item)] = share;
            Save();
        }
    }

    public void UpdateReceived(ReceivedShare share)
    {
        lock (_lock)
        {
            var item = Doc().Incoming.FirstOrDefault(s => s.Id == share.Id) ?? throw new InvalidOperationException("Unknown share.");
            Doc().Incoming[Doc().Incoming.IndexOf(item)] = share;
            Save();
        }
    }

    // --- Changes to a shared copy -------------------------------------------------

    /// <summary>The changes other machines proposed, newest first. Pending ones are the ones the page asks about.</summary>
    public List<ShareProposal> Proposals()
    {
        lock (_lock) return Doc().Proposals.OrderByDescending(p => p.SentUtc).ToList();
    }

    /// <summary>The changes this machine proposed and their owner has not answered yet.</summary>
    public List<ShareProposal> PendingSentProposals()
    {
        lock (_lock) return Doc().SentProposals.Where(p => p.State == ShareProposalState.Pending).ToList();
    }

    public ShareProposal? FindProposal(string id)
    {
        lock (_lock) return Doc().Proposals.FirstOrDefault(p => p.Id == id);
    }

    public ShareProposal? FindSentProposal(string id)
    {
        lock (_lock) return Doc().SentProposals.FirstOrDefault(p => p.Id == id);
    }

    public ShareProposal AddProposal(ShareProposal proposal, bool sent)
    {
        lock (_lock)
        {
            var list = sent ? Doc().SentProposals : Doc().Proposals;
            list.RemoveAll(p => p.Id == proposal.Id);
            list.Add(proposal);
            Save();
            return proposal;
        }
    }

    public void UpdateProposal(ShareProposal proposal, bool sent)
    {
        lock (_lock)
        {
            var list = sent ? Doc().SentProposals : Doc().Proposals;
            var index = list.FindIndex(p => p.Id == proposal.Id);
            if (index < 0) throw new InvalidOperationException("Unknown change.");
            list[index] = proposal;
            Save();
        }
    }

    /// <summary>Forgets a decided row. A file this machine agreed to is taken out with it.</summary>
    public void Forget(string id)
    {
        lock (_lock)
        {
            var incoming = Doc().Incoming.FirstOrDefault(s => s.Id == id);
            if (incoming is not null)
            {
                if (incoming.Decision == ShareDecision.Pending) throw new InvalidOperationException("Answer the offer first.");
                DeleteTree(PendingFolderFor(incoming.Id));
                if (incoming.Decision == ShareDecision.Accepted && incoming.FileName is not null)
                    DeleteTree(InstallerFolderFor(incoming.Id));
                Doc().Incoming.Remove(incoming);
            }
            else if (Doc().Outgoing.RemoveAll(s => s.Id == id) == 0)
                throw new InvalidOperationException("Unknown share.");
            Save();
        }
    }

    /// <summary>
    /// Drops offers that were never answered: the other Smoke has moved on and an installer file left in the
    /// Pending folder would only sit there. Returns how many rows were dropped.
    /// </summary>
    public int ExpireStale()
    {
        lock (_lock)
        {
            var cutoff = DateTime.UtcNow - PendingOfferLifetime;
            var stale = Doc().Incoming
                .Where(s => s.Decision == ShareDecision.Pending && s.ReceivedUtc < cutoff)
                .ToList();
            foreach (var s in stale)
            {
                s.Decision = ShareDecision.Expired;
                s.DecidedUtc = DateTime.UtcNow;
                s.Error = "This offer was not answered in time.";
                DeleteTree(Path.Combine(_root, "Pending", s.Id));
            }
            if (stale.Count > 0) Save();
            return stale.Count;
        }
    }

    /// <summary>Takes an answered offer's file out of the Pending folder.</summary>
    public void DropPending(string id)
    {
        if (!IsValidId(id)) return;
        lock (_lock) DeleteTree(Path.Combine(_root, "Pending", id));
    }

    private ShareDocument Doc()
    {
        if (_doc != null) return _doc;
        var (value, _) = _store.Get(Key);
        _doc = value.ValueKind == JsonValueKind.Object
            ? JsonSerializer.Deserialize<ShareDocument>(value.GetRawText()) ?? new ShareDocument()
            : new ShareDocument();
        Prune(_doc);
        return _doc;
    }

    private void Save() => _store.Put(Key, JsonSerializer.SerializeToElement(Doc()));

    // Decided rows and failed sends are only history, so old ones and the oldest overflow are dropped. A file this
    // machine agreed to keep stays in the Installers folder: dropping history is not a reason to delete it.
    private static void Prune(ShareDocument doc)
    {
        var cutoff = DateTime.UtcNow - KeepDecidedFor;
        doc.Outgoing.RemoveAll(s => s.Status != ShareStatus.Waiting && s.SentUtc < cutoff);
        doc.Incoming.RemoveAll(s => s.Decision != ShareDecision.Pending && s.ReceivedUtc < cutoff);
        doc.Proposals.RemoveAll(p => p.State != ShareProposalState.Pending && p.SentUtc < cutoff);
        doc.SentProposals.RemoveAll(p => p.State != ShareProposalState.Pending && p.SentUtc < cutoff);
        TrimOldest(doc.Outgoing, s => s.SentUtc);
        TrimOldest(doc.Incoming, s => s.ReceivedUtc);
        TrimOldest(doc.Proposals, p => p.SentUtc);
        TrimOldest(doc.SentProposals, p => p.SentUtc);
    }

    private static void TrimOldest<T>(List<T> items, Func<T, DateTime> when)
    {
        if (items.Count <= MaxHistoryRows) return;
        foreach (var old in items.OrderBy(when).Take(items.Count - MaxHistoryRows).ToList()) items.Remove(old);
    }

    private static void DeleteTree(string path)
    {
        if (!Directory.Exists(path)) return;
        foreach (var file in Directory.GetFiles(path, "*", SearchOption.AllDirectories)) File.Delete(file);
        foreach (var dir in Directory.GetDirectories(path, "*", SearchOption.AllDirectories)) Directory.Delete(dir);
        Directory.Delete(path);
    }
}
