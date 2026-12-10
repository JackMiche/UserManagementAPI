using System.Security.Cryptography;
using System.Text;

namespace UserManagementAPI.Middleware;

/// <summary>
/// Minimal token-based authentication. Requests to <c>/api/...</c> must carry
/// <c>Authorization: Bearer &lt;token&gt;</c> matching the configured token;
/// anything else gets a 401 with a JSON body. The token is compared in constant
/// time so timing cannot leak its value. Non-API paths (docs, root) pass through.
///
/// <para>The token is read from configuration (<c>ApiAuth:Token</c>). In a real
/// deployment source it from user-secrets or an environment variable, never a
/// checked-in file.</para>
/// </summary>
public sealed class TokenAuthenticationMiddleware(
    RequestDelegate next,
    ILogger<TokenAuthenticationMiddleware> logger,
    IConfiguration configuration)
{
    private const string BearerPrefix = "Bearer ";

    public async Task InvokeAsync(HttpContext context)
    {
        // Only the API surface is protected; let documentation and other paths through.
        if (!context.Request.Path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        var expected = configuration["ApiAuth:Token"];
        if (string.IsNullOrEmpty(expected))
        {
            // Fail closed: a missing token config must never mean "everyone is allowed".
            logger.LogError("ApiAuth:Token is not configured; rejecting {Method} {Path}.",
                context.Request.Method, context.Request.Path);
            await RejectAsync(context, "Server authentication is not configured.");
            return;
        }

        var header = context.Request.Headers.Authorization.ToString();
        var providedToken = header.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase)
            ? header[BearerPrefix.Length..].Trim()
            : string.Empty;

        if (providedToken.Length == 0 || !TokensMatch(providedToken, expected))
        {
            logger.LogWarning("Unauthorized attempt blocked: {Method} {Path}.",
                context.Request.Method, context.Request.Path);
            await RejectAsync(context, "Unauthorized.");
            return;
        }

        await next(context);
    }

    // Constant-time comparison over fixed-size digests, so neither content nor
    // length of the provided token can be inferred from response timing.
    private static bool TokensMatch(string provided, string expected)
    {
        var providedHash = SHA256.HashData(Encoding.UTF8.GetBytes(provided));
        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(expected));
        return CryptographicOperations.FixedTimeEquals(providedHash, expectedHash);
    }

    private static async Task RejectAsync(HttpContext context, string message)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.Headers.WWWAuthenticate = BearerPrefix.Trim();
        await context.Response.WriteAsJsonAsync(new { error = message });
    }
}
