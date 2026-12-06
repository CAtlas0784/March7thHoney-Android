using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using March7thHoney.Database;
using March7thHoney.Database.Account;
using March7thHoney.Database.Player;
using March7thHoney.Util;

internal static class LegacyBindingRegression
{
    public static async Task Run(HttpClient client, string secret, string password, Action<string, bool> check)
    {
        var auth = ConfigManager.Config.ServerOption.Auth;
        var oldStart = auth.LegacyEmailBindingStartsAt;
        var owner = Guid.NewGuid().ToString();
        const string mailbox = "legacy-bound@example.test";
        var account = AccountHelper.CreateAccount("claim-old", "claim-old@autocreate.local", password, 0, null);
        var oldUid = account.Uid;
        var hash = account.PasswordHash;
        DatabaseHelper.SaveInstance(new PlayerData { Uid = oldUid, Name = "Legacy save sentinel" });
        var now = Extensions.GetUnixSec();
        account.CreatedAt = now - 60 * 86400;
        var token = account.GenerateDispatchToken();
        async Task<HttpStatusCode> Claim(string claimant, string address, string proof, bool authorized = true)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, $"/external/web-account/v1/accounts/{oldUid}/bind");
            if (authorized) req.Headers.Add("X-March7thHoney-Web-Secret", secret);
            req.Content = JsonContent.Create(new { owner = claimant, email = address, password = proof });
            using var response = await client.SendAsync(req);
            return response.StatusCode;
        }
        async Task<bool> Game(string path, object body)
        {
            using var reply = await client.PostAsJsonAsync(path, body);
            using var json = JsonDocument.Parse(await reply.Content.ReadAsStringAsync());
            return json.RootElement.GetProperty("retcode").GetInt32() == 0;
        }
        try
        {
            auth.LegacyEmailBindingStartsAt = now;
            var end = LegacyEmailBinding.Deadline;
            check("full 14-day window and exact inclusive lockout boundary", end == now + 14 * 86400 &&
                !LegacyEmailBinding.IsOverdue(account, end - 1) && LegacyEmailBinding.IsOverdue(account, end));
            check("legacy password still works during grace", await Game("/hkrpg_global/mdk/shield/api/login",
                new { account = account.Username, password, is_crypto = false }));
            token = account.GenerateDispatchToken();
            auth.LegacyEmailBindingStartsAt = now - 14 * 86400;
            check("legacy cached dispatch token is refused after cutoff", !await Game("/hkrpg_global/mdk/shield/api/verify",
                new { uid = oldUid.ToString(), token }));
            check("post-cutoff password login is denied without a punitive ban", !await Game("/hkrpg_global/mdk/shield/api/login",
                new { account = account.Username, password, is_crypto = false }) && !account.IsBanned);
            check("binding needs private API, game password and a real mailbox",
                await Claim(owner, mailbox, password, false) == HttpStatusCode.Unauthorized &&
                await Claim(owner, mailbox, "wrong") == HttpStatusCode.Forbidden &&
                await Claim(owner, "nobody@web-account.invalid", password) == HttpStatusCode.Forbidden && !account.IsEmailVerified);
            check("late binding is idempotent, even after a lost website commit",
                await Claim(owner, mailbox, password) == HttpStatusCode.OK &&
                await Claim(owner, mailbox, password) == HttpStatusCode.OK && account.WebsiteBindingOwner == owner);
            check("another user or different mailbox cannot take over an existing binding",
                await Claim(Guid.NewGuid().ToString(), mailbox, password) == HttpStatusCode.Forbidden &&
                await Claim(owner, "elsewhere@example.test", password) == HttpStatusCode.Forbidden);
            check("original game login, password, UID and save survive late recovery",
                await Game("/hkrpg_global/mdk/shield/api/login", new { account = mailbox, password, is_crypto = false }) &&
                account.PasswordHash == hash && AccountData.GetAccountByEmail(mailbox)?.Uid == oldUid &&
                DatabaseHelper.Instance!.GetInstance<PlayerData>(oldUid)?.Name == "Legacy save sentinel");
            account.Ban("fixture", 0);
            check("binding never lifts a real ban", await Claim(owner, mailbox, password) == HttpStatusCode.Forbidden && account.IsBanned);
        }
        finally
        {
            account.ClearBan();
            auth.LegacyEmailBindingStartsAt = oldStart;
        }
    }
}
