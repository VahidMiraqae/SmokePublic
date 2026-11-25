using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Win32;

namespace AShort.Web;

/// <summary>
/// Bearer-token auth for the AShort API. Token is generated on first run and
/// stored in the registry under the current user. Loopback requests are
/// allowed through, matching the Automation Manager's behaviour.
/// </summary>
public class AshortTokenAuthMiddleware
{
    private const string RegistryPath = @"Software\AShort";
    private const string ValueName = "ApiToken";

    private readonly RequestDelegate _next;
    private readonly string _token;

    public AshortTokenAuthMiddleware(RequestDelegate next)
    {
        _next = next;
        _token = GetOrCreateToken();
    }

    public static string CurrentToken => GetOrCreateToken();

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

    private static string GetOrCreateToken()
    {
        using var key = Registry.CurrentUser.CreateSubKey(RegistryPath);
        var existing = key?.GetValue(ValueName) as string;
        if (!string.IsNullOrEmpty(existing))
            return existing;

        var token = Guid.NewGuid().ToString("N");
        key?.SetValue(ValueName, token);
        return token;
    }
}

public static class AshortTokenAuthMiddlewareExtensions
{
    public static IApplicationBuilder UseAshortTokenAuth(this IApplicationBuilder builder)
    {
        return builder.UseMiddleware<AshortTokenAuthMiddleware>();
    }
}
