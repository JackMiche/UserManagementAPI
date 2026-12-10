using System.Diagnostics;

namespace UserManagementAPI.Middleware;

/// <summary>
/// Audits every request that reaches it: HTTP method, path, response status
/// code, and how long the request took.
///
/// <para>The log is written from <see cref="HttpResponse.OnCompleted"/> so it
/// records the <em>final</em> status code. That matters because logging runs
/// innermost: if an exception propagates past it, the outer error-handling
/// middleware may rewrite the status (to 500) after this middleware unwinds.
/// Reading the status only after the response completes keeps the audit line
/// accurate either way.</para>
///
/// <para>Unauthorized requests are short-circuited by the auth middleware before
/// they reach here, so those are logged by
/// <see cref="TokenAuthenticationMiddleware"/> as security events.</para>
/// </summary>
public sealed class RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var method = context.Request.Method;
        var path = context.Request.Path.Value;
        var startedAt = Stopwatch.GetTimestamp();

        context.Response.OnCompleted(() =>
        {
            var elapsedMs = Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
            logger.LogInformation(
                "HTTP {Method} {Path} responded {StatusCode} in {ElapsedMs:0.0} ms",
                method,
                path,
                context.Response.StatusCode,
                elapsedMs);
            return Task.CompletedTask;
        });

        await next(context);
    }
}
