using March7thHoney.Database;
using March7thHoney.Database.Account;
using March7thHoney.Database.Player;
using March7thHoney.GameServer.Server;
using March7thHoney.Kcp;
using March7thHoney.Util;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static March7thHoney.WebServer.Http.WebResults;

namespace March7thHoney.WebServer.Controllers;

public static partial class AdminRoutes
{
    private static void MapRiskRoutes(IEndpointRouteBuilder api)
    {
        api.MapGet("/risk", () => GetRiskDashboard(false));
        api.MapGet("/risk/groups", GetRiskGroupDirectory);
        api.MapGet("/risk/groups/detail", GetRiskGroupDetail);
        api.MapGet("/risk/audits", () => Success(new RiskAuditList(GetRiskAudits())));
        api.MapGet("/risk/graph", () => GetRiskDashboard(true));
        api.MapGet("/risk/accounts/{uid:int}", GetRiskAccountDetail);
        api.MapPost("/risk/policy", UpdateRiskPolicy);
        api.MapPost("/risk/accounts/{uid:int}/state", UpdateRiskAccountState);
        api.MapPost("/risk/accounts/{uid:int}/metadata", UpdateRiskAccountMetadata);
        api.MapPost("/risk/cluster-action", ExecuteRiskClusterAction);
        api.MapPost("/risk/audits/clear", ClearRiskAudits);

        // R1-R4 rule engine, review queue, allowlist, event stream and two-hop precise strike
        api.MapGet("/risk/rules", GetRiskRules);
        api.MapPut("/risk/rules/{ruleId}", SaveRiskRule);
        api.MapGet("/risk/cases", GetRiskCases);
        api.MapPost("/risk/cases/{id:int}/review", ReviewRiskCase);
        api.MapGet("/risk/allowlist", GetRiskAllowlist);
        api.MapPost("/risk/allowlist", AddRiskAllowEntry);
        api.MapDelete("/risk/allowlist/{id:int}", DeleteRiskAllowEntry);
        api.MapGet("/risk/events", GetRiskEvents);
        api.MapGet("/risk/entity-graph", GetRiskEntityGraph);
        api.MapPost("/risk/enforce", ExecutePreciseEnforcement);
    }

    private static IResult GetRiskDashboard(bool graph)
    {
        var rawAccounts = GetAllAccounts();
        var index = AccountRiskHelper.BuildClusterIndex(rawAccounts);
        var evaluations = index.AccountsByUid.Values.ToDictionary(a => a.Uid, a => AccountRiskHelper.EvaluateAccount(a, index));
        var onlineSet = Listener.GetConnections()
            .Where(c => c.Player != null)
            .Select(c => c.Player!.Uid)
            .ToHashSet();

        var clusters = AccountRiskHelper.BuildClusters(index, evaluations)
            .Select(c => new RiskClusterDto(
                c.ClusterId,
                c.Kind,
                c.Label,
                c.RawValue,
                c.IdentityKey,
                c.AccountCount,
                c.Uids.Count(onlineSet.Contains),
                c.BannedCount,
                c.MaxScore,
                c.EarliestCreatedAt,
                c.LatestCreatedAt,
                c.Uids))
            .ToList();

        var audits = GetRiskAudits();

        var now = Extensions.GetUnixSec();
        var stats = new RiskOverviewStats(
            evaluations.Values.Count(a => a.Level == "critical"),
            evaluations.Values.Count(a => a.Level == "high"),
            evaluations.Values.Count(a => a.Level == "medium"),
            evaluations.Values.Count(a => a.BatchRestricted),
            evaluations.Values.Count(a => a.ManualState == AccountRiskData.StateWhitelisted),
            clusters.Count,
            index.AccountsByUid.Values.Count(a => a.CreatedAt > 0 && now - a.CreatedAt <= 86400),
            audits.Count(a => a.source == "auto"));

        if (graph)
        {
            var nodes = clusters.SelectMany(c => c.uids).Distinct().Select(uid =>
                new RiskGraphNode(uid, evaluations[uid].Score, evaluations[uid].EvidenceStage)).ToList();
            return Success(new RiskGraphData(BuildRiskPolicyDto(), stats, nodes, clusters, audits));
        }

        var accountItems = index.AccountsByUid.Values
            .Select(a => ToRiskAccountItem(a, evaluations[a.Uid], onlineSet.Contains(a.Uid)))
            .OrderByDescending(item => item.score)
            .ThenByDescending(item => item.created_at)
            .ThenByDescending(item => item.uid)
            .ToList();

        return Success(new RiskDashboardData(BuildRiskPolicyDto(), stats, accountItems, clusters, audits));
    }

    private static List<RiskAuditDto> GetRiskAudits() => AccountRiskHelper.GetAuditSnapshot(150)
        .Select(a => new RiskAuditDto(a.Uid, a.TargetUid, a.Username, a.Score, a.Action, a.Source, a.Summary, a.CreatedAt))
        .ToList();

    private static IResult GetRiskAccountDetail(int uid, bool? peers)
    {
        var account = AccountData.GetAccountByUid(uid);
        if (account == null)
            return Error("Account not found", statusCode: StatusCodes.Status404NotFound);

        var rawAccounts = GetAllAccounts();
        var index = AccountRiskHelper.BuildClusterIndex(rawAccounts);
        var onlineSet = Listener.GetConnections()
            .Where(c => c.Player != null)
            .Select(c => c.Player!.Uid)
            .ToHashSet();

        var eval = AccountRiskHelper.EvaluateAccount(account, index);
        var item = ToRiskAccountItem(account, eval, onlineSet.Contains(account.Uid));

        var related = peers == false ? [] : eval.RelatedUids
            .Select(AccountData.GetAccountByUid)
            .OfType<AccountData>()
            .Select(peer => ToRiskAccountItem(peer, AccountRiskHelper.EvaluateAccount(peer, index), onlineSet.Contains(peer.Uid)))
            .OrderByDescending(peer => peer.score)
            .ThenByDescending(peer => peer.created_at)
            .ToList();

        var deviceKeys = AccountBanHelper.ParseIdentityKeys(account.KnownIdentityKeys)
            .Where(k => k.StartsWith("device:", StringComparison.Ordinal))
            .ToList();

        return Success(new RiskAccountDetailData(
            item,
            related,
            account.KnownIpAddresses?.ToList() ?? [],
            account.KnownDeviceIds?.ToList() ?? [],
            deviceKeys,
            ReviewGroupKey(eval)));
    }

    private static IResult UpdateRiskPolicy(AdminRiskPolicyRequest? request)
    {
        request ??= new AdminRiskPolicyRequest();
        var risk = ConfigManager.Config.ServerOption.Auth.RiskControl;

        if (request.auto_ban_duration != null)
        {
            var dur = request.auto_ban_duration.Trim();
            if (dur.Length > 0 && dur != "0" && !string.Equals(dur, "permanent", StringComparison.OrdinalIgnoreCase) &&
                (!DurationParser.TryParseSeconds(dur, out var sec) || sec <= 0))
                return Error("Invalid duration (use e.g. 24h, 7d, 30d, or 0 for permanent)");
            risk.AutoBanDuration = dur;
        }

        if (request.enabled.HasValue) risk.Enabled = request.enabled.Value;
        if (request.auto_restrict_batch.HasValue) risk.AutoRestrictBatchCommands = request.auto_restrict_batch.Value;
        if (request.restrict_batch_score.HasValue)
            risk.RestrictBatchScore = Math.Clamp(request.restrict_batch_score.Value, 20, 100);
        if (request.auto_ban_enabled.HasValue) risk.AutoBanEnabled = request.auto_ban_enabled.Value;
        if (request.auto_ban_score.HasValue)
            risk.AutoBanScore = Math.Clamp(request.auto_ban_score.Value, 40, 100);
        if (request.auto_block_device_on_critical.HasValue)
            risk.AutoBlockDeviceOnCritical = request.auto_block_device_on_critical.Value;
        if (request.device_shared_threshold.HasValue)
            risk.DeviceSharedThreshold = Math.Clamp(request.device_shared_threshold.Value, 2, 50);
        if (request.ip_burst_window_minutes.HasValue)
            risk.IpBurstWindowMinutes = Math.Clamp(request.ip_burst_window_minutes.Value, 1, 1440);
        if (request.ip_burst_threshold.HasValue)
            risk.IpBurstThreshold = Math.Clamp(request.ip_burst_threshold.Value, 2, 100);

        ConfigManager.SaveConfig();
        return Success(BuildRiskPolicyDto());
    }

    private static IResult UpdateRiskAccountState(int uid, AdminRiskAccountStateRequest? request)
    {
        request ??= new AdminRiskAccountStateRequest();
        var account = AccountData.GetAccountByUid(uid);
        if (account == null)
            return Error("Account not found", statusCode: StatusCodes.Status404NotFound);

        AccountRiskHelper.RiskEvaluation eval;
        if (request.lift_restrictions == true)
        {
            eval = AccountRiskHelper.LiftRestrictions(account, request.unban == true);
        }
        else
        {
            eval = AccountRiskHelper.SetManualState(
                account,
                request.manual_state ?? AccountRiskData.StateAuto,
                request.note,
                request.unban == true);
        }

        var online = Listener.GetActiveConnection(account.Uid) != null;
        return Success(ToRiskAccountItem(account, eval, online));
    }

    private static async Task<IResult> ExecuteRiskClusterAction(AdminRiskClusterActionRequest? request)
    {
        if (request == null || request.uids == null || request.uids.Count is < 1 or > 500 ||
            request.uids.Any(u => u <= 0))
            return Error("Select between 1 and 500 positive UIDs");

        var action = (request.action ?? "").Trim().ToLowerInvariant();
        if (action is not ("ban" or "unban" or "whitelist" or "unrestrict" or "delete"))
            return Error("Invalid cluster action");

        if (action == "delete" && request.confirm != "DELETE")
            return Error("Type DELETE to confirm cluster account deletion");

        long expireAt = 0;
        if (action == "ban" && !TryResolveBanExpireAt(request, out expireAt, out var banError))
            return Error(banError);

        var targetUids = request.uids.Distinct().ToList();
        var affected = new List<int>();
        var deleted = 0;
        var failed = new List<AccountDeleteFailure>();
        var connections = Listener.GetConnections().ToList();

        if (action == "delete")
        {
            foreach (var uid in targetUids)
            {
                var account = AccountData.GetAccountByUid(uid);
                if (account == null) continue;
                try
                {
                    await DeleteAccountData(account);
                    affected.Add(uid);
                    deleted++;
                }
                catch (Exception ex)
                {
                    failed.Add(new AccountDeleteFailure(uid, ex.Message));
                }
            }
        }
        else
        {
            var toKick = new List<Connection>();
            foreach (var uid in targetUids)
            {
                var account = AccountData.GetAccountByUid(uid);
                if (account == null) continue;

                switch (action)
                {
                    case "ban":
                        account.Ban(string.IsNullOrWhiteSpace(request.reason)
                            ? "风控团伙批量封禁"
                            : request.reason.Trim(), expireAt);
                        toKick.AddRange(connections.Where(c => c.Player?.Uid == uid));
                        break;
                    case "unban":
                        account.ClearBan();
                        AccountRiskHelper.LiftRestrictions(account, false);
                        break;
                    case "whitelist":
                        AccountRiskHelper.SetManualState(account, AccountRiskData.StateWhitelisted,
                            request.reason ?? "批量加入白名单", liftBan: true);
                        break;
                    case "unrestrict":
                        AccountRiskHelper.LiftRestrictions(account, false);
                        break;
                }

                affected.Add(uid);
            }

            if (toKick.Count > 0)
            {
                await Task.WhenAll(toKick.Select(c =>
                {
                    var ban = AccountData.GetAccountByUid(c.Player?.Uid ?? 0)?.GetBanStatus() ?? AccountBanStatus.Inactive;
                    return ConnectionDisconnectHelper.KickBannedAsync(c, ban);
                }));
            }
        }

        var deviceBlocked = 0;
        if (!string.IsNullOrWhiteSpace(request.block_device_key))
        {
            try
            {
                var block = IdentityBlockHelper.Block(
                    "device",
                    request.block_device_key.Trim(),
                    string.IsNullOrWhiteSpace(request.reason) ? "风控团伙关联设备封锁" : request.reason.Trim(),
                    expireAt,
                    isIdentityKey: request.block_device_key.StartsWith("device:", StringComparison.Ordinal));
                deviceBlocked = 1;

                var extraKick = connections
                    .Where(c => c.Player != null &&
                                AccountBanHelper.ParseIdentityKeys(AccountData.GetAccountByUid(c.Player.Uid)?.KnownIdentityKeys)
                                    .Contains(block.IdentityKey))
                    .ToList();
                foreach (var conn in extraKick)
                    AccountData.GetAccountByUid(conn.Player!.Uid)?.ClearLoginTokens();
                if (extraKick.Count > 0)
                    await Task.WhenAll(extraKick.Select(c => ConnectionDisconnectHelper.KickBannedAsync(c, block.GetStatus())));
            }
            catch (Exception ex)
            {
                failed.Add(new AccountDeleteFailure(0, $"Device block: {ex.Message}"));
            }
        }

        AccountRiskHelper.RecordAdminAudit(
            affected.FirstOrDefault(),
            affected.Count == 1 ? (AccountData.GetAccountByUid(affected[0])?.Username ?? "") : $"cluster({affected.Count})",
            0,
            $"cluster_{action}",
            $"批量处置 {affected.Count} 个账号（动作: {action}{(deviceBlocked > 0 ? " + 封锁设备" : "")}）");

        return Success(new RiskClusterActionResult(action, affected.Count, deleted, deviceBlocked, affected, failed));
    }

    private static IResult ClearRiskAudits()
    {
        return Success(new ClearedData(AccountRiskHelper.ClearAuditLog()));
    }

    private static RiskPolicyDto BuildRiskPolicyDto()
    {
        var risk = ConfigManager.Config.ServerOption.Auth.RiskControl;
        return new RiskPolicyDto(
            risk.Enabled,
            risk.AutoRestrictBatchCommands,
            risk.RestrictBatchScore,
            risk.AutoBanEnabled,
            risk.AutoBanScore,
            risk.AutoBanDuration ?? "",
            risk.AutoBlockDeviceOnCritical,
            risk.DeviceSharedThreshold,
            risk.IpBurstWindowMinutes,
            risk.IpBurstThreshold);
    }

    private static RiskAccountItem ToRiskAccountItem(AccountData account, AccountRiskHelper.RiskEvaluation eval, bool online)
    {
        var player = DatabaseHelper.Instance?.GetInstance<PlayerData>(account.Uid);
        var ban = account.GetBanStatus();
        var deviceCount = AccountBanHelper.ParseIdentityKeys(account.KnownIdentityKeys)
            .Count(k => k.StartsWith("device:", StringComparison.Ordinal));

        var row = AccountRiskHelper.TryGetRow(account.Uid);
        return new RiskAccountItem(
            account.Uid,
            account.Username ?? "",
            account.Email ?? "",
            player?.Name ?? "",
            player?.Level ?? 0,
            online,
            ban.IsActive,
            ban.Reason,
            account.CreatedAt,
            account.LastSeenAt,
            account.RegistrationIp ?? "",
            account.LastIp ?? "",
            deviceCount,
            eval.Score,
            eval.Level,
            eval.ManualState,
            eval.ManualNote,
            eval.BatchRestricted,
            eval.LastAutoAction,
            eval.LastAutoActionAt,
            eval.TotalCommands,
            eval.BatchCommands,
            eval.FailedLogins,
            eval.PasswordChanges,
            row?.FirstBatchCommandAt ?? 0,
            row?.LastPasswordChangeAt ?? 0,
            eval.EvidenceStage,
            eval.PreparedOnDevice,
            eval.PreparationDeviceKey is { } key ? (account.KnownDeviceIds ?? []).FirstOrDefault(d =>
                AccountBanHelper.CreateDeviceIdentityKey(d) == key) ?? key : null,
            eval.MaxDevicePeers,
            eval.RegIpBurstPeers,
            eval.RelatedUids.Count,
            eval.Factors.Select(f => new RiskFactorDto(f.Code, f.Points, f.Detail)).ToList());
    }

    public class AdminRiskPolicyRequest
    {
        public bool? enabled { get; set; }
        public bool? auto_restrict_batch { get; set; }
        public int? restrict_batch_score { get; set; }
        public bool? auto_ban_enabled { get; set; }
        public int? auto_ban_score { get; set; }
        public string? auto_ban_duration { get; set; }
        public bool? auto_block_device_on_critical { get; set; }
        public int? device_shared_threshold { get; set; }
        public int? ip_burst_window_minutes { get; set; }
        public int? ip_burst_threshold { get; set; }
    }

    public class AdminRiskAccountStateRequest
    {
        public int? manual_state { get; set; }
        public string? note { get; set; }
        public bool? lift_restrictions { get; set; }
        public bool? unban { get; set; }
    }

    public class AdminRiskClusterActionRequest : AdminBanAccountRequest
    {
        public List<int>? uids { get; set; }
        public string? action { get; set; }
        public string? block_device_key { get; set; }
        public string? confirm { get; set; }
    }

    private static IResult GetRiskRules()
    {
        var rules = AccountRiskHelper.GetRulesSnapshot().Select(ToRiskRuleDto).ToList();
        return Success(new RiskRulesData(BuildRiskPolicyDto(), rules));
    }

    private static IResult SaveRiskRule(string ruleId, AdminRiskRuleUpdateRequest? request)
    {
        request ??= new AdminRiskRuleUpdateRequest();
        try
        {
            var updated = AccountRiskHelper.UpdateRule(
                ruleId,
                request.enabled ?? true,
                request.window_minutes ?? 60,
                request.alert_threshold ?? 3,
                request.auto_threshold ?? 0,
                request.auto_action,
                request.auto_duration_hours ?? 24,
                request.extra_param);
            return Success(ToRiskRuleDto(updated));
        }
        catch (KeyNotFoundException ex)
        {
            return Error(ex.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (ArgumentException ex)
        {
            return Error(ex.Message);
        }
    }

    private static IResult GetRiskCases(string? status, string? severity, string? rule)
    {
        AccountRiskHelper.SweepGhostRegistrations();
        var cases = AccountRiskHelper.GetCasesSnapshot(status ?? "open", severity, rule)
            .Select(ToRiskCaseDto)
            .ToList();
        var rules = AccountRiskHelper.GetRulesSnapshot().Select(ToRiskRuleDto).ToList();
        return Success(new RiskCasesData(AccountRiskHelper.GetOpenCaseCount(), cases, rules));
    }

    private static async Task<IResult> ReviewRiskCase(int id, AdminRiskCaseReviewRequest? request)
    {
        request ??= new AdminRiskCaseReviewRequest();
        var item = AccountRiskHelper.TryGetCase(id);
        if (item == null)
            return Error("Risk case not found", statusCode: StatusCodes.Status404NotFound);
        if (item.Status != "open")
            return Error("Risk case has already been handled");

        var decision = (request.decision ?? "").Trim().ToLowerInvariant();
        var reason = string.IsNullOrWhiteSpace(request.reason) ? $"风控工单 #{id} 处置" : request.reason.Trim();

        try
        {
            switch (decision)
            {
                case "ignore":
                    var dismissed = AccountRiskHelper.ResolveCaseState(id, "dismissed", "ignore", reason);
                    AccountRiskHelper.RecordAdminAudit(item.TriggerUid, item.PrimaryValue, 0, "case_ignore",
                        $"忽略风控工单：{item.Summary} · {reason}");
                    return Success(ToRiskCaseDto(dismissed));

                case "allow":
                    AccountRiskHelper.AddAllowEntry(item.PrimaryType, item.PrimaryValue, reason);
                    var allowed = AccountRiskHelper.ResolveCaseState(id, "resolved_action", "allow", reason);
                    return Success(ToRiskCaseDto(allowed));

                case "action":
                case "ghost_accounts":
                    var enforceReq = request.enforcement ?? new AdminRiskEnforceRequest
                    {
                        action = decision == "ghost_accounts" ? "suspend" : "ban",
                        duration = "24h",
                        reason = reason,
                        revoke_tokens = true,
                        targets = decision == "ghost_accounts"
                            ? item.InvolvedUids.Select(u => new RiskEnforceTargetDto("account", u.ToString())).ToList()
                            : [new RiskEnforceTargetDto(item.PrimaryType, item.PrimaryValue)]
                    };
                    if (string.IsNullOrWhiteSpace(enforceReq.reason))
                        enforceReq.reason = reason;
                    var (_, errorMsg) = await ApplyPreciseEnforcementCore(enforceReq);
                    if (errorMsg != null) return Error(errorMsg);
                    var resolved = AccountRiskHelper.ResolveCaseState(id, "resolved_action", decision, reason);
                    return Success(ToRiskCaseDto(resolved));

                default:
                    return Error("Decision must be ignore, allow, action or ghost_accounts");
            }
        }
        catch (ArgumentException ex)
        {
            return Error(ex.Message);
        }
    }

    private static IResult GetRiskAllowlist()
    {
        var index = AccountRiskHelper.BuildClusterIndex(GetAllAccounts());
        var items = AccountRiskHelper.GetAllowlistSnapshot().Select(a =>
        {
            var label = a.TargetValue;
            if (a.TargetType == "account" && int.TryParse(a.TargetValue, out var uid) &&
                index.AccountsByUid.TryGetValue(uid, out var acct))
            {
                label = $"{acct.Username} (UID {uid})";
            }
            else if (a.TargetType == "device" && index.ReadableDeviceByKey.TryGetValue(a.IdentityKey, out var readable))
            {
                label = readable;
            }
            return new RiskAllowDto(a.Uid, a.TargetType, a.TargetValue, label, a.Reason, a.CreatedAt);
        }).ToList();

        return Success(new RiskAllowlistData(items));
    }

    private static IResult AddRiskAllowEntry(AdminRiskAllowRequest? request)
    {
        request ??= new AdminRiskAllowRequest();
        try
        {
            var entry = AccountRiskHelper.AddAllowEntry(request.target_type ?? "", request.target_value ?? "", request.reason);
            return Success(new RiskAllowDto(entry.Uid, entry.TargetType, entry.TargetValue, entry.TargetValue, entry.Reason, entry.CreatedAt));
        }
        catch (ArgumentException ex)
        {
            return Error(ex.Message);
        }
    }

    private static IResult DeleteRiskAllowEntry(int id)
    {
        if (!AccountRiskHelper.RemoveAllowEntry(id))
            return Error("Allowlist entry not found", statusCode: StatusCodes.Status404NotFound);
        return Success(new EmptyData());
    }

    private static IResult GetRiskEvents(int? uid, string? ip, string? device, string? source, string? result, int? limit)
    {
        var events = AccountRiskHelper.GetEventsSnapshot(uid, ip, device, source, result, limit ?? 120)
            .Select(ToRiskEventDto)
            .ToList();
        return Success(new RiskEventsData(events));
    }

    private static IResult GetRiskEntityGraph(string? type, string? value)
    {
        try
        {
            var onlineSet = Listener.GetConnections()
                .Where(c => c.Player != null)
                .Select(c => c.Player!.Uid)
                .ToHashSet();
            var g = AccountRiskHelper.BuildEntityGraph(type, value, onlineSet);
            return Success(new RiskEntityGraphData(
                new RiskEntityTargetDto(g.Primary.Type, g.Primary.Value, g.Primary.Label, g.Primary.Uid, g.Primary.Banned, g.Primary.Whitelisted),
                g.SameDeviceAccounts.Select(a => new RiskEntityPeerAccountDto(a.Uid, a.Username, a.Nickname, a.Online, a.Banned, a.Whitelisted, a.Score)).ToList(),
                g.AssociatedDevices.Select(d => new RiskEntityDeviceDto(d.DeviceKey, d.DisplayValue, d.Platform, d.AccountCount, d.Blocked, d.LastSeenAt)).ToList(),
                g.SameIpAccounts.Select(p => new RiskEntityIpPeerDto(p.Uid, p.Username, p.Ip, p.SharedAccountCount, p.Banned, p.Score)).ToList(),
                g.RecentEvents.Select(ToRiskEventDto).ToList()));
        }
        catch (KeyNotFoundException ex)
        {
            return Error(ex.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (ArgumentException ex)
        {
            return Error(ex.Message);
        }
    }

    private static async Task<IResult> ExecutePreciseEnforcement(AdminRiskEnforceRequest? request)
    {
        var (result, errorMsg) = await ApplyPreciseEnforcementCore(request);
        return errorMsg != null ? Error(errorMsg) : Success(result!);
    }

    private static async Task<(RiskEnforceResult? Result, string? Error)> ApplyPreciseEnforcementCore(AdminRiskEnforceRequest? request)
    {
        if (request?.targets == null || request.targets.Count is < 1 or > 200)
            return (null, "Select between 1 and 200 targets");

        var action = (request.action ?? "").Trim().ToLowerInvariant();
        if (action is not ("watch" or "restrict_batch" or "suspend" or "ban" or "block_register_ip"))
            return (null, "Action must be watch, restrict_batch, suspend, ban or block_register_ip");

        var now = Extensions.GetUnixSec();
        long expireAt = 0;
        var dur = (request.duration ?? "").Trim();
        if (action == "suspend" || action == "block_register_ip")
        {
            if (string.IsNullOrEmpty(dur)) dur = "24h";
            if (!DurationParser.TryParseSeconds(dur, out var sec) || sec <= 0)
                return (null, "Invalid duration (use e.g. 2h, 24h, 7d)");
            expireAt = now + sec;
        }
        else if (action == "ban" && !string.IsNullOrEmpty(dur) && dur != "0" &&
                 !string.Equals(dur, "permanent", StringComparison.OrdinalIgnoreCase))
        {
            if (!DurationParser.TryParseSeconds(dur, out var sec) || sec <= 0)
                return (null, "Invalid ban duration (use e.g. 24h, 7d, 30d, or 0 for permanent)");
            expireAt = now + sec;
        }

        var reason = string.IsNullOrWhiteSpace(request.reason) ? $"风控精准处置 ({action})" : request.reason.Trim();
        var revoke = request.revoke_tokens != false && action is "suspend" or "ban";
        var connections = Listener.GetConnections().ToList();
        var affectedAccounts = 0;
        var affectedBlocks = 0;
        var toKick = new List<(Connection Conn, AccountBanStatus Status)>();

        foreach (var target in request.targets)
        {
            var tType = (target.type ?? "").Trim().ToLowerInvariant();
            var tVal = (target.value ?? "").Trim();
            if (string.IsNullOrEmpty(tVal)) continue;

            if (tType == "account")
            {
                var acct = int.TryParse(tVal, out var uid)
                    ? AccountData.GetAccountByUid(uid)
                    : AccountData.GetAccountByLoginIdentifier(tVal);
                if (acct == null) continue;

                switch (action)
                {
                    case "watch":
                        AccountRiskHelper.SetManualState(acct, AccountRiskData.StateWatched, reason);
                        break;
                    case "restrict_batch":
                        var rRow = AccountRiskHelper.TryGetRow(acct.Uid);
                        AccountRiskHelper.SetManualState(acct, rRow?.ManualState == AccountRiskData.StateWhitelisted ? AccountRiskData.StateAuto : (rRow?.ManualState ?? AccountRiskData.StateAuto), reason);
                        if (AccountRiskHelper.TryGetRow(acct.Uid) is { } ensured)
                        {
                            ensured.BatchRestricted = true;
                            DatabaseHelper.SaveDatabaseType(ensured);
                        }
                        break;
                    case "suspend":
                    case "ban":
                        if (AccountRiskHelper.IsAccountWhitelisted(acct.Uid))
                            AccountRiskHelper.SetManualState(acct, AccountRiskData.StateAuto, reason);
                        acct.Ban(reason, expireAt);
                        if (revoke)
                        {
                            acct.ClearLoginTokens();
                            Services.PlayerConsoleSessionManager.RevokeForUid(acct.Uid);
                            foreach (var c in connections.Where(c => c.Player?.Uid == acct.Uid))
                                toKick.Add((c, acct.GetBanStatus()));
                        }
                        break;
                }
                affectedAccounts++;
            }
            else if (tType is "device" or "ip" or "cidr" && action is "suspend" or "ban" or "block_register_ip")
            {
                var isKey = tType == "device" && tVal.StartsWith("device:", StringComparison.Ordinal);
                var regOnly = action == "block_register_ip" && tType is "ip" or "cidr";
                var block = IdentityBlockHelper.Block(tType, tVal, reason, expireAt, isKey, registrationOnly: regOnly);
                affectedBlocks++;
                if (revoke && !regOnly)
                {
                    foreach (var c in connections)
                    {
                        if (c.Player == null || AccountRiskHelper.IsAccountWhitelisted(c.Player.Uid)) continue;
                        var acct = AccountData.GetAccountByUid(c.Player.Uid);
                        var matched = (acct != null && AccountBanHelper.ParseIdentityKeys(acct.KnownIdentityKeys).Contains(block.IdentityKey)) ||
                                      AccountBanHelper.CreateIpIdentityKey(c.RemoteEndPoint.Address.ToString()) == block.IdentityKey;
                        if (matched)
                        {
                            acct?.ClearLoginTokens();
                            toKick.Add((c, block.GetStatus()));
                        }
                    }
                }
            }
        }

        var distinctKicks = toKick.GroupBy(k => k.Conn).Select(g => g.First()).ToList();
        if (distinctKicks.Count > 0)
            await Task.WhenAll(distinctKicks.Select(k => ConnectionDisconnectHelper.KickBannedAsync(k.Conn, k.Status)));

        AccountRiskHelper.RecordAdminAudit(0, $"targets({affectedAccounts + affectedBlocks})", 0, $"precise_{action}",
            $"关联精准处置 ({action})：账号 {affectedAccounts} 个 · 设备/网络 {affectedBlocks} 项 · {reason}");
        return (new RiskEnforceResult(action, affectedAccounts, affectedBlocks, distinctKicks.Count), null);
    }

    private static IResult UpdateRiskAccountMetadata(int uid, AdminAccountMetadataRequest? request)
    {
        request ??= new AdminAccountMetadataRequest();
        var account = AccountData.GetAccountByUid(uid);
        if (account == null)
            return Error("Account not found", statusCode: StatusCodes.Status404NotFound);

        AccountRiskHelper.SetAccountTagsAndNote(account, request.tags, request.note);
        AccountRiskHelper.RecordAdminAudit(uid, account.Username ?? "", 0, "account_metadata",
            $"更新账号标签与备注 (UID {uid})");
        var eval = AccountRiskHelper.EvaluateAccount(account);
        return Success(ToRiskAccountItem(account, eval, Listener.GetActiveConnection(uid) != null));
    }

    private static RiskRuleDto ToRiskRuleDto(RiskRuleData r) => new(
        r.RuleId, r.GroupId, r.Name, r.Enabled, r.WindowMinutes, r.AlertThreshold, r.AutoThreshold,
        r.AutoAction, r.AutoDurationHours, r.ExtraParam, r.UpdatedAt);

    private static RiskCaseDto ToRiskCaseDto(RiskCaseData c) => new(
        c.Uid, c.RuleId, c.Severity, c.Status, c.PrimaryType, c.PrimaryValue, c.Summary, c.HitCount, c.WindowMinutes,
        c.InvolvedUids.ToList(), c.EvidenceValues.ToList(),
        c.RecentObservations.Select(line =>
        {
            var parts = line.Split('|');
            return new RiskObservationDto(
                parts.Length > 0 && long.TryParse(parts[0], out var ts) ? ts : 0,
                parts.Length > 1 && int.TryParse(parts[1], out var cnt) ? cnt : 1,
                parts.Length > 2 ? parts[2] : "",
                parts.Length > 3 ? parts[3] : "");
        }).ToList(),
        c.TriggerUid, c.TriggerIp, c.AutoAction, c.CreatedAt, c.UpdatedAt, c.HandledAt, c.HandleDecision, c.HandleNote);

    private static RiskEventDto ToRiskEventDto(RiskEventData e) => new(
        e.Uid, e.Timestamp, e.Source, e.TargetUid, e.Username, e.Ip, e.Subnet,
        e.DeviceKey, e.DeviceLabel, e.Verified, e.Result, e.Detail);

    public class AdminRiskRuleUpdateRequest
    {
        public bool? enabled { get; set; }
        public int? window_minutes { get; set; }
        public int? alert_threshold { get; set; }
        public int? auto_threshold { get; set; }
        public string? auto_action { get; set; }
        public int? auto_duration_hours { get; set; }
        public int? extra_param { get; set; }
    }

    public class AdminRiskEnforceRequest
    {
        public List<RiskEnforceTargetDto>? targets { get; set; }
        public string? action { get; set; }
        public string? duration { get; set; }
        public string? reason { get; set; }
        public bool? revoke_tokens { get; set; }
    }

    public class AdminRiskCaseReviewRequest
    {
        public string? decision { get; set; }
        public string? reason { get; set; }
        public AdminRiskEnforceRequest? enforcement { get; set; }
    }

    public class AdminRiskAllowRequest
    {
        public string? target_type { get; set; }
        public string? target_value { get; set; }
        public string? reason { get; set; }
    }

    public class AdminAccountMetadataRequest
    {
        public List<string>? tags { get; set; }
        public string? note { get; set; }
    }
}
