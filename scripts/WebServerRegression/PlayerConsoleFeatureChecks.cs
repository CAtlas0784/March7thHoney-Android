using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using March7thHoney.Database;
using March7thHoney.Database.Account;
using March7thHoney.Database.Avatar;
using March7thHoney.Database.Inventory;
using March7thHoney.Database.Lineup;
using March7thHoney.Database.Mail;
using March7thHoney.Database.Player;
using March7thHoney.Database.Scene;
using March7thHoney.Util;

internal static class PlayerConsoleFeatureChecks
{
    public static async Task Run(string address, int onlineUid, string onlineToken, Action<string, bool> check)
    {
        const int uid = 10009;
        const string initialPassword = "console-feature-pass-1";
        const string rotatedPassword = "console-feature-pass-2";

        var account = AccountHelper.CreateAccount("consolefeature", "consolefeature@example.invalid", initialPassword, uid, null);
        var db = DatabaseHelper.Instance!;

        var playerData = db.GetInstanceOrCreateNew<PlayerData>(uid);
        playerData.Name = "Trailblazer";
        playerData.Signature = "Initial bio";
        playerData.Level = 65;
        playerData.WorldLevel = 6;
        playerData.Hcoin = 12800;
        playerData.PlaneId = 99999;
        playerData.FloorId = 99999001;
        playerData.EntryId = 9999901;
        playerData.Pos = new Position(50000, 50000, 50000);

        var raidData = db.GetInstanceOrCreateNew<RaidData>(uid);
        raidData.CurRaidId = 40401;
        raidData.CurRaidWorldLevel = 6;

        var avatarData = db.GetInstanceOrCreateNew<AvatarData>(uid);
        var march = new FormalAvatarInfo(1001, 1001, false) { Level = 20, Promotion = 1 };
        march.GetCurPathInfo().Rank = 1;
        avatarData.FormalAvatars.Add(march);

        var lineupData = db.GetInstanceOrCreateNew<LineupData>(uid);
        lineupData.Lineups[0] = new LineupInfo { BaseAvatars = [new LineupAvatarInfo { BaseAvatarId = 1001 }] };

        var inventory = db.GetInstanceOrCreateNew<InventoryData>(uid);
        inventory.RelicItems.Add(new ItemData { UniqueId = 101, ItemId = 61011, Level = 0, Locked = false, EquipAvatar = 0 });
        inventory.RelicItems.Add(new ItemData { UniqueId = 102, ItemId = 61012, Level = 15, Locked = true, EquipAvatar = 0 });
        inventory.RelicItems.Add(new ItemData { UniqueId = 103, ItemId = 61013, Level = 12, Locked = false, EquipAvatar = 1001 });
        inventory.EquipmentItems.Add(new ItemData { UniqueId = 201, ItemId = 21001, Level = 1, Rank = 1, Locked = false, EquipAvatar = 0 });
        inventory.EquipmentItems.Add(new ItemData { UniqueId = 202, ItemId = 23001, Level = 80, Rank = 5, Locked = true, EquipAvatar = 0 });

        var mailData = db.GetInstanceOrCreateNew<MailData>(uid);
        mailData.MailList.Add(new MailInfo
        {
            MailID = 1,
            Title = "Supply Parcel",
            SenderName = "Pom-Pom",
            SendTime = Extensions.GetUnixSec(),
            ExpireTime = Extensions.GetUnixSec() + 86400
        });

        using var http = new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(60) };

        async Task<JsonElement> Post(string path, object body, string? token = null)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
            if (token != null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var res = await http.SendAsync(req);
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            return doc.RootElement.Clone();
        }

        try
        {
            check("player gamedata requires authentication",
                (await Post("/player/gamedata", new { })).GetProperty("retcode").GetInt32() != 0);
            check("player profile requires authentication",
                (await Post("/player/profile", new { })).GetProperty("retcode").GetInt32() != 0);

            var login1 = await Post("/player/login", new { identifier = account.Username, password = initialPassword });
            var login2 = await Post("/player/login", new { identifier = account.Username, password = initialPassword });
            var token1 = login1.GetProperty("data").GetProperty("token").GetString()!;
            var token2 = login2.GetProperty("data").GetProperty("token").GetString()!;

            check("Currency War status and catalog require a player session",
                (await Post("/player/gridfight/status", new { })).GetProperty("retcode").GetInt32() != 0 &&
                (await Post("/player/gridfight/catalog", new { })).GetProperty("retcode").GetInt32() != 0);
            var selfRun = (await Post("/player/gridfight/status", new { uid = onlineUid }, token1)).GetProperty("data");
            check("Currency War reads only the authenticated player's run",
                selfRun.GetProperty("uid").GetInt32() == uid && !selfRun.GetProperty("online").GetBoolean());
            check("Currency War exposes the season catalog to the signed-in player",
                (await Post("/player/gridfight/catalog", new { }, token1)).GetProperty("data")
                    .GetProperty("roles").ValueKind == JsonValueKind.Array);

            var gameData = await Post("/player/gamedata", new { }, token1);
            check("player gamedata provides relic affix metadata even without Resource.bin",
                gameData.GetProperty("retcode").GetInt32() == 0 &&
                gameData.GetProperty("data").GetProperty("main_groups").EnumerateObject().Count() >= 6 &&
                gameData.GetProperty("data").GetProperty("sub_groups").EnumerateObject().Any());

            var profile = await Post("/player/profile", new { }, token1);
            var profData = profile.GetProperty("data");
            check("player profile reads offline save, currencies, owned avatars, gear counts, and mail",
                profile.GetProperty("retcode").GetInt32() == 0 &&
                !profData.GetProperty("online").GetBoolean() &&
                profData.GetProperty("nickname").GetString() == "Trailblazer" &&
                profData.GetProperty("hcoin").GetInt32() == 12800 &&
                profData.GetProperty("avatars").GetArrayLength() == 1 &&
                profData.GetProperty("relic_count").GetInt32() == 3 &&
                profData.GetProperty("mails").EnumerateArray().Any(m => m.GetProperty("title").GetString() == "Supply Parcel"));

            var unownedUpgrade = await Post("/player/upgrade-avatar", new { avatar_id = "1205", mode = "max" }, token1);
            var ownedUpgrade = await Post("/player/upgrade-avatar", new { avatar_id = "1001", mode = "max" }, token1);
            check("offline avatar upgrade levels owned avatars and refuses unowned IDs",
                unownedUpgrade.GetProperty("retcode").GetInt32() != 0 &&
                ownedUpgrade.GetProperty("retcode").GetInt32() == 0 &&
                march.Level == 80 &&
                march.GetCurPathInfo().Rank == 6);

            var unstuck = await Post("/player/unstuck", new { }, token1);
            check("offline unstuck moves stuck save coordinates to Herta Space Station and clears active raid",
                unstuck.GetProperty("retcode").GetInt32() == 0 &&
                playerData.PlaneId == 20001 &&
                playerData.FloorId == 20001001 &&
                playerData.EntryId == 2000101 &&
                raidData.CurRaidId == 0 &&
                avatarData.FormalAvatars.Count == 1);

            var cleanedRelics = await Post("/player/clean-inventory", new { kind = "relic" }, token1);
            var cleanedEquip = await Post("/player/clean-inventory", new { kind = "equipment" }, token1);
            check("inventory cleanup deletes only unlocked unequipped gear and preserves locked or equipped items",
                cleanedRelics.GetProperty("retcode").GetInt32() == 0 &&
                cleanedEquip.GetProperty("retcode").GetInt32() == 0 &&
                inventory.RelicItems.Select(r => r.UniqueId).Order().SequenceEqual([102, 103]) &&
                inventory.EquipmentItems.Select(e => e.UniqueId).Single() == 202);

            var invalidProfile = await Post("/player/update-profile", new { nickname = "", signature = "x" }, token1);
            var validProfile = await Post("/player/update-profile",
                new { nickname = "Stelle", signature = "Updated from player console" }, token1);
            check("profile update validates input and persists new nickname and signature",
                invalidProfile.GetProperty("retcode").GetInt32() != 0 &&
                validProfile.GetProperty("retcode").GetInt32() == 0 &&
                playerData.Name == "Stelle" &&
                playerData.Signature == "Updated from player console");

            // Batch command restriction must block /giveall on an online player via /player/exec while allowing /help.
            var onlineAccount = AccountData.GetAccountByUid(onlineUid)!;
            var riskRow = AccountRiskHelper.TryGetRow(onlineUid)!;
            riskRow.BatchRestricted = true;
            DatabaseHelper.SaveDatabaseType(riskRow);
            var restrictedBatch = await Post("/player/exec", new { command = "/giveall" }, onlineToken);
            var allowedHelp = await Post("/player/exec", new { command = "/help" }, onlineToken);
            AccountRiskHelper.LiftRestrictions(onlineAccount, false);
            check("batch-restricted account cannot run /giveall in player console but can still run /help",
                restrictedBatch.GetProperty("output").GetString()!.Contains("Batch command restricted") &&
                allowedHelp.GetProperty("output").GetString()!.Contains("/help"));

            var revoked = await Post("/player/revoke-sessions", new { }, token1);
            var siblingAfterRevoke = await Post("/player/profile", new { }, token2);
            var callerAfterRevoke = await Post("/player/profile", new { }, token1);
            check("revoke-sessions invalidates sibling console tokens while keeping current session active",
                revoked.GetProperty("retcode").GetInt32() == 0 &&
                siblingAfterRevoke.GetProperty("retcode").GetInt32() != 0 &&
                callerAfterRevoke.GetProperty("retcode").GetInt32() == 0);

            var wrongPw = await Post("/player/password",
                new { current_password = "wrong-current-password", new_password = rotatedPassword }, token1);
            var changedPw = await Post("/player/password",
                new { current_password = initialPassword, new_password = rotatedPassword }, token1);
            var newToken = changedPw.GetProperty("data").GetProperty("token").GetString()!;
            var oldTokenAfterPw = await Post("/player/profile", new { }, token1);
            var newTokenAfterPw = await Post("/player/profile", new { }, newToken);
            check("self-service password change verifies current password and rotates active console sessions",
                wrongPw.GetProperty("retcode").GetInt32() != 0 &&
                changedPw.GetProperty("retcode").GetInt32() == 0 &&
                oldTokenAfterPw.GetProperty("retcode").GetInt32() != 0 &&
                newTokenAfterPw.GetProperty("retcode").GetInt32() == 0 &&
                account.VerifyPassword(rotatedPassword));
        }
        finally
        {
            AccountRiskHelper.LiftRestrictions(account, false);
            AccountRiskHelper.ClearAuditLog();
        }
    }
}
