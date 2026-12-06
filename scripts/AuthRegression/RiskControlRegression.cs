using System.Net.Http.Json;
using System.Text.Json;
using March7thHoney.Database;
using March7thHoney.Database.Account;
using March7thHoney.Util;

internal static class RiskControlRegression
{
    public static async Task Run(HttpClient client, HttpClient admin, string password, Action<string, bool> check)
    {
        var auth = ConfigManager.Config.ServerOption.Auth;
        var risk = auth.RiskControl;
        var savedEnabled = risk.Enabled;
        var savedRestrict = risk.AutoRestrictBatchCommands;
        var savedRestrictScore = risk.RestrictBatchScore;
        var savedAutoBan = risk.AutoBanEnabled;
        var savedAutoBanScore = risk.AutoBanScore;
        var savedAutoBanDuration = risk.AutoBanDuration;
        var savedBlockDevice = risk.AutoBlockDeviceOnCritical;
        var savedSharedThreshold = risk.DeviceSharedThreshold;
        var savedBurstWindow = risk.IpBurstWindowMinutes;
        var savedBurstThreshold = risk.IpBurstThreshold;
        var savedLimitPerIdentity = auth.AntiAbuse.LimitRegistrationPerIdentity;

        var createdUids = new List<int>();
        const string FarmDevice = "reseller-emu-farm-01";
        const string FarmIp = "203.0.113.50";
        var farmDeviceKey = AccountBanHelper.CreateDeviceIdentityKey(FarmDevice)!;

        async Task<JsonElement> AdminSend(string path, object? body = null, HttpMethod? method = null)
        {
            using var req = new HttpRequestMessage(method ?? (body == null ? HttpMethod.Get : HttpMethod.Post), path);
            if (body != null) req.Content = JsonContent.Create(body);
            using var res = await admin.SendAsync(req);
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            return doc.RootElement.Clone();
        }

        try
        {
            auth.AntiAbuse.LimitRegistrationPerIdentity = false;
            risk.Enabled = true;
            risk.AutoRestrictBatchCommands = true;
            risk.RestrictBatchScore = 65;
            risk.AutoBanEnabled = true;
            risk.AutoBanScore = 85;
            risk.AutoBanDuration = "7d";
            risk.AutoBlockDeviceOnCritical = false;
            risk.DeviceSharedThreshold = 3;
            risk.IpBurstWindowMinutes = 60;
            risk.IpBurstThreshold = 3;

            var now = Extensions.GetUnixSec();
            var farmAccounts = new List<AccountData>();
            for (var i = 1; i <= 4; i++)
            {
                var name = $"reseller{i:000}";
                var acct = AccountHelper.CreateAccount(
                    name,
                    $"{name}@gmail.com",
                    password,
                    0,
                    null,
                    identityKeys: AccountBanHelper.BuildIdentityKeys([FarmDevice], FarmIp));
                acct.RegistrationIp = FarmIp;
                acct.LastIp = FarmIp;
                acct.CreatedAt = now;
                acct.KnownDeviceIds = [FarmDevice];
                acct.KnownIpAddresses = [FarmIp];
                DatabaseHelper.SaveDatabaseType(acct);

                createdUids.Add(acct.Uid);
                farmAccounts.Add(acct);
                AccountRiskHelper.RecordRegistration(acct, "ResellerScript/1.0");
            }

            var target = farmAccounts[3];
            risk.RestrictBatchScore = 20;
            risk.AutoBanScore = 40;
            check("shared network, shared device and similar names alone leave normal players unrestricted",
                farmAccounts.All(a => !AccountRiskHelper.EvaluateAndEnforce(a, "review").BatchRestricted && !a.IsBanned));
            var firstAllowed = AccountRiskHelper.TryAuthorizeAndRecordCommand(target.Uid, "giveall", [], out _);
            check("one player using a permitted batch command can continue playing on a shared device",
                firstAllowed && !AccountRiskHelper.EvaluateAccount(target).BatchRestricted && !target.IsBanned);
            risk.RestrictBatchScore = 65;
            risk.AutoBanScore = 85;
            AccountRiskHelper.TryAuthorizeAndRecordCommand(farmAccounts[1].Uid, "giveall", [], out _);
            check("the bulk request that exposes repeated preparation is refused before the command can grant items",
                !AccountRiskHelper.TryAuthorizeAndRecordCommand(farmAccounts[2].Uid, "giveall", [], out var reason) &&
                !string.IsNullOrEmpty(reason));
            var repeated = AccountRiskHelper.EvaluateAndEnforce(target, "review");
            check("repeated preparation on one device limits bulk commands while ordinary play stays available",
                repeated.BatchRestricted && !target.IsBanned &&
                AccountRiskHelper.TryAuthorizeAndRecordCommand(target.Uid, "help", [], out _));

            foreach (var member in farmAccounts.Skip(1))
            {
                member.KnownDeviceIds = [$"independent-device-{member.Uid}"];
                member.KnownIdentityKeys = "";
            }
            check("shared registration IP and early commands on separate devices give only a preparation lead",
                AccountRiskHelper.EvaluateAccount(target).EvidenceStage == "preparation");
            var firstBatchRow = AccountRiskHelper.TryGetRow(target.Uid)!;
            var firstBatchTime = firstBatchRow.FirstBatchCommandAt;
            firstBatchRow.FirstBatchCommandAt = 0;
            check("legacy counters without a timestamp cannot establish early preparation",
                AccountRiskHelper.EvaluateAccount(target).EvidenceStage == "context");
            firstBatchRow.FirstBatchCommandAt = firstBatchTime;
            foreach (var member in farmAccounts.Skip(1))
            {
                member.KnownDeviceIds = [FarmDevice];
                member.KnownIdentityKeys = farmDeviceKey;
            }

            target.KnownDeviceIds.Add("different-device");
            target.KnownIpAddresses.Add("10.0.0.12");
            var row = AccountRiskHelper.TryGetRow(target.Uid)!;
            target.CreatedAt = now - 600;
            row.FirstBatchCommandAt = now - 300;
            row.LastPasswordChangeAt = now;
            row.PasswordChanges = 1;
            check("moving between private networks cannot qualify as a handover",
                AccountRiskHelper.EvaluateAndEnforce(target, "review").EvidenceStage == "repeated" && !target.IsBanned);
            target.KnownIpAddresses.Add("1.1.1.1");
            target.KnownIpAddresses.Add("9.9.9.9");
            var transfer = AccountRiskHelper.EvaluateAndEnforce(target, "review");
            check("opted-in ban requires corroborated preparation and subsequent handover indicators",
                transfer.Level == "critical" && target.IsBanned);
            check("a non-producing member of the same cluster can still play",
                !AccountRiskHelper.EvaluateAndEnforce(farmAccounts[0], "review").BatchRestricted &&
                !farmAccounts[0].IsBanned);

            // Add 2 more disposable-email accounts on the same emulator to form a 6-account device farm.
            for (var i = 5; i <= 6; i++)
            {
                var name = $"reseller{i:000}";
                var acct = AccountHelper.CreateAccount(
                    name,
                    $"{name}@tempmail.com",
                    password,
                    0,
                    null,
                    identityKeys: AccountBanHelper.BuildIdentityKeys([FarmDevice], FarmIp));
                acct.RegistrationIp = FarmIp;
                acct.LastIp = FarmIp;
                acct.CreatedAt = now;
                acct.KnownDeviceIds = [FarmDevice];
                acct.KnownIpAddresses = [FarmIp];
                DatabaseHelper.SaveDatabaseType(acct);

                createdUids.Add(acct.Uid);
                farmAccounts.Add(acct);
                AccountRiskHelper.RecordRegistration(acct, "ResellerScript/1.0");
            }

            var farmEval = AccountRiskHelper.EvaluateAccount(farmAccounts[5]);
            var targetEvalWithFarm = AccountRiskHelper.EvaluateAccount(target);
            var factorCodes = farmEval.Factors.Select(f => f.Code)
                .Concat(targetEvalWithFarm.Factors.Select(f => f.Code))
                .ToHashSet(StringComparer.Ordinal);
            check("risk evaluation explains device farm, IP burst, sequential naming, disposable mail, and early batch use",
                factorCodes.Contains("device_farm") &&
                factorCodes.Contains("reg_ip_burst_high") &&
                factorCodes.Contains("sequential_name_batch") &&
                factorCodes.Contains("disposable_email") &&
                factorCodes.Contains("early_batch"));

            // A restricted producer can still use ordinary commands.
            AccountRiskHelper.EvaluateAndEnforce(farmAccounts[2], "review");
            check("batch command guard blocks /giveall while permitting non-batch commands like /help",
                !AccountRiskHelper.TryAuthorizeAndRecordCommand(farmAccounts[2].Uid, "giveall", [], out var denyMsg) &&
                !string.IsNullOrEmpty(denyMsg) &&
                AccountRiskHelper.TryAuthorizeAndRecordCommand(farmAccounts[2].Uid, "help", [], out _));

            using (var loginRes = await client.PostAsJsonAsync("/hkrpg_global/mdk/shield/api/login",
                       new { account = target.Username, password, device_id = FarmDevice, is_crypto = false }))
            using (var loginDoc = JsonDocument.Parse(await loginRes.Content.ReadAsStringAsync()))
            {
                check("auto-banned reseller account is rejected at login",
                    loginDoc.RootElement.GetProperty("retcode").GetInt32() == -203);
            }

            var dashboard = await AdminSend("/admin/api/risk");
            var dashData = dashboard.GetProperty("data");
            var clusters = dashData.GetProperty("clusters").EnumerateArray().ToList();
            check("admin risk dashboard exposes scored accounts, cluster groupings, and automated audit records",
                dashboard.GetProperty("retcode").GetInt32() == 0 &&
                dashData.GetProperty("stats").GetProperty("critical_count").GetInt32() >= 1 &&
                clusters.Any(c => c.GetProperty("kind").GetString() == "device" &&
                                  c.GetProperty("identity_key").GetString() == farmDeviceKey &&
                                  c.GetProperty("account_count").GetInt32() >= 6) &&
                clusters.Any(c => c.GetProperty("kind").GetString() == "reg_ip" &&
                                  c.GetProperty("raw_value").GetString() == FarmIp) &&
                dashData.GetProperty("audits").GetArrayLength() > 0);

            await AdminSend($"/admin/api/risk/accounts/{farmAccounts[0].Uid}/state", new { manual_state = 2 });
            var groupHome = (await AdminSend("/admin/api/risk/groups")).GetProperty("data");
            var groupRows = groupHome.GetProperty("groups").EnumerateArray().ToList();
            var preparationGroup = groupRows.Single(g => g.GetProperty("key").GetString() == farmDeviceKey);
            check("review home groups detected producers and keeps a manual review separate from shared context",
                !groupHome.TryGetProperty("nodes", out _) && !preparationGroup.TryGetProperty("uids", out _) &&
                preparationGroup.GetProperty("member_count").GetInt32() == 3 &&
                preparationGroup.GetProperty("category").GetString() == "handover" &&
                groupRows.Any(g => g.GetProperty("key").GetString() == $"uid:{farmAccounts[0].Uid}" &&
                    g.GetProperty("category").GetString() == "watch"));
            var groupUri = "/admin/api/risk/groups/detail?key=" + Uri.EscapeDataString(farmDeviceKey);
            var scoped = (await AdminSend(groupUri)).GetProperty("data");
            var detected = farmAccounts.Skip(1).Take(3).Select(a => a.Uid).ToHashSet();
            check("group drill-down returns only its detected members and their evidence edges",
                scoped.GetProperty("nodes").EnumerateArray().Select(n => n.GetProperty("uid").GetInt32()).ToHashSet().SetEquals(detected) &&
                scoped.GetProperty("sources").EnumerateArray().Any(s => s.GetProperty("kind").GetString() == "device") &&
                scoped.GetProperty("sources").EnumerateArray().SelectMany(s => s.GetProperty("uids").EnumerateArray())
                    .All(u => detected.Contains(u.GetInt32())));
            var missingGroup = await AdminSend("/admin/api/risk/groups/detail?key=uid:0");
            check("an expired or unknown review group never falls back to another group's graph",
                missingGroup.GetProperty("retcode").GetInt32() != 0);

            var graph = (await AdminSend("/admin/api/risk/graph")).GetProperty("data");
            check("risk graph publishes observed memberships and review stages without a duplicate account directory",
                !graph.TryGetProperty("accounts", out _) &&
                graph.GetProperty("nodes").EnumerateArray().Any(n =>
                    n.GetProperty("uid").GetInt32() == target.Uid && n.GetProperty("evidence_stage").GetString() == "handover") &&
                graph.GetProperty("clusters").EnumerateArray().Any(c => c.GetProperty("identity_key").GetString() == farmDeviceKey &&
                    c.GetProperty("uids").GetArrayLength() == farmAccounts.Count));
            var detail = await AdminSend($"/admin/api/risk/accounts/{target.Uid}");
            var detailData = detail.GetProperty("data");
            check("admin risk account detail lists peer accounts and device identity keys",
                detail.GetProperty("retcode").GetInt32() == 0 &&
                detailData.GetProperty("account").GetProperty("uid").GetInt32() == target.Uid &&
                detailData.GetProperty("related_accounts").GetArrayLength() >= 5 &&
                detailData.GetProperty("account").GetProperty("preparation_device").GetString() == FarmDevice &&
                detailData.GetProperty("device_keys").EnumerateArray().Any(k => k.GetString() == farmDeviceKey));

            // Whitelisting lifts active restrictions/bans and exempts the account from subsequent auto-enforcement.
            var whitelistRes = await AdminSend($"/admin/api/risk/accounts/{target.Uid}/state",
                new { manual_state = AccountRiskData.StateWhitelisted, note = "verified friend", unban = true });
            check("whitelisting an account clears its ban, batch restriction, and exempts future batch commands",
                whitelistRes.GetProperty("retcode").GetInt32() == 0 &&
                !target.IsBanned &&
                AccountRiskHelper.TryAuthorizeAndRecordCommand(target.Uid, "giveall", [], out _) &&
                AccountRiskHelper.EvaluateAccount(target).Score == 0 &&
                !target.IsBanned);

            check("a dissolved group cannot display members left over from the previous review",
                (await AdminSend(groupUri)).GetProperty("retcode").GetInt32() != 0);

            using (var loginAfterWhitelist = await client.PostAsJsonAsync("/hkrpg_global/mdk/shield/api/login",
                       new { account = target.Username, password, device_id = FarmDevice, is_crypto = false }))
            using (var loginDoc = JsonDocument.Parse(await loginAfterWhitelist.Content.ReadAsStringAsync()))
            {
                check("whitelisted account can sign in normally",
                    loginDoc.RootElement.GetProperty("retcode").GetInt32() == 0);
            }

            var badPolicy = await AdminSend("/admin/api/risk/policy", new { auto_ban_duration = "not-a-duration", auto_ban_enabled = false });
            var goodPolicy = await AdminSend("/admin/api/risk/policy",
                new { restrict_batch_score = 70, auto_ban_duration = "48h" });
            check("risk policy endpoint validates duration strings and updates thresholds",
                badPolicy.GetProperty("retcode").GetInt32() != 0 &&
                goodPolicy.GetProperty("retcode").GetInt32() == 0 &&
                risk.AutoBanEnabled && risk.RestrictBatchScore == 70 &&
                risk.AutoBanDuration == "48h");

            // R1-R4 cases, two-hop entity graph, registration-only IP blocks, and allowlist priority matrix
            var casesRes = await AdminSend("/admin/api/risk/cases?status=open");
            var openCases = casesRes.GetProperty("data").GetProperty("cases").EnumerateArray().ToList();
            check("R1 rules open deduplicated IP and device surge cases before any batch command is needed",
                casesRes.GetProperty("retcode").GetInt32() == 0 &&
                openCases.Any(c => c.GetProperty("rule_id").GetString() == "r1_ip_reg" &&
                                   c.GetProperty("primary_value").GetString() == FarmIp) &&
                openCases.Any(c => c.GetProperty("rule_id").GetString() == "r1_dev_new_reg" &&
                                   c.GetProperty("primary_value").GetString() == farmDeviceKey));

            var entityGraph = (await AdminSend("/admin/api/risk/entity-graph?type=account&value=" + target.Uid)).GetProperty("data");
            check("two-hop entity graph separates strong same-device peers and associated devices",
                entityGraph.GetProperty("primary").GetProperty("uid").GetInt32() == target.Uid &&
                entityGraph.GetProperty("same_device_accounts").GetArrayLength() >= 5 &&
                entityGraph.GetProperty("associated_devices").GetArrayLength() >= 1);

            var regOnlyBlock = await AdminSend("/admin/api/identity-blocks", new
            {
                kind = "ip",
                value = "198.51.100.77",
                reason = "reg-only surge guard",
                duration = "2h",
                registration_only = true
            });
            var regOnlyId = regOnlyBlock.GetProperty("data").GetProperty("block").GetProperty("id").GetInt32();
            var existingOnIp = AccountHelper.CreateAccount("existing_ip_user", "existing_ip_user@gmail.com", password, 0, null,
                identityKeys: AccountBanHelper.BuildIdentityKeys(["indep-dev-77"], "198.51.100.77"));
            createdUids.Add(existingOnIp.Uid);
            bool regBlockedOnIp;
            try
            {
                AccountHelper.CreatePublicAccount("blocked_new_reg", "blocked_new_reg@gmail.com", password,
                    AccountBanHelper.BuildIdentityKeys(["indep-dev-78"], "198.51.100.77"));
                regBlockedOnIp = false;
            }
            catch (InvalidOperationException)
            {
                regBlockedOnIp = true;
            }
            check("registration-only IP block stops fresh public sign-ups while permitting existing accounts to authenticate",
                regBlockedOnIp &&
                !AccountBanHelper.TryGetActiveBan(existingOnIp,
                    AccountBanHelper.BuildIdentityKeys(["indep-dev-77"], "198.51.100.77"), out _));
            IdentityBlockHelper.Remove(regOnlyId);

            // Cluster bulk enforcement: ban peers + block shared device, then verify device block stops new registrations.
            var clusterBan = await AdminSend("/admin/api/risk/cluster-action", new
            {
                action = "ban",
                uids = farmAccounts.Take(4).Select(a => a.Uid).ToArray(),
                duration = "24h",
                reason = "regression cluster sweep",
                block_device_key = farmDeviceKey
            });
            check("cluster ban bans all selected accounts and blocks the shared device key",
                clusterBan.GetProperty("retcode").GetInt32() == 0 &&
                clusterBan.GetProperty("data").GetProperty("affected").GetInt32() == 4 &&
                clusterBan.GetProperty("data").GetProperty("device_blocked").GetInt32() == 1 &&
                farmAccounts.Take(4).All(a => a.IsBanned));

            using (var blockedReg = await client.PostAsJsonAsync("/account/register",
                       new { username = "reseller007", email = "reseller007@tempmail.com", password, device_id = FarmDevice }))
            using (var blockedDoc = JsonDocument.Parse(await blockedReg.Content.ReadAsStringAsync()))
            {
                check("cluster device block prevents fresh registrations from the reseller emulator",
                    blockedDoc.RootElement.GetProperty("retcode").GetInt32() != 0 &&
                    AccountData.GetAccountByUserName("reseller007") == null);
            }

            var unconfirmedDelete = await AdminSend("/admin/api/risk/cluster-action",
                new { action = "delete", uids = createdUids });
            var confirmedDelete = await AdminSend("/admin/api/risk/cluster-action",
                new { action = "delete", uids = createdUids, confirm = "DELETE" });
            check("cluster account deletion requires explicit DELETE confirmation and removes the batch",
                unconfirmedDelete.GetProperty("retcode").GetInt32() != 0 &&
                confirmedDelete.GetProperty("retcode").GetInt32() == 0 &&
                confirmedDelete.GetProperty("data").GetProperty("deleted").GetInt32() == createdUids.Count &&
                createdUids.All(uid => AccountData.GetAccountByUid(uid) == null));
            createdUids.Clear();

            var clearAudits = await AdminSend("/admin/api/risk/audits/clear", new { });
            check("admin can clear risk audit entries",
                clearAudits.GetProperty("retcode").GetInt32() == 0 &&
                AccountRiskHelper.GetAuditSnapshot().Count == 0);
        }
        finally
        {
            foreach (var rule in IdentityBlockHelper.GetSnapshot().Where(r => r.IdentityKey == farmDeviceKey))
                IdentityBlockHelper.Remove(rule.Uid);

            if (createdUids.Count > 0)
            {
                await AdminSend("/admin/api/accounts/bulk-delete", new { uids = createdUids, confirm = "DELETE" });
            }

            AccountRiskHelper.ClearAuditLog();
            auth.AntiAbuse.LimitRegistrationPerIdentity = savedLimitPerIdentity;
            risk.Enabled = savedEnabled;
            risk.AutoRestrictBatchCommands = savedRestrict;
            risk.RestrictBatchScore = savedRestrictScore;
            risk.AutoBanEnabled = savedAutoBan;
            risk.AutoBanScore = savedAutoBanScore;
            risk.AutoBanDuration = savedAutoBanDuration;
            risk.AutoBlockDeviceOnCritical = savedBlockDevice;
            risk.DeviceSharedThreshold = savedSharedThreshold;
            risk.IpBurstWindowMinutes = savedBurstWindow;
            risk.IpBurstThreshold = savedBurstThreshold;
        }
    }
}
