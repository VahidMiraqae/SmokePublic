using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Smoke.Data;
using Smoke.Services;
using Smoke.ShareIt;

namespace Smoke.Peers;

/// <summary>
/// ShareIt: this Smoke offers one item of its data (a note, a shortcut, an installer file) to another machine on the
/// LAN, and that machine is asked "member X wants to share this with you. Agree?". Nothing is written on the
/// receiving machine until somebody agrees there: an offer only waits in the ShareIt store, and a file that comes
/// with one stays in a ShareIt pending folder until it is kept or thrown away.
/// The offer id is the envelope id, so the answer that comes back names the offer this machine sent.
/// </summary>
public sealed class ShareItFeature : IPeerFeature
{
    public const string OfferKind = "shareit.offer";
    public const string AcceptKind = "shareit.accept";
    public const string DeclineKind = "shareit.decline";

    /// <summary>A change one machine made to a copy of another's item, for its owner to confirm.</summary>
    public const string ProposeKind = "shareit.propose";

    /// <summary>The owner's answer to such a change, carrying its own copy of the item.</summary>
    public const string DecideKind = "shareit.decide";

    /// <summary>A change of mode on a share this machine sent: what the other machine may do with the copy now.</summary>
    public const string ModeKind = "shareit.mode";

    /// <summary>Keeps an offer inside one row of the peer log on both machines.</summary>
    public const int MaxTitleLength = 160;
    public const int MaxDetailLength = 400;

    private readonly ShareItStore _store;
    private readonly ShareModuleRegistry _modules;
    private readonly PeerIdentity _identity;
    private readonly PeerRegistry _registry;

    public ShareItFeature(ShareItStore store, ShareModuleRegistry modules, PeerIdentity identity, PeerRegistry registry)
    {
        _store = store;
        _modules = modules;
        _identity = identity;
        _registry = registry;
    }

    public string Prefix => "shareit";

    // --- What another machine sends us ------------------------------------------------

    public Task HandleAsync(PeerEnvelope envelope)
    {
        switch (envelope.Kind)
        {
            case OfferKind:
                Receive(envelope);
                break;
            case AcceptKind:
                Answer(envelope, agreed: true);
                break;
            case DeclineKind:
                Answer(envelope, agreed: false);
                break;
            case ProposeKind:
                ReceiveProposal(envelope);
                break;
            case DecideKind:
                AnswerProposal(envelope);
                break;
            case ModeKind:
                ChangeMode(envelope);
                break;
            default:
                throw new ArgumentException("This peer does not handle that share message.");
        }
        return Task.CompletedTask;
    }

    /// <summary>
    /// Stores an offer from another member as pending and tells the user about it. No module is touched here: that
    /// only happens once somebody agrees on this machine. Throws ArgumentException for an offer this Smoke will not keep.
    /// </summary>
    private void Receive(PeerEnvelope envelope)
    {
        if (!ShareItStore.IsValidId(envelope.Id)) throw new ArgumentException("The share id is not one this Smoke uses.");
        if (_store.FindReceived(envelope.Id) is not null) throw new ArgumentException("That share was already received.");

        var module = _modules.FindOrNull(ReadString(envelope.Payload, "moduleId"))
            ?? throw new ArgumentException("This Smoke cannot share that kind of data.");

        var title = Clip(ReadString(envelope.Payload, "title"), MaxTitleLength);
        if (title.Length == 0) throw new ArgumentException("The share has no title.");
        var data = ReadString(envelope.Payload, "data");

        var share = new ReceivedShare
        {
            Id = envelope.Id,
            PeerId = envelope.From,
            PeerName = PeerIdentity.CleanName(envelope.FromName),
            Module = module.Id,
            ModuleTitle = module.Title,
            Title = title,
            Detail = Clip(ReadString(envelope.Payload, "detail"), MaxDetailLength),
            // The item on the sending machine, so a change made here can name it back to its owner.
            ItemId = ReadString(envelope.Payload, "itemId"),
            // An offer from an older Smoke carries no mode, and its copy is the receiver's own to change.
            Mode = string.Equals(ReadString(envelope.Payload, "mode"), "readonly", StringComparison.OrdinalIgnoreCase)
                ? ShareMode.ReadOnly
                : ShareMode.Editable,
            Data = data,
            ReceivedUtc = envelope.SentUtc,
        };

        // A file arrives as base64 inside the offer. It waits in a pending folder, and agreeing to the offer only ever
        // keeps it: running an installer stays a decision made on this PC, with its own button.
        var encoded = string.Empty;
        if (module.TakesPath)
        {
            var name = Path.GetFileName(ReadString(envelope.Payload, "fileName"));
            if (!InstallerShareModule.IsAllowed(name)) throw new ArgumentException("That file is not an installer this Smoke accepts.");
            encoded = ReadString(envelope.Payload, "fileData");
            // Base64 is a third larger than the bytes, so reject an oversized file before decoding it.
            if (encoded.Length > InstallerShareModule.MaxFileBytes / 3 * 4 + 4)
                throw new ArgumentException($"Files are limited to {InstallerShareModule.MaxFileBytes / (1024 * 1024)} MB.");
            if (encoded.Length == 0) throw new ArgumentException("The share has no file.");
            byte[] bytes;
            try { bytes = Convert.FromBase64String(encoded); }
            catch (FormatException) { throw new ArgumentException("The file in that share could not be read."); }
            if (bytes.LongLength == 0) throw new ArgumentException("The file in that share is empty.");
            share.FileName = name;
            share.FileSize = bytes.LongLength;
        }
        else if (data.Length == 0)
        {
            throw new ArgumentException("The share has no data.");
        }

        _store.AddReceived(share);

        if (share.FileName is not null)
        {
            var folder = _store.PendingFolderFor(share.Id);
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, share.FileName), Convert.FromBase64String(encoded));
        }

        // The same reminder other features use: a toast that opens the ShareIt page, plus the inbox entry.
        try
        {
            var heading = $"{share.PeerName} wants to share something";
            var body = $"{share.PeerName} wants to share {share.ModuleTitle.ToLowerInvariant()} \"{share.Title}\" with you. Agree?";
            var messageId = ToastStore.Save(heading, body, "/shareit");
            NotificationLog.Add(heading, body);
            ToastService.Show(heading, body, messageId);
        }
        catch
        {
            // A failed toast must not fail the incoming share.
        }
    }

    /// <summary>
    /// Marks an offer this machine sent as agreed or refused. The other machine has already added (or dropped) the
    /// data by the time the answer arrives, so this only updates the row.
    /// </summary>
    private void Answer(PeerEnvelope envelope, bool agreed)
    {
        var outgoing = _store.FindOutgoing(envelope.Id) ?? throw new KeyNotFoundException("That share is not one this Smoke sent.");
        if (outgoing.Status is ShareStatus.Waiting or ShareStatus.Failed)
        {
            outgoing.Status = agreed ? ShareStatus.Accepted : ShareStatus.Declined;
            outgoing.AnsweredUtc = DateTime.UtcNow;
            outgoing.Error = agreed ? null : ReadString(envelope.Payload, "reason");
            _store.UpdateOutgoing(outgoing);
        }
    }

    /// <summary>
    /// The sender changed what its copy may be done with. This machine's row takes the new mode, and a copy it has
    /// already agreed to is flipped to match. An offer this machine never saw - one that was dropped, or one from a
    /// sender that is gone - has no row to update, so the message is passed over. Two quick toggles from the sender can
    /// land here out of order; the row takes whatever arrives last, and a later toggle corrects it.
    /// </summary>
    private void ChangeMode(PeerEnvelope envelope)
    {
        // The offer envelope carries the sender's share id, and this row kept it, so the two machines name the same share.
        var share = _store.FindReceived(envelope.Id);
        if (share is null) return;

        // Only the member this share went to may change its mode: the row keeps who that is and the envelope names the
        // machine that sent it, so a stranger on the LAN cannot unlock a copy this machine agreed to keep read-only.
        if (!string.Equals(envelope.From, share.PeerId, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("That share came from another member.");

        var mode = string.Equals(ReadString(envelope.Payload, "mode"), "readonly", StringComparison.OrdinalIgnoreCase)
            ? ShareMode.ReadOnly
            : ShareMode.Editable;
        share.Mode = mode;
        _store.UpdateReceived(share);

        // A copy that is still waiting takes the new mode when it is agreed. Only one already agreed to is written here.
        if (share.Decision != ShareDecision.Accepted) return;
        try
        {
            _modules.Find(share.Module).SetSharedMode(share.ItemId, mode == ShareMode.ReadOnly);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The row keeps the sender's new mode even when this machine cannot write it to the copy.
            ErrorLog.Write("ShareIt mode", ex);
        }
    }

    // --- Changes to a shared copy ---------------------------------------------------

    /// <summary>
    /// Stores a change another machine made to a copy of one of this machine's items. Nothing is written to the item
    /// here: that copy keeps its own change while its owner decides. Throws ArgumentException for a change this Smoke
    /// will not keep.
    /// </summary>
    private void ReceiveProposal(PeerEnvelope envelope)
    {
        if (!ShareItStore.IsValidId(envelope.Id)) throw new ArgumentException("The change id is not one this Smoke uses.");
        if (_store.FindProposal(envelope.Id) is not null) throw new ArgumentException("That change was already received.");

        var module = _modules.FindOrNull(ReadString(envelope.Payload, "moduleId"))
            ?? throw new ArgumentException("This Smoke cannot share that kind of data.");
        var title = Clip(ReadString(envelope.Payload, "title"), MaxTitleLength);
        if (title.Length == 0) throw new ArgumentException("The change has no title.");
        var data = ReadString(envelope.Payload, "data");
        if (data.Length == 0) throw new ArgumentException("The change has no data.");

        var proposal = new ShareProposal
        {
            Id = envelope.Id,
            PeerId = envelope.From,
            PeerName = PeerIdentity.CleanName(envelope.FromName),
            Module = module.Id,
            ModuleTitle = module.Title,
            // The item on the machine that changed it, and the one on this machine it came from.
            ItemId = ReadString(envelope.Payload, "itemId"),
            SourceItemId = ReadString(envelope.Payload, "sourceItemId"),
            Title = title,
            Detail = Clip(ReadString(envelope.Payload, "detail"), MaxDetailLength),
            Data = data,
            SentUtc = envelope.SentUtc,
        };
        _store.AddProposal(proposal, sent: false);

        // The same reminder other features use: a toast that opens the ShareIt page, plus the inbox entry.
        try
        {
            var heading = $"{proposal.PeerName} changed something you shared";
            var body = $"{proposal.PeerName} changed {proposal.ModuleTitle.ToLowerInvariant()} \"{proposal.Title}\". Agree?";
            var messageId = ToastStore.Save(heading, body, "/shareit");
            NotificationLog.Add(heading, body);
            ToastService.Show(heading, body, messageId);
        }
        catch
        {
            // A failed toast must not fail the change.
        }
    }

    /// <summary>
    /// The owner answered a change this machine proposed. The answer carries the owner's own copy of the item, so the
    /// change stands when it was agreed and the copy goes back to that version when it was refused.
    /// </summary>
    private void AnswerProposal(PeerEnvelope envelope)
    {
        var proposal = _store.FindSentProposal(envelope.Id) ?? throw new KeyNotFoundException("That change is not one this Smoke sent.");
        if (proposal.State != ShareProposalState.Pending) return;

        var approved = string.Equals(ReadString(envelope.Payload, "outcome"), "approved", StringComparison.OrdinalIgnoreCase);
        var data = ReadString(envelope.Payload, "data");
        proposal.State = approved ? ShareProposalState.Approved : ShareProposalState.Rejected;
        proposal.DecidedUtc = DateTime.UtcNow;
        proposal.Error = approved ? null : Clip(ReadString(envelope.Payload, "reason"), MaxDetailLength);
        _store.UpdateProposal(proposal, sent: true);

        if (data.Length == 0) return;
        try
        {
            _modules.Find(proposal.Module).Restore(proposal.ItemId, data);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The row keeps the owner's answer even when this machine cannot write it.
            ErrorLog.Write("ShareIt change", ex);
        }
    }

    // --- What this machine sends ----------------------------------------------------

    /// <summary>
    /// Captures one item of this machine's data and offers it to a member. The offer is written down first, so an
    /// answer that comes back later still lands on a row that exists. Throws KeyNotFoundException when the member is
    /// not online, InvalidOperationException when the module or the item is not there or is too large to send.
    /// </summary>
    public async Task<OutgoingShare> SendAsync(string peerId, string moduleId, string itemId, ShareMode mode = ShareMode.Editable, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var peer = _registry.Find(peerId) ?? throw new KeyNotFoundException("That member is not online.");
        var module = _modules.Find(moduleId);
        var capture = module.Capture(itemId);

        var share = _store.AddOutgoing(new OutgoingShare
        {
            Id = Guid.NewGuid().ToString("N"),
            PeerId = peer.Id,
            PeerName = peer.Name,
            Module = module.Id,
            ModuleTitle = module.Title,
            ItemId = itemId,
            Title = Clip(capture.Title, MaxTitleLength),
            Detail = Clip(capture.Detail, MaxDetailLength),
            Mode = mode,
            Status = ShareStatus.Waiting,
        });

        var error = await PeerClient.SendAsync(peer, Offer(share, capture));
        if (error is not null)
        {
            share.Status = ShareStatus.Failed;
            share.Error = error;
            _store.UpdateOutgoing(share);
        }
        return share;
    }

    /// <summary>
    /// Changes what a share this machine sent may be done with, after it was sent. The row keeps the new mode and the
    /// other machine is told: a copy it already agreed to is flipped to match, and an offer still waiting there takes the
    /// new mode when it is agreed. Throws KeyNotFoundException when no share of that id was sent from here, and
    /// InvalidOperationException when the share is closed - declined or failed - and has no mode left to change.
    /// </summary>
    public async Task<OutgoingShare> SetModeAsync(string id, ShareMode mode, CancellationToken cancellationToken = default)
    {
        var share = _store.FindOutgoing(id) ?? throw new KeyNotFoundException("That share is not one this Smoke sent.");
        // Only an offer still open, or one already agreed to with a copy on the other PC, has a mode to change: a
        // declined or failed share has no copy there and nothing left to re-send.
        if (share.Status is not (ShareStatus.Waiting or ShareStatus.Accepted))
            throw new InvalidOperationException("That share is closed, so its mode cannot change.");
        share.Mode = mode;
        _store.UpdateOutgoing(share);

        await SendModeAsync(share, cancellationToken);
        return share;
    }

    /// <summary>
    /// Agrees to an offer: the data is added to this machine's own copy of the module, and the sender is told. A share
    /// that cannot be added is kept as refused, with the reason, so nothing half-written is left behind.
    /// </summary>
    public async Task<ReceivedShare> AcceptAsync(string id, CancellationToken cancellationToken = default)
    {
        var share = _store.FindReceived(id) ?? throw new KeyNotFoundException("That share was not received here.");
        if (share.Decision != ShareDecision.Pending) throw new InvalidOperationException("That share is already answered.");
        var module = _modules.Find(share.Module);

        try
        {
            share.ResultLabel = module.Apply(share);
            share.Decision = ShareDecision.Accepted;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            share.Decision = ShareDecision.Declined;
            share.Error = ex.Message;
        }
        share.DecidedUtc = DateTime.UtcNow;
        _store.UpdateReceived(share);
        _store.DropPending(share.Id);

        await SendAnswerAsync(share, AcceptKind, cancellationToken);
        return share;
    }

    /// <summary>Refuses an offer. Nothing is added to any module, and a file that came with it is thrown away.</summary>
    public async Task<ReceivedShare> DeclineAsync(string id, CancellationToken cancellationToken = default)
    {
        var share = _store.FindReceived(id) ?? throw new KeyNotFoundException("That share was not received here.");
        if (share.Decision != ShareDecision.Pending) throw new InvalidOperationException("That share is already answered.");

        share.Decision = ShareDecision.Declined;
        share.DecidedUtc = DateTime.UtcNow;
        _store.UpdateReceived(share);
        _store.DropPending(share.Id);

        await SendAnswerAsync(share, DeclineKind, cancellationToken);
        return share;
    }

    /// <summary>
    /// Starts an installer file this machine agreed to. Only a file ShareIt itself saved, under its own name, is ever
    /// started, and agreeing to an offer is never what starts it.
    /// </summary>
    public void Install(string id)
    {
        var share = _store.FindReceived(id) ?? throw new KeyNotFoundException("That share was not received here.");
        if (share.Decision != ShareDecision.Accepted || share.FileName is null)
            throw new InvalidOperationException("That share did not agree to a file.");
        var path = _store.InstallerPathFor(share);
        if (!File.Exists(path)) throw new InvalidOperationException("That file is no longer on this PC.");
        var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })
            ?? throw new InvalidOperationException("Windows would not start that file.");
        process.Dispose();
    }

    /// <summary>
    /// Sends a change this machine made to a copy of somebody else's item, for its owner to confirm. The copy keeps
    /// the change either way until the answer comes back. Throws KeyNotFoundException when the owner is not online,
    /// InvalidOperationException when the item is gone, is not a shared copy, or is too large to send.
    /// </summary>
    public async Task<ShareProposal> ProposeEditAsync(string peerId, string moduleId, string itemId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var peer = _registry.Find(peerId) ?? throw new KeyNotFoundException("That member is not online.");
        var module = _modules.Find(moduleId);
        var capture = module.Capture(itemId);
        var sourceItemId = module.SharedSourceId(itemId);
        // Without the item on the owner's machine there is nothing for it to write the change to.
        if (sourceItemId.Length == 0)
            throw new InvalidOperationException("That item did not come from another machine, so there is no owner to ask.");

        var proposal = new ShareProposal
        {
            Id = Guid.NewGuid().ToString("N"),
            PeerId = peer.Id,
            PeerName = peer.Name,
            Module = module.Id,
            ModuleTitle = module.Title,
            ItemId = itemId,
            SourceItemId = sourceItemId,
            Title = Clip(capture.Title, MaxTitleLength),
            Detail = Clip(capture.Detail, MaxDetailLength),
            Data = capture.Json ?? string.Empty,
        };
        _store.AddProposal(proposal, sent: true);

        var error = await PeerClient.SendAsync(peer, Proposal(proposal));
        if (error is not null)
        {
            proposal.Error = error;
            _store.UpdateProposal(proposal, sent: true);
        }
        return proposal;
    }

    /// <summary>
    /// Answers a change another machine proposed. Agreeing writes the change to this machine's own copy and sends it
    /// to every machine holding a copy; refusing sends this machine's copy back instead, so the change is undone there.
    /// </summary>
    public async Task<ShareProposal> DecideAsync(string id, bool approve, CancellationToken cancellationToken = default)
    {
        var proposal = _store.FindProposal(id) ?? throw new KeyNotFoundException("That change was not proposed here.");
        if (proposal.State != ShareProposalState.Pending) throw new InvalidOperationException("That change is already decided.");
        var module = _modules.Find(proposal.Module);

        try
        {
            if (proposal.SourceItemId.Length == 0)
                throw new InvalidOperationException("This machine does not know which of its items that change is about.");
            // Agreeing keeps the change on this machine too. Refusing leaves this machine's item as it stands: the
            // copy sent back is what undoes the change on the machine that made it.
            if (approve) module.Restore(proposal.SourceItemId, proposal.Data);
            proposal.State = approve ? ShareProposalState.Approved : ShareProposalState.Rejected;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            proposal.State = ShareProposalState.Rejected;
            proposal.Error = ex.Message;
        }
        proposal.DecidedUtc = DateTime.UtcNow;
        _store.UpdateProposal(proposal, sent: false);

        // Every machine this item went to gets this machine's version: the change when it was agreed, the item as it
        // stands when it was refused. A copy whose share row is gone from the history is not reachable and keeps what it has.
        foreach (var peerId in CopiesOf(proposal))
            await SendDecisionAsync(proposal, peerId, module, cancellationToken);
        return proposal;
    }

    /// <summary>The machines holding a copy of this item: the one that proposed the change, and every share row that was agreed.</summary>
    private IEnumerable<string> CopiesOf(ShareProposal proposal)
    {
        var peers = new List<string> { proposal.PeerId };
        foreach (var share in _store.Feed().Outgoing)
        {
            if (share.ItemId == proposal.SourceItemId && share.Status == ShareStatus.Accepted && !peers.Contains(share.PeerId))
                peers.Add(share.PeerId);
        }
        return peers;
    }

    /// <summary>Tells one machine what its owner decided, with this machine's copy of the item. Best effort: the answer is not kept or retried.</summary>
    private async Task SendDecisionAsync(ShareProposal proposal, string peerId, IShareModule module, CancellationToken cancellationToken)
    {
        try
        {
            var peer = _registry.Find(peerId);
            if (peer is null) return;
            var capture = module.Capture(proposal.SourceItemId);
            await PeerClient.SendAsync(peer, new PeerEnvelope(
                proposal.Id, DecideKind, _identity.Id, _identity.Name, DateTime.UtcNow,
                JsonSerializer.SerializeToElement(new
                {
                    proposalId = proposal.Id,
                    outcome = proposal.State == ShareProposalState.Approved ? "approved" : "refused",
                    reason = proposal.State == ShareProposalState.Approved ? null : Clip(proposal.Error ?? "Refused", MaxDetailLength),
                    data = capture.Json ?? string.Empty,
                }, PeerProtocol.JsonOptions)));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ErrorLog.Write("ShareIt change answer", ex);
        }
        cancellationToken.ThrowIfCancellationRequested();
    }

    private PeerEnvelope Proposal(ShareProposal proposal) => new(
        proposal.Id, ProposeKind, _identity.Id, _identity.Name, DateTime.UtcNow,
        JsonSerializer.SerializeToElement(new
        {
            moduleId = proposal.Module,
            moduleTitle = proposal.ModuleTitle,
            title = proposal.Title,
            detail = proposal.Detail,
            itemId = proposal.ItemId,
            sourceItemId = proposal.SourceItemId,
            data = proposal.Data,
        }, PeerProtocol.JsonOptions));

    private PeerEnvelope Offer(OutgoingShare share, ShareCapture capture) => new(
        share.Id, OfferKind, _identity.Id, _identity.Name, DateTime.UtcNow,
        JsonSerializer.SerializeToElement(new
        {
            moduleId = share.Module,
            moduleTitle = share.ModuleTitle,
            title = capture.Title,
            detail = capture.Detail,
            itemId = share.ItemId,
            mode = share.Mode.ToString().ToLowerInvariant(),
            data = capture.Json,
            fileName = capture.FileName,
            fileSize = capture.FileBytes?.LongLength ?? 0,
            fileData = capture.FileBytes is null ? null : Convert.ToBase64String(capture.FileBytes),
        }, PeerProtocol.JsonOptions));

    /// <summary>Tells the sender what this machine decided. Best effort: the answer is not kept or retried.</summary>
    private async Task SendAnswerAsync(ReceivedShare share, string kind, CancellationToken cancellationToken)
    {
        try
        {
            var peer = _registry.Find(share.PeerId);
            if (peer is null) return;
            await PeerClient.SendAsync(peer, new PeerEnvelope(
                share.Id, kind, _identity.Id, _identity.Name, DateTime.UtcNow,
                JsonSerializer.SerializeToElement(new
                {
                    shareId = share.Id,
                    title = share.Title,
                    reason = share.Decision == ShareDecision.Declined ? "Declined" : null,
                }, PeerProtocol.JsonOptions)));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ErrorLog.Write("ShareIt answer", ex);
        }
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>
    /// Tells the member this share went to what the copy may be done with now. A message that does not land is kept on
    /// the row the same way a send that never arrives is kept, so the page never reports a mode change that did not go out.
    /// </summary>
    private async Task SendModeAsync(OutgoingShare share, CancellationToken cancellationToken)
    {
        try
        {
            var peer = _registry.Find(share.PeerId);
            if (peer is null) return;
            // The envelope id is the share id, which is the id of the offer this machine sent: the other machine finds its
            // own row for that offer by it, even one that arrived before this kind existed.
            var error = await PeerClient.SendAsync(peer, new PeerEnvelope(
                share.Id, ModeKind, _identity.Id, _identity.Name, DateTime.UtcNow,
                JsonSerializer.SerializeToElement(new
                {
                    shareId = share.Id,
                    mode = share.Mode.ToString().ToLowerInvariant(),
                }, PeerProtocol.JsonOptions)));
            // A clean send clears an older failure the same way an answer does: the row keeps what the last message did.
            share.Error = error;
            _store.UpdateOutgoing(share);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ErrorLog.Write("ShareIt mode change", ex);
        }
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>A text field of an offer or an answer, empty when it is missing or not text.</summary>
    private static string ReadString(JsonElement payload, string property) =>
        payload.ValueKind == JsonValueKind.Object
        && payload.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()?.Trim() ?? string.Empty
            : string.Empty;

    /// <summary>Keeps a text field inside one length. Spaces around it are gone, so an all-space value is empty.</summary>
    private static string Clip(string value, int max)
    {
        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }
}
