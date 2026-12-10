namespace UserManagementAPI.Middleware;

/// <summary>
/// Standardizes error handling for the whole pipeline. Any unhandled exception
/// is logged and turned into a consistent JSON response instead of a crash:
/// <c>{ "error": "Internal server error." }</c> with a 500. Malformed requests
/// that surface as <see cref="BadHttpRequestException"/> become a 400.
/// </summary>
public sealed class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (BadHttpRequestException badRequest)
        {
            logger.LogWarning(
                badRequest,
                "Rejected malformed request {Method} {Path}",
                context.Request.Method,
                context.Request.Path);

            await WriteErrorAsync(context, badRequest.StatusCode, "Invalid request.");
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Unhandled exception on {Method} {Path}",
                context.Request.Method,
                context.Request.Path);

            await WriteErrorAsync(context, StatusCodes.Status500InternalServerError, "Internal server error.");
        }
    }

    private static async Task WriteErrorAsync(HttpContext context, int statusCode, string message)
    {
        // If the response already started streaming we cannot rewrite it safely.
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new { error = message });
    }
}
