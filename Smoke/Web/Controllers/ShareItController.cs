using System.IO;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using Smoke.Peers;
using Smoke.ShareIt;

namespace Smoke.Web.Controllers;

/// <summary>
/// ShareIt: sending one item of this machine's data to another member on the LAN, and answering the offers this
/// machine was sent. The offer list, the modules that can be shared into and their items are all read-only here;
/// accept, decline, install, forget and the mode of a share that was sent are the only writes, and accept is what adds
/// data to this PC.
/// This page talks to this machine only: the offer itself travels over the peer channel.
/// </summary>
[ApiController]
[Route("api/shareit")]
public sealed class ShareItController : ControllerBase
{
    private readonly ShareItFeature _shareit;
    private readonly ShareModuleRegistry _modules;
    private readonly ShareItStore _store;
    private readonly PeerRegistry _peers;

    public ShareItController(ShareItFeature shareit, ShareModuleRegistry modules, ShareItStore store, PeerRegistry peers)
    {
        _shareit = shareit;
        _modules = modules;
        _store = store;
        _peers = peers;
    }

    [HttpGet("state")]
    public IActionResult State()
    {
        var feed = _store.Feed();
        return Ok(new
        {
            modules = _modules.All().Select(m => new { id = m.Id, title = m.Title, takesPath = m.TakesPath }),
            members = _peers.Live().OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                .Select(p => new { id = p.Id, name = p.Name, address = p.Address, port = p.Port, lastSeenUtc = p.LastSeenUtc }),
            outgoing = feed.Outgoing.Select(SentRow),
            incoming = feed.Incoming.Select(OfferRow),
            proposals = feed.Proposals.Select(ProposalRow),
            sentProposals = feed.SentProposals.Select(ProposalRow),
        });
    }

    /// <summary>The items one module can share right now. The installer module has none: it takes a path.</summary>
    [HttpGet("items")]
    public IActionResult Items([FromQuery] string? module)
    {
        try
        {
            return Ok(new { items = _modules.Find(module ?? string.Empty).Items() });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(Error(ex.Message));
        }
    }

    /// <summary>Offers one item to a member. The other machine decides what happens next.</summary>
    [HttpPost("send")]
    public async Task<IActionResult> Send([FromBody] SendShareRequest? request, CancellationToken cancellationToken)
    {
        if (request is null) return BadRequest(Error("No share was given."));
        try
        {
            // The sender chooses what the other machine may do with the copy; anything else reads as editable.
            var mode = Mode(request.Mode);
            var share = await _shareit.SendAsync(request.PeerId, request.ModuleId, request.ItemId, mode, cancellationToken);
            return Ok(new
            {
                sent = share.Status != ShareStatus.Failed,
                id = share.Id,
                peerName = share.PeerName,
                moduleTitle = share.ModuleTitle,
                title = share.Title,
                mode = Name(share.Mode),
                status = Name(share.Status),
                error = share.Error,
            });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(Error(ex.Message));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(Error(ex.Message));
        }
    }

    /// <summary>
    /// Changes what the other machine may do with a copy this machine offered. The row keeps the new mode, a copy the
    /// other machine has already agreed to is changed there, and one still waiting takes it when it is agreed.
    /// </summary>
    [HttpPost("{id}/mode")]
    public async Task<IActionResult> SetMode(string id, [FromBody] SetShareModeRequest? request, CancellationToken cancellationToken)
    {
        if (request is null) return BadRequest(Error("No mode was given."));
        try
        {
            var share = _store.FindOutgoing(id) ?? throw new KeyNotFoundException("That share is not one this Smoke sent.");
            // A file has no read-only state - agreeing to a share only keeps the file - so there is nothing to toggle.
            if (string.Equals(share.Module, "installers", StringComparison.OrdinalIgnoreCase))
                return BadRequest(Error("A shared file cannot be made read-only or editable."));

            // An explicit toggle has no default: a mode that is not one of the two words is refused, not read as editable.
            ShareMode mode;
            if (string.Equals(request.Mode, "readonly", StringComparison.OrdinalIgnoreCase)) mode = ShareMode.ReadOnly;
            else if (string.Equals(request.Mode, "editable", StringComparison.OrdinalIgnoreCase)) mode = ShareMode.Editable;
            else return BadRequest(Error("The mode must be 'readonly' or 'editable'."));

            share = await _shareit.SetModeAsync(share.Id, mode, cancellationToken);
            return Ok(SentRow(share));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(Error(ex.Message));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(Error(ex.Message));
        }
    }

    /// <summary>Agrees to an offer: the data is added to this machine now.</summary>
    [HttpPost("{id}/accept")]
    public async Task<IActionResult> Accept(string id, CancellationToken cancellationToken)
    {
        try
        {
            var share = await _shareit.AcceptAsync(id, cancellationToken);
            return Ok(new { id = share.Id, title = share.Title, added = share.ResultLabel, decision = Name(share.Decision), error = share.Error });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(Error(ex.Message));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(Error(ex.Message));
        }
    }

    /// <summary>Declines an offer. Nothing is added to this machine.</summary>
    [HttpPost("{id}/decline")]
    public async Task<IActionResult> Decline(string id, CancellationToken cancellationToken)
    {
        try
        {
            var share = await _shareit.DeclineAsync(id, cancellationToken);
            return Ok(new { id = share.Id, title = share.Title, decision = Name(share.Decision) });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(Error(ex.Message));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(Error(ex.Message));
        }
    }

    /// <summary>Runs an installer file this machine agreed to.</summary>
    [HttpPost("{id}/install")]
    public IActionResult Install(string id)
    {
        try
        {
            _shareit.Install(id);
            return Ok(new { started = true });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(Error(ex.Message));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(Error(ex.Message));
        }
    }

    /// <summary>Drops one row from the history. A file that was agreed to is taken out with it.</summary>
    [HttpPost("{id}/forget")]
    public IActionResult Forget(string id)
    {
        try
        {
            _store.Forget(id);
            return Ok(new { forgotten = id });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(Error(ex.Message));
        }
    }

    /// <summary>Answers a change another machine made to a copy of one of this machine's items.</summary>
    [HttpPost("proposals/{id}/decide")]
    public async Task<IActionResult> Decide(string id, [FromBody] DecideProposalRequest? request, CancellationToken cancellationToken)
    {
        if (request is null) return BadRequest(Error("No answer was given."));
        try
        {
            var proposal = await _shareit.DecideAsync(id, request.Approve, cancellationToken);
            return Ok(new { id = proposal.Id, title = proposal.Title, state = Name(proposal.State), error = proposal.Error });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(Error(ex.Message));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(Error(ex.Message));
        }
    }

    private static object Error(string message) => new { error = new { message } };

    /// <summary>"readonly" is the only other mode, so anything else - including nothing at all - reads as editable.</summary>
    private static ShareMode Mode(string? value) =>
        string.Equals(value, "readonly", StringComparison.OrdinalIgnoreCase) ? ShareMode.ReadOnly : ShareMode.Editable;

    /// <summary>
    /// One change proposed for an item. State is a word, so the page never depends on the enum order.
    /// </summary>
    private static object ProposalRow(ShareProposal proposal) => new
    {
        id = proposal.Id,
        peerName = proposal.PeerName,
        module = proposal.Module,
        moduleTitle = proposal.ModuleTitle,
        title = proposal.Title,
        detail = proposal.Detail,
        sourceItemId = proposal.SourceItemId,
        sentUtc = proposal.SentUtc,
        decidedUtc = proposal.DecidedUtc,
        state = Name(proposal.State),
        error = proposal.Error,
    };

    /// <summary>One share this machine sent. Status is a word, so the page never depends on the enum order.</summary>
    private object SentRow(OutgoingShare share) => new
    {
        id = share.Id,
        peerName = share.PeerName,
        module = share.Module,
        moduleTitle = share.ModuleTitle,
        title = share.Title,
        detail = share.Detail,
        mode = Name(share.Mode),
        sentUtc = share.SentUtc,
        answeredUtc = share.AnsweredUtc,
        status = Name(share.Status),
        error = share.Error,
    };

    /// <summary>One offer this machine was sent. canInstall is the file being on this PC, so the button is not offered for a deleted one.</summary>
    private object OfferRow(ReceivedShare share)
    {
        var file = share.FileName is not null && share.Decision == ShareDecision.Accepted;
        return new
        {
            id = share.Id,
            peerName = share.PeerName,
            module = share.Module,
            moduleTitle = share.ModuleTitle,
            title = share.Title,
            detail = share.Detail,
            fileName = share.FileName,
            fileSize = share.FileSize,
            mode = Name(share.Mode),
            receivedUtc = share.ReceivedUtc,
            decidedUtc = share.DecidedUtc,
            decision = Name(share.Decision),
            added = share.ResultLabel,
            error = share.Error,
            canInstall = file && System.IO.File.Exists(_store.InstallerPathFor(share)),
        };
    }

    private static string Name<T>(T value) where T : struct, Enum => value.ToString().ToLowerInvariant();
}

/// <summary>The owner's answer to a proposed change. Anything that is not true reads as a refusal.</summary>
public sealed class DecideProposalRequest
{
    public bool Approve { get; set; }
}

/// <summary>What a share this machine sent may be done with, from now on.</summary>
public sealed class SetShareModeRequest
{
    /// <summary>"readonly" or "editable": what the other machine may do with the copy. Editable when left out.</summary>
    public string? Mode { get; set; }
}

public sealed class SendShareRequest
{
    public string PeerId { get; set; } = string.Empty;
    public string ModuleId { get; set; } = string.Empty;

    /// <summary>The row to share. For a module that takes a path, this is the file path.</summary>
    public string ItemId { get; set; } = string.Empty;

    /// <summary>"readonly" or "editable": what the other machine may do with the copy. Editable when left out.</summary>
    public string? Mode { get; set; }
}
