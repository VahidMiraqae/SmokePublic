using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Smoke.Handover.Core;
using Smoke.Handover.Models;
using Smoke.Services;

namespace Smoke.Web.Controllers;

public class RunHandoverRequest
{
    public string Ticket { get; set; } = string.Empty;
    public bool ApplySql { get; set; } = true;
}

[ApiController]
public class HandoverController : ControllerBase
{
    private readonly HandoverManager _handover;

    public HandoverController(HandoverManager handover) => _handover = handover;

    [HttpGet("/api/handover/state")]
    public IActionResult GetState() => Ok(_handover.GetState());

    [HttpPut("/api/handover/settings")]
    public IActionResult SaveSettings([FromBody] HandoverSettings settings)
    {
        try
        {
            _handover.SaveSettings(settings);
            return Ok(_handover.GetState());
        }
        catch (Exception ex) { return Fail(ex); }
    }

    /// <summary>Resolves the ticket's trees, optionally applies apply.sql, then starts backend and frontend.</summary>
    [HttpPost("/api/handover/hosts")]
    public async Task<IActionResult> Run([FromBody] RunHandoverRequest request)
    {
        try
        {
            await _handover.RunTicketAsync(request.Ticket, request.ApplySql);
            return Ok(_handover.GetState());
        }
        catch (Exception ex) { return Fail(ex); }
    }

    /// <summary>Re-resolves to the latest handover and restarts both processes.</summary>
    [HttpPost("/api/handover/hosts/{ticket}/republish")]
    public async Task<IActionResult> Republish(string ticket)
    {
        try
        {
            await _handover.RepublishAsync(ticket);
            return Ok(_handover.GetState());
        }
        catch (Exception ex) { return Fail(ex); }
    }

    [HttpPost("/api/handover/hosts/{ticket}/stop")]
    public async Task<IActionResult> Stop(string ticket)
    {
        try
        {
            await _handover.StopAsync(ticket);
            return Ok(_handover.GetState());
        }
        catch (Exception ex) { return Fail(ex); }
    }

    [HttpPost("/api/handover/hosts/{ticket}/apply-sql")]
    public async Task<IActionResult> ApplySql(string ticket)
    {
        try
        {
            await _handover.ApplySqlAsync(ticket);
            return Ok(_handover.GetState());
        }
        catch (Exception ex) { return Fail(ex); }
    }

    /// <summary>Re-reads the ticket's manifest from origin (fetch, show, validate) without touching worktrees or processes.</summary>
    [HttpPost("/api/handover/hosts/{ticket}/refresh")]
    public async Task<IActionResult> Refresh(string ticket)
    {
        try { return Ok(await _handover.RefreshAsync(ticket)); }
        catch (Exception ex) { return Fail(ex); }
    }

    /// <summary>Runs the developer's configured Receive-Handover.ps1 for the ticket. Its questions surface as state.</summary>
    [HttpPost("/api/handover/hosts/{ticket}/receive")]
    public async Task<IActionResult> Receive(string ticket)
    {
        try
        {
            await _handover.RunReceiveAsync(ticket);
            return Ok(_handover.GetState());
        }
        catch (Exception ex) { return Fail(ex); }
    }

    public class ReceiveAnswerRequest
    {
        public string Answer { get; set; } = string.Empty;
    }

    /// <summary>Answers the script's pending "[y/N]" question with y or n; it is never answered on the developer's behalf.</summary>
    [HttpPost("/api/handover/hosts/{ticket}/receive/answer")]
    public IActionResult AnswerReceive(string ticket, [FromBody] ReceiveAnswerRequest request)
    {
        try
        {
            _handover.AnswerReceiveAsync(ticket, request?.Answer ?? string.Empty);
            return Ok(_handover.GetState());
        }
        catch (Exception ex) { return Fail(ex); }
    }

    /// <summary>Kills the ticket's running Receive-Handover.ps1. An abort, not an answer: the run fails.</summary>
    [HttpPost("/api/handover/hosts/{ticket}/receive/cancel")]
    public IActionResult CancelReceive(string ticket)
    {
        try
        {
            _handover.CancelReceive(ticket);
            return Ok(_handover.GetState());
        }
        catch (Exception ex) { return Fail(ex); }
    }

    /// <summary>Stops the host and removes it from the list. Worktrees and repos are never touched.</summary>
    [HttpDelete("/api/handover/hosts/{ticket}")]
    public async Task<IActionResult> Delete(string ticket)
    {
        try
        {
            await _handover.DeleteAsync(ticket);
            return Ok(_handover.GetState());
        }
        catch (Exception ex) { return Fail(ex); }
    }

    [HttpGet("/api/handover/hosts/{ticket}/log")]
    public IActionResult GetLog(string ticket, [FromQuery] string part = HandoverManager.BackendPart)
    {
        part = part == HandoverManager.FrontendPart || part == HandoverManager.ReceivePart ? part : HandoverManager.BackendPart;
        return Ok(new { log = _handover.GetLog(ticket, part) });
    }

    /// <summary>Read-only preview of what the handover branch and the local trees hold for a ticket.</summary>
    [HttpGet("/api/handover/preview")]
    public async Task<IActionResult> Preview([FromQuery] string ticket)
    {
        try { return Ok(await _handover.PreviewAsync(ticket)); }
        catch (Exception ex) { return Fail(ex); }
    }

    /// <summary>Server-sent stream of host stdout/stderr plus state-change notifications.</summary>
    [HttpGet("/api/handover/stream")]
    public async Task Stream(CancellationToken cancellationToken)
    {
        Response.Headers.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache";
        Response.Headers.Connection = "keep-alive";

        // Bounded so a stalled client cannot grow memory without limit: when full, the oldest message is dropped.
        var channel = System.Threading.Channels.Channel.CreateBounded<string>(new System.Threading.Channels.BoundedChannelOptions(1000)
        {
            FullMode = System.Threading.Channels.BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });

        void OnMessage(string json) => channel.Writer.TryWrite(json);

        _handover.MessageReceived += OnMessage;

        try
        {
            // Push an initial state hint so the client syncs immediately.
            await Response.WriteAsync($"data: {JsonSerializer.Serialize(new { type = "state" })}\n\n", cancellationToken);
            await Response.Body.FlushAsync(cancellationToken);

            while (await channel.Reader.WaitToReadAsync(cancellationToken))
            {
                while (channel.Reader.TryRead(out string? message))
                    await Response.WriteAsync($"data: {message}\n\n", cancellationToken);
                await Response.Body.FlushAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _handover.MessageReceived -= OnMessage;
        }
    }

    private IActionResult Fail(Exception ex) =>
        StatusCode(ex is InvalidOperationException ? 400 : 500, new { error = new { message = ExceptionFormat.Flatten(ex) } });
}