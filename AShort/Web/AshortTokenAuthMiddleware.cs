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
        if (isLocal || path.StartsWith("/swagger"))
        {
            await _next(context);
            return;
        }

        var authHeader = context.Request.Headers.Authorization.ToString();
        if (string.IsNullOrEmpty(authHeader) || !authHeader.Equals($"Bearer {_token}", StringComparison.Ordinal))
        {
            context.Response.StatusCode = 401;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync("{\"error\":{\"code\":\"ERR_UNAUTHORIZED\",\"message\":\"Invalid or missing bearer token.\"}}");
            return;
        }

        await _next(context);
    }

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
