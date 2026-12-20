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

    private PeerEnvelope Offer(OutgoingShare share, ShareCapture capture) => new(
        share.Id, OfferKind, _identity.Id, _identity.Name, DateTime.UtcNow,
        JsonSerializer.SerializeToElement(new
        {
            moduleId = share.Module,
            moduleTitle = share.ModuleTitle,
            title = capture.Title,
            detail = capture.Detail,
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
