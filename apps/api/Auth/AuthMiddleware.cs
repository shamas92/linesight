using System.Text.Json;

namespace ProcessLens.Api.Auth;

/// <summary>
/// Role authorization for /api/* when Auth:Enabled is true.
/// Viewer: GET. Operator: acknowledgement + measurement ingestion.
/// Admin: simulations. /health*, /metrics, /swagger* and login are public.
/// </summary>
public sealed class AuthMiddleware(
    RequestDelegate next, AuthOptions options, JwtTokenService tokens)
{
    public const string UserItemKey = "ProcessLensUser";

    public async Task InvokeAsync(HttpContext context)
    {
        if (!options.Enabled || IsPublic(context.Request))
        {
            await next(context);
            return;
        }

        var user = tokens.Validate(BearerToken(context.Request));
        if (user is null)
        {
            await WriteProblemAsync(context, StatusCodes.Status401Unauthorized,
                "Authentication required",
                "A valid Bearer token is required. Log in via POST /api/auth/login.");
            return;
        }

        context.Items[UserItemKey] = user;
        var required = RequiredRole(context.Request);
        if (user.Role < required)
        {
            await WriteProblemAsync(context, StatusCodes.Status403Forbidden,
                "Insufficient role",
                $"This operation requires the {required} role or higher; " +
                $"you are signed in as {user.Role}.");
            return;
        }

        await next(context);
    }

    public static AuthenticatedUser? CurrentUser(HttpContext context) =>
        context.Items.TryGetValue(UserItemKey, out var value)
            ? value as AuthenticatedUser
            : null;

    private static bool IsPublic(HttpRequest request)
    {
        var path = request.Path.Value ?? string.Empty;
        return HttpMethods.IsOptions(request.Method) ||
               path.StartsWith("/health", StringComparison.OrdinalIgnoreCase) ||
               path.Equals("/metrics", StringComparison.OrdinalIgnoreCase) ||
               path.StartsWith("/swagger", StringComparison.OrdinalIgnoreCase) ||
               path.Equals("/api/auth/login", StringComparison.OrdinalIgnoreCase) ||
               !path.StartsWith("/api", StringComparison.OrdinalIgnoreCase);
    }

    private static ProcessLensRole RequiredRole(HttpRequest request)
    {
        var path = request.Path.Value ?? string.Empty;
        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
        {
            return ProcessLensRole.Viewer;
        }
        if (path.Equals("/api/simulations/run", StringComparison.OrdinalIgnoreCase))
        {
            return ProcessLensRole.Admin;
        }
        // Acknowledgement, measurement ingestion and any other /api write.
        return ProcessLensRole.Operator;
    }

    private static string? BearerToken(HttpRequest request)
    {
        var header = request.Headers.Authorization.FirstOrDefault();
        return header is not null &&
               header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? header["Bearer ".Length..].Trim()
            : null;
    }

    private static async Task WriteProblemAsync(
        HttpContext context, int status, string title, string detail)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/problem+json";
        if (status == StatusCodes.Status401Unauthorized)
        {
            context.Response.Headers.WWWAuthenticate = "Bearer";
        }
        var payload = JsonSerializer.Serialize(new
        {
            type = $"https://httpstatuses.io/{status}",
            title,
            status,
            detail,
            instance = context.Request.Path.Value
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        await context.Response.WriteAsync(payload);
    }
}
