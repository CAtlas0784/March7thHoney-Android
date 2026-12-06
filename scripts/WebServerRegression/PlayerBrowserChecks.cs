using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using March7thHoney.Database.Account;
using March7thHoney.Util;

internal static class PlayerBrowserChecks
{
    public static async Task Run(Uri origin, int uid, string password, Action<string, bool> check)
    {
        using var browser = new HttpClient(new HttpClientHandler { UseCookies = false }) { BaseAddress = origin };
        var account = AccountData.GetAccountByUid(uid) ?? throw new InvalidOperationException("Missing browser fixture");
        const string device = "browser-fixture-device";
        var site = origin.GetLeftPart(UriPartial.Authority);
        async Task<HttpResponseMessage> Post(string path, object body, string? cookie = null, string? from = null)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
            req.Headers.Add("Origin", from ?? site);
            req.Headers.Add("X-M7-Console", "browser");
            req.Headers.Add("x-rpc-device_id", device);
            if (cookie != null) req.Headers.Add("Cookie", cookie);
            return await browser.SendAsync(req);
        }

        var credentials = new { identifier = account.Email, password, remember = true };
        using var wrong = await Post("/player/login", new { identifier = account.Email, password = "wrong" });
        check("failed sign-in does not record this device or issue a cookie", wrong.StatusCode == HttpStatusCode.Unauthorized &&
            !account.KnownDeviceIds.Contains(device) && !wrong.Headers.Contains("Set-Cookie"));
        using var foreign = await Post("/player/login", credentials, from: "https://unrelated.invalid");
        check("browser sign-in is same-origin only", foreign.StatusCode == HttpStatusCode.Forbidden && !foreign.Headers.Contains("Set-Cookie"));
        using var signedIn = await Post("/player/login", credentials);
        var header = signedIn.Headers.GetValues("Set-Cookie").Single();
        var cookie = header.Split(';')[0];
        using var json = JsonDocument.Parse(await signedIn.Content.ReadAsStringAsync());
        check("browser records the device and issues a scoped HttpOnly cookie instead of a JS token",
            signedIn.IsSuccessStatusCode && header.Contains("httponly", StringComparison.OrdinalIgnoreCase) &&
            header.Contains("samesite=strict", StringComparison.OrdinalIgnoreCase) && header.Contains("path=/player") &&
            header.Contains("expires=", StringComparison.OrdinalIgnoreCase) && account.KnownDeviceIds.Contains(device) &&
            json.RootElement.GetProperty("data").GetProperty("uid").GetInt32() == uid &&
            !json.RootElement.GetProperty("data").TryGetProperty("token", out _));
        using var restored = await Post("/player/session", new { }, cookie);
        using var otherOrigin = await Post("/player/session", new { }, cookie, "https://unrelated.invalid");
        check("device session restores only on the issuing origin",
            restored.IsSuccessStatusCode && otherOrigin.StatusCode == HttpStatusCode.Unauthorized);
        using var logout = await Post("/player/logout", new { }, cookie);
        using var afterLogout = await Post("/player/session", new { }, cookie);
        check("sign-out revokes the server session", logout.IsSuccessStatusCode && afterLogout.StatusCode == HttpStatusCode.Unauthorized);
        var auth = ConfigManager.Config.ServerOption.Auth;
        var previous = auth.RequireVerifiedEmailForLogin;
        var verified = account.IsEmailVerified;
        try
        {
            auth.RequireVerifiedEmailForLogin = true;
            account.IsEmailVerified = false;
            using var pending = await Post("/player/login", credentials);
            check("required email verification also gates browser login",
                pending.StatusCode == HttpStatusCode.Forbidden && !pending.Headers.Contains("Set-Cookie"));
        }
        finally
        {
            account.IsEmailVerified = verified;
            auth.RequireVerifiedEmailForLogin = previous;
        }
    }
}
