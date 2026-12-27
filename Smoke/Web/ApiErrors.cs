using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Smoke.Data;
using Smoke.Services;

namespace Smoke.Web;

/// <summary>
/// The one error contract of the API: every failure under /api answers <c>{ "error": { "code", "message" } }</c>, which
/// is the only shape the client reads. Controllers still return their own errors; this covers what they do not - an
/// exception nobody caught, a request that does not bind, an empty NotFound() and a route that does not exist.
/// </summary>
public static class ApiErrors
{
    public sealed record Detail(string Code, string Message);
    public sealed record Body(Detail Error);

    public static Body Make(string code, string message) => new(new Detail(code, message));

    /// <summary>
    /// The status and code an uncaught exception stands for. Only the storage exceptions have a meaning of their own;
    /// anything else is a failure of the request (500), because the type alone does not say the caller was at fault.
    /// </summary>
    public static (int Status, string Code) Classify(Exception ex) => ex switch
    {
        KvConflictException => (StatusCodes.Status412PreconditionFailed, "ERR_CONFLICT"),
        KvUnavailableException => (StatusCodes.Status423Locked, "ERR_STORE_UNAVAILABLE"),
        BadHttpRequestException bad => (bad.StatusCode, "ERR_BAD_REQUEST"),
        _ => (StatusCodes.Status500InternalServerError, "ERR_INTERNAL"),
    };

    /// <summary>Makes MVC's own answers (failed binding, an empty NotFound()) use the contract.</summary>
    public static IMvcBuilder AddApiErrors(this IMvcBuilder mvc)
    {
        mvc.ConfigureApiBehaviorOptions(options =>
            options.InvalidModelStateResponseFactory = context =>
            {
                var problems = context.ModelState
                    .SelectMany(entry => entry.Value!.Errors.Select(e => e.ErrorMessage))
                    .Where(m => !string.IsNullOrWhiteSpace(m));
                var message = string.Join(" ", problems);
                return new BadRequestObjectResult(Make("ERR_VALIDATION", message.Length > 0 ? message : "The request is not valid."));
            });
        mvc.Services.AddSingleton<IClientErrorFactory, ClientErrors>();
        return mvc;
    }

    /// <summary>Turns an exception no controller handled into the contract, and records it. Must run before the endpoints.</summary>
    public static IApplicationBuilder UseApiErrors(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The browser left; there is nobody to answer and nothing went wrong.
        }
        catch (Exception ex) when (!context.Response.HasStarted && context.Request.Path.StartsWithSegments("/api"))
        {
            var (status, code) = Classify(ex);
            if (status >= 500) ErrorLog.Write($"{context.Request.Method} {context.Request.Path}", ex);
            context.Response.Clear();
            context.Response.StatusCode = status;
            await context.Response.WriteAsJsonAsync(Make(code, ExceptionFormat.Flatten(ex)));
        }
    });

    /// <summary>
    /// Answers 404 for an API route that does not exist. Without it the SPA fallback serves index.html with status 200,
    /// and the client reports a JSON parse error instead of the real problem.
    /// </summary>
    public static void MapUnknownApi(this WebApplication app) =>
        app.MapFallback("/api/{**rest}", (HttpContext context) => Results.Json(
            Make("ERR_NOT_FOUND", $"Smoke has no {context.Request.Method} {context.Request.Path}."),
            statusCode: StatusCodes.Status404NotFound));

    private sealed class ClientErrors : IClientErrorFactory
    {
        public IActionResult GetClientError(ActionContext context, IClientErrorActionResult result)
        {
            var status = result.StatusCode ?? StatusCodes.Status500InternalServerError;
            var (code, message) = status switch
            {
                404 => ("ERR_NOT_FOUND", "Not found. It may have been deleted or moved."),
                401 => ("ERR_UNAUTHORIZED", "Sign in first."),
                403 => ("ERR_FORBIDDEN", "This is not allowed."),
                409 => ("ERR_CONFLICT", "This conflicts with the current state. Reload and try again."),
                415 => ("ERR_BAD_REQUEST", "The request body must be JSON."),
                _ => ("ERR_REQUEST", $"The request failed (status {status})."),
            };
            return new ObjectResult(Make(code, message)) { StatusCode = status };
        }
    }
}
