using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Smoke.Web;

/// <summary>
/// Access rules for the Smoke API. Loopback requests are allowed after the Host and Origin checks.
/// LAN requests are read-only and limited to the sections shared in LanAccess.
/// </summary>
public class SmokeTokenAuthMiddleware
{
    private readonly RequestDelegate _next;

    public SmokeTokenAuthMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var remoteIp = context.Connection.RemoteIpAddress;
        var isLocal = remoteIp == null ||
                      IPAddress.IsLoopback(remoteIp) ||
                      remoteIp.Equals(IPAddress.IPv6Loopback);

        var path = context.Request.Path.Value ?? string.Empty;
        if (isLocal)
        {
            // The SPA is same-origin and sends no token, so loopback stays open. Block DNS-rebinding
            // (foreign Host) and cross-site requests from web pages (foreign Origin).
            if (!IsLocalHost(context.Request.Host.Host) || !IsAllowedOrigin(context.Request.Headers.Origin.ToString()))
            {
                context.Response.StatusCode = 403;
                return;
            }

            await _next(context);
            return;
        }

        // LAN visitors need no token. The section allowlist decides what they can reach, and they can only read.
        // The games hub is not in the allowlist and stays for the browser on this computer: it is reachable with a
        // GET (SignalR negotiates on one), so it is refused here rather than left to the allowlist below.
        if (path.Equals("/hub", StringComparison.OrdinalIgnoreCase) || path.StartsWith("/hub/", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = 403;
            return;
        }

        if (context.Request.Method is not ("GET" or "HEAD"))
        {
            context.Response.StatusCode = 403;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync("{\"error\":{\"code\":\"ERR_LAN_READ_ONLY\",\"message\":\"The network view is read-only.\"}}");
            return;
        }

        if (!LanAccess.IsAllowed(path))
        {
            context.Response.StatusCode = 403;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync("{\"error\":{\"code\":\"ERR_LAN_SECTION_OFF\",\"message\":\"This section is not shared on the network.\"}}");
            return;
        }

        await _next(context);
    }

    private static bool IsLocalHost(string host) =>
        host.Equals("127.0.0.1", StringComparison.Ordinal) ||
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
        host.Equals("[::1]", StringComparison.Ordinal);

    private static bool IsAllowedOrigin(string origin) =>
        string.IsNullOrEmpty(origin) ||
        (Uri.TryCreate(origin, UriKind.Absolute, out var uri) && IsLocalHost(uri.Host) && uri.Port == WebHost.Port);
}

public static class SmokeTokenAuthMiddlewareExtensions
{
    public static IApplicationBuilder UseSmokeTokenAuth(this IApplicationBuilder builder)
    {
        return builder.UseMiddleware<SmokeTokenAuthMiddleware>();
    }
}
