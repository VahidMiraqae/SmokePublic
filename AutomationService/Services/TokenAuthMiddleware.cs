using System.Net;
using Microsoft.Win32;

namespace AutomationService.Services;

public class TokenAuthMiddleware
{
    private readonly RequestDelegate _next;
    private readonly string _token;

    public TokenAuthMiddleware(RequestDelegate next)
    {
        _next = next;
        _token = GetOrCreateToken();
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // Skip auth for local requests, Swagger, and service status
        var remoteIp = context.Connection.RemoteIpAddress;
        var isLocal = remoteIp == null ||
                      IPAddress.IsLoopback(remoteIp) ||
                      remoteIp.Equals(IPAddress.IPv6Loopback);

        var path = context.Request.Path.Value ?? "";
        if (isLocal || path.StartsWith("/swagger") || path == "/api/v1/service/status")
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
        const string keyPath = @"Software\AutomationService";
        const string valueName = "ApiToken";

        using var key = Registry.CurrentUser.CreateSubKey(keyPath);
        var existing = key?.GetValue(valueName) as string;
        if (!string.IsNullOrEmpty(existing))
            return existing;

        var token = Guid.NewGuid().ToString("N");
        key?.SetValue(valueName, token);
        return token;
    }
}

public static class TokenAuthMiddlewareExtensions
{
    public static IApplicationBuilder UseTokenAuth(this IApplicationBuilder builder)
    {
        return builder.UseMiddleware<TokenAuthMiddleware>();
    }
}
