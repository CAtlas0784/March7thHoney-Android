using March7thHoney.Util;
using Microsoft.AspNetCore.Http;

namespace March7thHoney.WebServer.Http;

internal static class PlayerBrowserSession
{
    private const string Cookie = "m7-player-session";

    public static bool Requested(HttpRequest request) =>
        request.Headers["X-M7-Console"] == "browser";

    // SDK routes allow cross-origin callers. Browser cookies must never authenticate one of those requests.
    public static bool Allowed(HttpRequest request)
    {
        var origin = $"{request.Scheme}://{request.Host}";
        return Requested(request) && request.HasJsonContentType() &&
               string.Equals(request.Headers.Origin, origin, StringComparison.OrdinalIgnoreCase) &&
               (request.IsHttps || ConfigManager.Config.ServerOption.LocalhostMode ||
                (Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.IsLoopback));
    }

    public static string? Read(HttpRequest request) => Allowed(request) ? request.Cookies[Cookie] : null;

    public static void Set(HttpContext ctx, string token, DateTimeOffset? expires) =>
        ctx.Response.Cookies.Append(Cookie, token, Options(ctx, expires));

    public static void Clear(HttpContext ctx) => ctx.Response.Cookies.Delete(Cookie, Options(ctx, null));

    private static CookieOptions Options(HttpContext ctx, DateTimeOffset? expires) => new()
    {
        Path = "/player", HttpOnly = true, Secure = ctx.Request.IsHttps, SameSite = SameSiteMode.Strict,
        Expires = expires
    };
}
