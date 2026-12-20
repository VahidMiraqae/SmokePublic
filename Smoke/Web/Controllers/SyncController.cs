using System.Net.Http;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Smoke.Data;
using Smoke.Sync;

namespace Smoke.Web.Controllers;

public sealed record SyncSectionsRequest(List<string>? Sections, List<string>? Confirmed);
public sealed record SyncConnectRequest(string? Target);
public sealed record SyncNameRequest(string? Name);
public sealed record SyncResolveRequest(string? Section, bool UseGitHub);
public sealed record SyncPassphraseRequest(string? Passphrase);

/// <summary>Keeps chosen data sections in a private GitHub repository, using the GitHub login already on this PC.</summary>
[ApiController]
public class SyncController : ControllerBase
{
    private readonly DataSync _sync;

    public SyncController(DataSync sync) => _sync = sync;

    [HttpGet("/api/sync")]
    public async Task<IActionResult> Status()
    {
        // The mode is only read under the sync gate; until it is known the page shows neither unlock nor encrypt.
        if (!SyncCrypto.Known)
        {
            try { await _sync.RefreshEncryptionAsync(); }
            catch (Exception) { /* offline or not connected: the page shows Unknown */ }
        }
        return Ok(State());
    }

    [HttpPost("/api/sync/forget-encryption")]
    public Task<IActionResult> ForgetEncryption() => Run(() => _sync.ForgetEncryptionAsync());

    [HttpPost("/api/sync/passphrase")]
    public Task<IActionResult> SetPassphrase([FromBody] SyncPassphraseRequest r) =>
        Run(() => _sync.SetPassphraseAsync(r.Passphrase ?? string.Empty));

    [HttpGet("/api/sync/accounts")]
    public async Task<IActionResult> Accounts()
    {
        try
        {
            return Ok(new { accounts = await DataSync.AccountsAsync() });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }

    [HttpPut("/api/sync/sections")]
    public Task<IActionResult> SaveSections([FromBody] SyncSectionsRequest r) =>
        Run(() => _sync.SetSectionsAsync(r.Sections ?? new List<string>(), r.Confirmed ?? new List<string>()));

    [HttpPost("/api/sync/connect")]
    public Task<IActionResult> Connect([FromBody] SyncConnectRequest r) =>
        Run(() => _sync.ConnectAsync(r.Target ?? string.Empty));

    [HttpPost("/api/sync/disconnect")]
    public Task<IActionResult> Disconnect() => Run(() => _sync.DisconnectAsync());

    [HttpPost("/api/sync/signin")]
    public Task<IActionResult> SignIn() => Run(DataSync.SignInAsync);

    [HttpPost("/api/sync/now")]
    public Task<IActionResult> SyncNow() => Run(() => _sync.SyncAsync());

    [HttpPost("/api/sync/resolve")]
    public Task<IActionResult> Resolve([FromBody] SyncResolveRequest r) =>
        Run(() => _sync.ResolveAsync(r.Section ?? string.Empty, r.UseGitHub));

    private async Task<IActionResult> Run(Func<Task> action)
    {
        try
        {
            await action();
            return Ok(State());
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = new { message = ex.Message } }); }
        catch (HttpRequestException ex) { return StatusCode(502, new { error = new { message = ex.Message } }); }
        catch (JsonException ex) { return StatusCode(502, new { error = new { message = "GitHub returned data Smoke cannot read: " + ex.Message } }); }
        catch (TaskCanceledException) { return StatusCode(502, new { error = new { message = "GitHub did not answer in time. Try again." } }); }
    }

    private object State()
    {
        var config = DataSync.LoadConfig();
        return new
        {
            gitInstalled = DataSync.GitInstalled(),
            connected = !string.IsNullOrEmpty(config.Owner),
            login = config.Owner,
            repo = DataWorkspaces.SyncRepo,
            // What is ticked, not what was chosen: before the user picks, everything worth syncing is on.
            sections = DataSync.EffectiveSections(config),
            config.LastSync,
            conflicts = _sync.Conflicts,
            lastError = _sync.LastError,
            encryption = SyncCrypto.Known ? SyncCrypto.Current.ToString() : "Unknown",
            recordMissing = SyncCrypto.RecordMissing,
            available = DataSync.AvailableSections()
                .Select(k => new { key = k, label = DataSync.Describe(k).Label, description = DataSync.Describe(k).Description, sensitive = DataSync.Sensitive(k) })
                .OrderBy(s => s.label, StringComparer.OrdinalIgnoreCase),
        };
    }
}
