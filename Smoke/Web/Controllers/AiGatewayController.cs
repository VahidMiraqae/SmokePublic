using Smoke.AiGateway.Core;
using Smoke.AiGateway.Models;
using Smoke.AiGateway.Services;
using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

/// <summary>
/// The AI gateway section: a dashboard of the model gateway on the AI server (which slot is
/// decoding, for whom, what waits in front of it, and who is sending traffic). The dashboard reads;
/// its Admission edits are the only writes, and they change only who and how many are admitted.
///
/// The gateway port is bound to the server's localhost, so every number here comes from one
/// snapshot script run over SSH. Nothing in this section sends a model request, so opening the
/// page never takes a slot. A failed read keeps the last view and reports the error.
/// </summary>
[ApiController]
public class AiGatewayController : ControllerBase
{
    private readonly GatewayManager _gateway;

    public AiGatewayController(GatewayManager gateway) => _gateway = gateway;

    /// <summary>Reads the gateway now and returns the whole dashboard. A read already running returns the last one.</summary>
    [HttpGet("/api/ai-gateway")]
    public async Task<IActionResult> Get()
    {
        var (view, error) = await _gateway.RefreshAsync();
        return Ok(new { view, error, settings = _gateway.Settings, signIn = SnapshotReader.ResolveSignIn(_gateway.Settings) });
    }

    /// <summary>What the page already has, without touching the server.</summary>
    [HttpGet("/api/ai-gateway/state")]
    public IActionResult State()
    {
        var (view, error) = _gateway.Current;
        return Ok(new { view, error, settings = _gateway.Settings, signIn = SnapshotReader.ResolveSignIn(_gateway.Settings) });
    }

    [HttpGet("/api/ai-gateway/settings")]
    public IActionResult Settings() => Ok(new { settings = _gateway.Settings, signIn = SnapshotReader.ResolveSignIn(_gateway.Settings) });

    /// <summary>
    /// Saves what the page sent. Unlike the other fields, an empty <c>vaultEntry</c> is a decision
    /// ("sign in with my .ssh keys"), and a request that leaves the field out arrives as its default -
    /// so an old client PUTting settings brings the Vault entry back rather than keeping it cleared.
    /// </summary>
    [HttpPut("/api/ai-gateway/settings")]
    public IActionResult SaveSettings([FromBody] GatewaySettings input)
    {
        try
        {
            _gateway.SaveSettings(input);
            return Ok(new { settings = _gateway.Settings, signIn = SnapshotReader.ResolveSignIn(_gateway.Settings) });
        }
        catch (Exception ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }

    /// <summary>
    /// Signs in as a reader account from now on. The password is kept in Smoke's Vault, so a PC with no
    /// SSH key needs one account and one password; that account is allowed to run the snapshot script and
    /// the admission command, and nothing else. Answers with one real read, so the page knows at once
    /// whether it worked.
    /// </summary>
    [HttpPost("/api/ai-gateway/connect")]
    public async Task<IActionResult> Connect([FromBody] GatewayConnectRequest request)
    {
        try
        {
            var (ok, error, signIn) = await _gateway.ConnectAsync(
                request.Entry ?? GatewaySettings.DefaultVaultEntry, request.User ?? string.Empty, request.Password);
            return Ok(new { ok, error, signIn, settings = _gateway.Settings, view = _gateway.Current.View });
        }
        catch (Exception ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }
    /// <summary>
    /// Adds or removes one IP in the gateway's operator list: the clients haproxy lets through
    /// without the shared cap. One press changes one IP; the server verifies the change with
    /// haproxy itself before it reloads. A refused change comes back as a 400 with the server's
    /// own reason.
    /// </summary>
    [HttpPost("/api/ai-gateway/operators")]
    public async Task<IActionResult> Operators([FromBody] GatewayOperatorsRequest request)
    {
        var (error, operators) = await _gateway.UpdateOperatorsAsync(request.Action ?? "", request.Ip ?? "");
        if (error != null) return BadRequest(new { error = new { message = error } });
        return Ok(new { operators, view = _gateway.Current.View });
    }

    /// <summary>
    /// Changes how many shared clients may hold an engine connection at once (haproxy's maxconn for
    /// the shared backend). One press sets one number; the server verifies it with haproxy before it
    /// reloads. A refused change comes back as a 400 with the server's own reason.
    /// </summary>
    [HttpPost("/api/ai-gateway/shared-max")]
    public async Task<IActionResult> SharedMax([FromBody] GatewaySharedMaxRequest request)
    {
        var (error, sharedMax) = await _gateway.SetSharedMaxAsync(request.Value);
        if (error != null) return BadRequest(new { error = new { message = error } });
        return Ok(new { sharedMax, view = _gateway.Current.View });
    }
}

/// <summary>The account to read the gateway with. An empty Entry means: use the SSH keys, no password.</summary>
public sealed record GatewayConnectRequest(string? Entry, string? User, string? Password);

/// <summary>One operator list change: add or rm, and the IP it is about.</summary>
public sealed record GatewayOperatorsRequest(string? Action, string? Ip);

/// <summary>One shared-cap change: the number of shared clients to allow at once.</summary>
public sealed record GatewaySharedMaxRequest(int Value);
