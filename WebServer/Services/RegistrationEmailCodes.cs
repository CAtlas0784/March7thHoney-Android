using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using March7thHoney.Database.Account;
using March7thHoney.Util;
using March7thHoney.WebServer.Handler;
using March7thHoney.WebServer.Http;
using March7thHoney.WebServer.Objects;
using Microsoft.AspNetCore.Http;

namespace March7thHoney.WebServer.Services;

internal static class RegistrationEmailCodes
{
    private sealed record Challenge(string Id, byte[] Hash, DateTimeOffset Issued)
    {
        public int Attempts { get; set; }
    }

    private static readonly Dictionary<string, Challenge> Pending = new(StringComparer.OrdinalIgnoreCase);
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    private static readonly byte[] HashKey = RandomNumberGenerator.GetBytes(32);

    public static async Task<IResult> Send(HttpContext ctx, SendVerificationEmailReqJson? request)
    {
        var auth = ConfigManager.Config.ServerOption.Auth;
        if (!auth.EnableRegistration || !auth.RequireEmailCodeForRegistration)
            return WebResults.SdkError("Registration codes are not available.");
        string email;
        try { email = AccountHelper.NormalizeAndValidateEmail(request?.email); }
        catch { return WebResults.SdkError("Enter a valid email address."); }
        return await Issue(ctx, email, "register", AccountEmailSender.SendRegistrationCodeAsync);
    }

    internal static async Task<IResult> Issue(HttpContext ctx, string email, string scope, Func<string, string, Task<bool>> deliver)
    {
        var keyName = scope + "\0" + email.Trim();
        if (AuthRateLimiter.TryReject(ctx, AuthRateLimitAction.RegistrationEmail,
                LoginIdentityContextFactory.Build(ctx.Request), email, out var limited)) return limited;
        var now = DateTimeOffset.UtcNow;
        var code = RandomNumberGenerator.GetInt32(100_000_000).ToString("D8", CultureInfo.InvariantCulture);
        var challenge = new Challenge(Convert.ToHexString(RandomNumberGenerator.GetBytes(16)), Hash(code), now);
        lock (Pending)
        {
            foreach (var key in Pending.Where(kv => kv.Value.Issued + Lifetime <= now).Select(kv => kv.Key).ToArray())
                Pending.Remove(key);
            if (Pending.TryGetValue(keyName, out var previous) && now - previous.Issued < TimeSpan.FromMinutes(1))
                return WebResults.SdkError("Please wait a minute before requesting another code.");
            if (Pending.Count >= 1024) return WebResults.SdkError("Please try again later.");
            Pending[keyName] = challenge;
        }

        if (await deliver(email, code))
        {
            ctx.Response.Headers.CacheControl = "no-store";
            return Results.Json(new StatusResult(0, "OK", challenge.Id));
        }
        lock (Pending)
            if (Pending.GetValueOrDefault(keyName) == challenge) Pending.Remove(keyName);
        return WebResults.SdkError("Could not send the verification email. Please try again later.");
    }

    public static bool Consume(string email, string? id, string? code, string scope = "register")
    {
        if (id?.Length != 32 || code?.Length != 8) return false;
        lock (Pending)
        {
            var keyName = scope + "\0" + email.Trim();
            if (!Pending.TryGetValue(keyName, out var challenge) || challenge.Id != id ||
                challenge.Issued + Lifetime <= DateTimeOffset.UtcNow || challenge.Attempts >= 5) return false;
            challenge.Attempts++;
            if (!CryptographicOperations.FixedTimeEquals(challenge.Hash, Hash(code))) return false;
            Pending.Remove(keyName);
            return true;
        }
    }

    private static byte[] Hash(string code) => HMACSHA256.HashData(HashKey, Encoding.UTF8.GetBytes(code));
}
