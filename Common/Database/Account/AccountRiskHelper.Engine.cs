using System.Net;
using March7thHoney.Database.Player;
using March7thHoney.Util;

namespace March7thHoney.Database.Account;

public static partial class AccountRiskHelper
{
    private const int MaxEventEntries = 2500;
    private const int MaxCaseEntries = 600;
    private static readonly List<RiskEventData> Events = [];
    private static readonly Dictionary<string, RiskRuleData> RulesById = new(StringComparer.Ordinal);
    private static readonly Dictionary<int, RiskCaseData> CasesById = [];
    private static readonly Dictionary<int, RiskAllowData> AllowsById = [];
    private static int _nextEventId = -200000;
    private static int _nextRuleId = -50000;
    private static int _nextCaseId = -70000;
    private static int _nextAllowId = -60000;

    private readonly record struct RuleSeed(
        string Id, string Group, string Name, int WindowMinutes, int AlertThreshold,
        int AutoThreshold, string AutoAction, int DurationHours, int ExtraParam = 0);

    private static readonly RuleSeed[] DefaultRuleSeeds =
    [
        new("r1_ip_reg", "R1", "同一 IP 注册聚集", 1440, 4, 8, "block_register_ip", 2),
        new("r1_subnet_reg", "R1", "同一网段注册聚集", 60, 10, 0, "", 2),
        new("r1_dev_new_reg", "R1", "同一设备新号聚集", 1440, 3, 8, "suspend_device", 24, 24),
        new("r2_acct_multi_dev", "R2", "账号跨多台设备登录", 1440, 3, 0, "suspend_account", 24),
        new("r2_acct_ip_pwd", "R2", "多网段切换并改密交割", 1440, 2, 0, "suspend_account", 24),
        new("r3_dev_multi_acct", "R3", "同一设备登录多账号", 1440, 5, 8, "suspend_device", 24),
        new("r4_auth_brute", "R4", "认证失败或限流爆破", 10, 15, 25, "suspend_ip", 2),
        new("r4_ghost_reg", "R4", "注册后未进游戏空号囤积", 1440, 6, 0, "suspend_account", 24, 60),
        new("r4_cmd_spam", "R4", "短时高频请求批量指令", 30, 4, 8, "restrict_batch", 24)
    ];

    public sealed record EntityGraphTarget(
        string Type, string Value, string Label, int Uid, bool Banned, bool Whitelisted);

    public sealed record EntityGraphDevice(
        string DeviceKey, string DisplayValue, string Platform, int AccountCount, bool Blocked, long LastSeenAt);

    public sealed record EntityGraphIpPeer(
        int Uid, string Username, string Ip, int SharedAccountCount, bool Banned, int Score);

    public sealed record EntityGraphPeerAccount(
        int Uid, string Username, string Nickname, bool Online, bool Banned, bool Whitelisted, int Score);

    public sealed record EntityGraphResult(
        EntityGraphTarget Primary,
        List<EntityGraphPeerAccount> SameDeviceAccounts,
        List<EntityGraphDevice> AssociatedDevices,
        List<EntityGraphIpPeer> SameIpAccounts,
        List<RiskEventData> RecentEvents);

    public static void InitializeAllowlist()
    {
        lock (SyncRoot)
        {
            InitializeAllowlistCore();
        }
    }

    private static void InitializeAllowlistCore()
    {
        AllowsById.Clear();
        foreach (var allow in DatabaseHelper.GetAllInstanceFromMap<RiskAllowData>() ?? [])
        {
            AllowsById[allow.Uid] = allow;
        }

        if (AllowsById.Count > 0)
            _nextAllowId = Math.Min(_nextAllowId, checked(AllowsById.Keys.Min() - 1));
    }

    private static void InitializeRulesCasesAndEventsCore()
    {
        Events.Clear();
        foreach (var ev in (DatabaseHelper.GetAllInstanceFromMap<RiskEventData>() ?? [])
                 .OrderByDescending(e => e.Timestamp)
                 .ThenBy(e => e.Uid))
        {
            Events.Add(ev);
        }
        if (Events.Count > 0)
            _nextEventId = Math.Min(_nextEventId, checked(Events.Min(e => e.Uid) - 1));

        CasesById.Clear();
        foreach (var c in DatabaseHelper.GetAllInstanceFromMap<RiskCaseData>() ?? [])
        {
            CasesById[c.Uid] = c;
        }
        if (CasesById.Count > 0)
            _nextCaseId = Math.Min(_nextCaseId, checked(CasesById.Keys.Min() - 1));

        RulesById.Clear();
        foreach (var rule in DatabaseHelper.GetAllInstanceFromMap<RiskRuleData>() ?? [])
        {
            if (!string.IsNullOrWhiteSpace(rule.RuleId))
                RulesById[rule.RuleId] = rule;
        }
        if (RulesById.Count > 0)
            _nextRuleId = Math.Min(_nextRuleId, checked(RulesById.Values.Min(r => r.Uid) - 1));

        var now = Extensions.GetUnixSec();
        foreach (var seed in DefaultRuleSeeds)
        {
            if (RulesById.ContainsKey(seed.Id)) continue;
            var id = _nextRuleId;
            _nextRuleId = checked(_nextRuleId - 1);
            var created = new RiskRuleData
            {
                Uid = id,
                RuleId = seed.Id,
                GroupId = seed.Group,
                Name = seed.Name,
                Enabled = true,
                WindowMinutes = seed.WindowMinutes,
                AlertThreshold = seed.AlertThreshold,
                AutoThreshold = seed.AutoThreshold,
                AutoAction = seed.AutoAction,
                AutoDurationHours = seed.DurationHours,
                ExtraParam = seed.ExtraParam,
                UpdatedAt = now
            };
            RulesById[seed.Id] = created;
            TrySaveEntity(created, isNew: true);
        }
    }

    public static bool IsAccountWhitelisted(int uid)
    {
        if (uid <= 0) return false;
        if (TryGetRow(uid)?.ManualState == AccountRiskData.StateWhitelisted)
            return true;

        var uidStr = uid.ToString();
        lock (SyncRoot)
        {
            return AllowsById.Values.Any(a =>
                a.TargetType == "account" &&
                string.Equals(a.TargetValue, uidStr, StringComparison.Ordinal));
        }
    }

    public static bool IsIdentityAllowed(IEnumerable<string>? keys, string? rawIp)
    {
        lock (SyncRoot)
        {
            if (AllowsById.Count == 0) return false;

            var normalizedKeys = AccountBanHelper.NormalizeIdentityKeys(keys).ToHashSet(StringComparer.Ordinal);
            if (normalizedKeys.Count > 0 &&
                AllowsById.Values.Any(a => !string.IsNullOrEmpty(a.IdentityKey) && normalizedKeys.Contains(a.IdentityKey)))
            {
                return true;
            }

            var normIp = AccountBanHelper.NormalizeIpAddress(rawIp);
            if (normIp != null && IPAddress.TryParse(normIp, out var parsedIp))
            {
                foreach (var allow in AllowsById.Values)
                {
                    if (allow.TargetType == "ip" && string.Equals(allow.TargetValue, normIp, StringComparison.OrdinalIgnoreCase))
                        return true;
                    if (allow.TargetType == "cidr" && IPNetwork.TryParse(allow.TargetValue, out var net) && net.Contains(parsedIp))
                        return true;
                }
            }
        }

        return false;
    }

    private static bool IsTargetExempt(string type, string value, int uid = 0, string? ip = null, string? deviceKey = null)
    {
        if (uid > 0)
        {
            if (IsAccountWhitelisted(uid)) return true;
            var acct = AccountData.GetAccountByUid(uid);
            if (acct != null && IsExemptRole(acct)) return true;
        }

        lock (SyncRoot)
        {
            foreach (var allow in AllowsById.Values)
            {
                if (allow.TargetType == type &&
                    (string.Equals(allow.TargetValue, value, StringComparison.OrdinalIgnoreCase) ||
                     (!string.IsNullOrEmpty(allow.IdentityKey) && allow.IdentityKey == value)))
                    return true;

                if (!string.IsNullOrEmpty(deviceKey) && allow.TargetType == "device" &&
                    (allow.IdentityKey == deviceKey || allow.TargetValue == deviceKey))
                    return true;

                if (!string.IsNullOrEmpty(ip) && IPAddress.TryParse(ip, out var parsedIp))
                {
                    if (allow.TargetType == "ip" && string.Equals(allow.TargetValue, ip, StringComparison.OrdinalIgnoreCase))
                        return true;
                    if (allow.TargetType == "cidr" && IPNetwork.TryParse(allow.TargetValue, out var net) && net.Contains(parsedIp))
                        return true;
                }
            }
        }

        return false;
    }

    private static void SyncAccountAllowlistFromManualState(AccountData account, int manualState, string note)
    {
        var uidText = account.Uid.ToString();
        lock (SyncRoot)
        {
            var existing = AllowsById.Values.FirstOrDefault(a => a.TargetType == "account" && a.TargetValue == uidText);
            if (manualState == AccountRiskData.StateWhitelisted)
            {
                if (existing == null)
                {
                    var id = _nextAllowId;
                    _nextAllowId = checked(_nextAllowId - 1);
                    var entry = new RiskAllowData
                    {
                        Uid = id,
                        TargetType = "account",
                        TargetValue = uidText,
                        IdentityKey = "",
                        Reason = string.IsNullOrWhiteSpace(note) ? "管理员设为白名单" : note,
                        CreatedAt = Extensions.GetUnixSec()
                    };
                    AllowsById[id] = entry;
                    TrySaveEntity(entry, isNew: true);
                }
            }
            else if (existing != null)
            {
                AllowsById.Remove(existing.Uid);
                try { DatabaseHelper.Instance?.DeleteInstance(existing); }
                catch { /* non-fatal */ }
            }
        }
    }

    public static List<RiskAllowData> GetAllowlistSnapshot()
    {
        lock (SyncRoot)
        {
            return AllowsById.Values.OrderByDescending(a => a.CreatedAt).ThenBy(a => a.Uid).ToList();
        }
    }

    public static RiskAllowData AddAllowEntry(string targetType, string targetValue, string? reason)
    {
        var type = (targetType ?? "").Trim().ToLowerInvariant();
        var raw = (targetValue ?? "").Trim();
        if (string.IsNullOrEmpty(raw))
            throw new ArgumentException("Target value is required");

        string canonicalValue;
        var identityKey = "";
        AccountData? matchedAccount = null;

        switch (type)
        {
            case "account":
                matchedAccount = int.TryParse(raw, out var parsedUid)
                    ? AccountData.GetAccountByUid(parsedUid)
                    : AccountData.GetAccountByLoginIdentifier(raw);
                if (matchedAccount == null)
                    throw new ArgumentException("Account not found");
                canonicalValue = matchedAccount.Uid.ToString();
                break;
            case "ip":
                canonicalValue = AccountBanHelper.NormalizeIpAddress(raw)
                                 ?? throw new ArgumentException("Invalid IPv4 or IPv6 address");
                identityKey = AccountBanHelper.CreateIpIdentityKey(canonicalValue) ?? "";
                break;
            case "cidr":
                canonicalValue = AccountBanHelper.NormalizeCidr(raw)
                                 ?? throw new ArgumentException("Invalid CIDR prefix (e.g. 203.0.113.0/24)");
                identityKey = AccountBanHelper.CreateCidrIdentityKey(canonicalValue) ?? "";
                break;
            case "device":
                if (raw.StartsWith("device:", StringComparison.Ordinal))
                {
                    identityKey = AccountBanHelper.ParseIdentityKeys(raw).SingleOrDefault()
                                  ?? throw new ArgumentException("Invalid device identity key");
                    canonicalValue = identityKey;
                }
                else
                {
                    canonicalValue = AccountBanHelper.NormalizeDeviceValue(raw)
                                     ?? throw new ArgumentException("Invalid device identifier");
                    identityKey = AccountBanHelper.CreateDeviceIdentityKey(canonicalValue) ?? "";
                }
                break;
            default:
                throw new ArgumentException("Target type must be account, device, ip or cidr");
        }

        var cleanReason = Truncate((reason ?? "").Trim(), 240);
        RiskAllowData result;
        lock (SyncRoot)
        {
            var existing = AllowsById.Values.FirstOrDefault(a =>
                a.TargetType == type &&
                (string.Equals(a.TargetValue, canonicalValue, StringComparison.OrdinalIgnoreCase) ||
                 (!string.IsNullOrEmpty(identityKey) && a.IdentityKey == identityKey)));
            if (existing != null)
            {
                existing.Reason = string.IsNullOrEmpty(cleanReason) ? existing.Reason : cleanReason;
                TrySaveEntity(existing, isNew: false);
                result = existing;
            }
            else
            {
                var id = _nextAllowId;
                _nextAllowId = checked(_nextAllowId - 1);
                result = new RiskAllowData
                {
                    Uid = id,
                    TargetType = type,
                    TargetValue = canonicalValue,
                    IdentityKey = identityKey,
                    Reason = string.IsNullOrEmpty(cleanReason) ? "管理员白名单豁免" : cleanReason,
                    CreatedAt = Extensions.GetUnixSec()
                };
                AllowsById[id] = result;
                TrySaveEntity(result, isNew: true);
            }
        }

        if (matchedAccount != null)
        {
            var row = GetOrCreateRow(matchedAccount.Uid, out var isNew);
            row.ManualState = AccountRiskData.StateWhitelisted;
            row.BatchRestricted = false;
            if (!string.IsNullOrEmpty(cleanReason)) row.ManualNote = cleanReason;
            row.UpdatedAt = Extensions.GetUnixSec();
            PersistRow(row, isNew);
            AppendAudit(matchedAccount.Uid, matchedAccount.Username ?? "", 0, "allowlist_add", "admin",
                $"加入风控白名单：{cleanReason}");
        }
        else
        {
            AppendAudit(0, canonicalValue, 0, "allowlist_add", "admin",
                $"添加 {type} 白名单 ({canonicalValue})：{cleanReason}");
        }

        return result;
    }

    public static bool RemoveAllowEntry(int id)
    {
        RiskAllowData? removed;
        lock (SyncRoot)
        {
            if (!AllowsById.TryGetValue(id, out removed))
                return false;
            AllowsById.Remove(id);
            try { DatabaseHelper.Instance?.DeleteInstance(removed); }
            catch { /* non-fatal */ }
        }

        if (removed.TargetType == "account" && int.TryParse(removed.TargetValue, out var uid))
        {
            var account = AccountData.GetAccountByUid(uid);
            if (account != null && TryGetRow(uid) is { ManualState: AccountRiskData.StateWhitelisted } row)
            {
                row.ManualState = AccountRiskData.StateAuto;
                row.UpdatedAt = Extensions.GetUnixSec();
                PersistRow(row, isNew: false);
            }
        }

        AppendAudit(0, removed.TargetValue, 0, "allowlist_remove", "admin",
            $"移除 {removed.TargetType} 白名单 ({removed.TargetValue})");
        return true;
    }

    public static void RecordRateLimited(string action, string? ipAddress, string? accountIdentifier)
    {
        var account = string.IsNullOrWhiteSpace(accountIdentifier)
            ? null
            : (int.TryParse(accountIdentifier, out var uid)
                ? AccountData.GetAccountByUid(uid)
                : AccountData.GetAccountByLoginIdentifier(accountIdentifier));
        RecordAuthEvent($"rate_limit_{action.ToLowerInvariant()}", account?.Uid ?? 0,
            account?.Username ?? accountIdentifier ?? "", ipAddress ?? "", "", "", false, "rate_limited", action);
    }

    public static void RecordAuthEvent(string source, int targetUid, string username, string? rawIp,
        string? deviceKey, string? deviceLabel, bool verified, string result, string? detail = null)
    {
        var now = Extensions.GetUnixSec();
        var normIp = NormalizeNonLoopbackIp(rawIp) ?? "";
        var subnet = normIp.Length > 0 ? (ExtractSubnet(normIp) ?? "") : "";
        RiskEventData entry;

        lock (SyncRoot)
        {
            EnsureInitializedCore();
            var id = _nextEventId;
            _nextEventId = checked(_nextEventId - 1);
            entry = new RiskEventData
            {
                Uid = id,
                Timestamp = now,
                Source = Truncate(source ?? "", 32),
                TargetUid = targetUid,
                Username = Truncate(username ?? "", 64),
                Ip = normIp,
                Subnet = subnet,
                DeviceKey = Truncate(deviceKey ?? "", 64),
                DeviceLabel = Truncate(deviceLabel ?? "", 80),
                Verified = verified,
                Result = Truncate(result ?? "", 24),
                Detail = Truncate(detail ?? "", 160)
            };
            Events.Insert(0, entry);
            TrySaveEntity(entry, isNew: true);

            var cutoff = now - 90 * 86400L;
            while (Events.Count > MaxEventEntries || (Events.Count > 0 && Events[^1].Timestamp < cutoff))
            {
                var oldest = Events[^1];
                Events.RemoveAt(Events.Count - 1);
                try { DatabaseHelper.Instance?.DeleteInstance(oldest); }
                catch { /* non-fatal */ }
            }
        }

        EvaluateSignalRules(entry);
    }

    private static void EnsureInitializedCore()
    {
        if (RulesById.Count == 0)
            InitializeRulesCasesAndEventsCore();
    }

    private static void EvaluateSignalRules(RiskEventData signal)
    {
        if (IsTargetExempt("account", signal.TargetUid.ToString(), signal.TargetUid, signal.Ip, signal.DeviceKey))
            return;

        List<RiskRuleData> activeRules;
        lock (SyncRoot)
        {
            EnsureInitializedCore();
            activeRules = RulesById.Values.Where(r => r.Enabled && IsRuleRelevant(r.RuleId, signal)).ToList();
        }

        if (activeRules.Count == 0) return;

        var option = ConfigManager.Config.ServerOption.Auth.RiskControl;
        var now = signal.Timestamp > 0 ? signal.Timestamp : Extensions.GetUnixSec();
        var index = BuildClusterIndex();

        foreach (var rule in activeRules)
        {
            var windowSec = Math.Max(1, rule.WindowMinutes) * 60L;
            var since = now - windowSec;
            var primaryType = "";
            var primaryValue = "";
            var uids = new List<int>();
            var evidenceValues = new List<string>();
            var hitCount = 0;

            lock (SyncRoot)
            {
                switch (rule.RuleId)
                {
                    case "r1_ip_reg":
                        if (string.IsNullOrEmpty(signal.Ip)) break;
                        primaryType = "ip";
                        primaryValue = signal.Ip;
                        uids = index.ByRegIp.GetValueOrDefault(signal.Ip, [])
                            .Where(a => a.CreatedAt >= since && !IsAccountWhitelisted(a.Uid) && !IsExemptRole(a))
                            .Select(a => a.Uid)
                            .Distinct()
                            .Order()
                            .ToList();
                        hitCount = uids.Count;
                        break;

                    case "r1_subnet_reg":
                        if (string.IsNullOrEmpty(signal.Subnet)) break;
                        primaryType = "cidr";
                        primaryValue = signal.Subnet;
                        var subAccounts = index.ByRegSubnet.GetValueOrDefault(signal.Subnet, [])
                            .Where(a => a.CreatedAt >= since && !IsAccountWhitelisted(a.Uid) && !IsExemptRole(a))
                            .ToList();
                        uids = subAccounts.Select(a => a.Uid).Distinct().Order().ToList();
                        evidenceValues = subAccounts.Select(a => NormalizeNonLoopbackIp(a.RegistrationIp))
                            .OfType<string>().Distinct().Take(20).ToList();
                        hitCount = uids.Count;
                        break;

                    case "r1_dev_new_reg":
                    case "r3_dev_multi_acct":
                        if (string.IsNullOrEmpty(signal.DeviceKey)) break;
                        primaryType = "device";
                        primaryValue = signal.DeviceKey;
                        var newAgeSec = Math.Max(1, rule.ExtraParam > 0 ? rule.ExtraParam : 24) * 3600L;
                        var devPeers = index.ByDeviceKey.GetValueOrDefault(signal.DeviceKey, [])
                            .Where(a => !IsAccountWhitelisted(a.Uid) && !IsExemptRole(a))
                            .Where(a => rule.RuleId == "r3_dev_multi_acct"
                                ? (a.LastSeenAt >= since || a.CreatedAt >= since)
                                : (a.CreatedAt >= now - newAgeSec && a.CreatedAt >= since))
                            .ToList();
                        uids = devPeers.Select(a => a.Uid).Distinct().Order().ToList();
                        var readable = index.ReadableDeviceByKey.GetValueOrDefault(signal.DeviceKey, "");
                        if (!string.IsNullOrEmpty(readable)) evidenceValues.Add(readable);
                        hitCount = uids.Count;
                        break;

                    case "r2_acct_multi_dev":
                        if (signal.TargetUid <= 0 || !index.AccountsByUid.TryGetValue(signal.TargetUid, out var multiDevAcct))
                            break;
                        primaryType = "account";
                        primaryValue = signal.TargetUid.ToString();
                        var devKeys = GetDeviceKeys(multiDevAcct);
                        uids = [signal.TargetUid];
                        evidenceValues = devKeys
                            .Select(k => index.ReadableDeviceByKey.GetValueOrDefault(k, ShortKey(k)))
                            .Take(20)
                            .ToList();
                        hitCount = devKeys.Count;
                        break;

                    case "r2_acct_ip_pwd":
                        if (signal.TargetUid <= 0 || !index.AccountsByUid.TryGetValue(signal.TargetUid, out var pwdAcct))
                            break;
                        var pwdRow = TryGetRow(signal.TargetUid);
                        if (pwdRow == null || pwdRow.PasswordChanges <= 0 || pwdRow.LastPasswordChangeAt < since)
                            break;
                        primaryType = "account";
                        primaryValue = signal.TargetUid.ToString();
                        var subnets = (pwdAcct.KnownIpAddresses ?? [])
                            .Select(NormalizeNonLoopbackIp)
                            .OfType<string>()
                            .Where(IsPublicEgress)
                            .Select(ExtractSubnet)
                            .OfType<string>()
                            .Distinct(StringComparer.Ordinal)
                            .ToList();
                        uids = [signal.TargetUid];
                        evidenceValues = subnets;
                        hitCount = subnets.Count;
                        break;

                    case "r4_auth_brute":
                        if (string.IsNullOrEmpty(signal.Ip)) break;
                        primaryType = "ip";
                        primaryValue = signal.Ip;
                        var bruteEvents = Events
                            .Where(e => e.Timestamp >= since && e.Ip == signal.Ip &&
                                        e.Result is "failed" or "rate_limited")
                            .Take(500)
                            .ToList();
                        hitCount = bruteEvents.Count;
                        uids = bruteEvents.Where(e => e.TargetUid > 0).Select(e => e.TargetUid).Distinct().Take(50).ToList();
                        evidenceValues = bruteEvents.Take(12)
                            .Select(e => $"{e.Source} · {e.Result}{(string.IsNullOrEmpty(e.Username) ? "" : $" ({e.Username})")}")
                            .ToList();
                        break;

                    case "r4_cmd_spam":
                        if (signal.TargetUid <= 0) break;
                        primaryType = "account";
                        primaryValue = signal.TargetUid.ToString();
                        var spamEvents = Events
                            .Where(e => e.Timestamp >= since && e.TargetUid == signal.TargetUid && e.Source == "batch_command")
                            .ToList();
                        hitCount = spamEvents.Count;
                        uids = [signal.TargetUid];
                        evidenceValues = spamEvents.Take(12).Select(e => $"/{e.Detail}").ToList();
                        break;
                }
            }

            if (string.IsNullOrEmpty(primaryValue) || hitCount < rule.AlertThreshold)
                continue;

            var autoSummary = "";
            if (option.Enabled && rule.AutoThreshold > 0 && hitCount >= rule.AutoThreshold)
            {
                autoSummary = ApplyAutoRuleAction(rule, primaryType, primaryValue, signal, index, now);
            }

            UpsertOpenCase(rule, primaryType, primaryValue, hitCount, uids, evidenceValues, signal.TargetUid, signal.Ip, autoSummary, now);
        }
    }

    public static int SweepGhostRegistrations()
    {
        RiskRuleData? rule;
        lock (SyncRoot)
        {
            EnsureInitializedCore();
            rule = RulesById.GetValueOrDefault("r4_ghost_reg");
        }

        if (rule is not { Enabled: true }) return 0;

        var now = Extensions.GetUnixSec();
        var earliest = now - Math.Max(1, rule.WindowMinutes) * 60L;
        var latest = now - Math.Max(1, rule.ExtraParam > 0 ? rule.ExtraParam : 60) * 60L;
        if (latest <= earliest) return 0;

        var index = BuildClusterIndex();
        var opened = 0;
        foreach (var (regIp, peers) in index.ByRegIp)
        {
            if (IsTargetExempt("ip", regIp, ip: regIp)) continue;
            var ghosts = peers.Where(a =>
            {
                if (a.CreatedAt < earliest || a.CreatedAt > latest) return false;
                if (IsAccountWhitelisted(a.Uid) || IsExemptRole(a)) return false;
                var row = TryGetRow(a.Uid);
                if (row is { GameLogins: > 0 }) return false;
                var pd = DatabaseHelper.Instance?.GetInstance<PlayerData>(a.Uid);
                return pd == null || pd.LastActiveTime <= 0;
            }).ToList();

            if (ghosts.Count < rule.AlertThreshold) continue;
            UpsertOpenCase(rule, "ip", regIp, ghosts.Count,
                ghosts.Select(a => a.Uid).Order().ToList(),
                ghosts.Take(15).Select(a => $"{a.Username} (UID {a.Uid})").ToList(),
                ghosts[0].Uid, regIp, "", now);
            opened++;
        }

        return opened;
    }

    private static string ApplyAutoRuleAction(RiskRuleData rule, string primaryType, string primaryValue,
        RiskEventData signal, ClusterIndex index, long now)
    {
        var expireAt = now + Math.Max(1, rule.AutoDurationHours) * 3600L;
        try
        {
            switch (rule.AutoAction)
            {
                case "block_register_ip" when primaryType == "ip" && IsPublicEgress(primaryValue) && DatabaseHelper.Instance != null:
                {
                    IdentityBlockHelper.Block("ip", primaryValue,
                        $"风控自动限制注册：{rule.Name}", expireAt,
                        registrationOnly: true, source: "auto_rule", ruleId: rule.RuleId);
                    if (signal.TargetUid > 0 && AccountData.GetAccountByUid(signal.TargetUid) is { } newAcct && !newAcct.GetBanStatus().IsActive)
                    {
                        newAcct.Ban($"风控临时暂停：{rule.Name}", expireAt);
                    }
                    AppendAudit(signal.TargetUid, signal.Username, 75, "auto_block_reg_ip", "auto",
                        $"{rule.Name} 达自动阈值，拦截 IP {primaryValue} 新注册 {rule.AutoDurationHours}h");
                    return $"拦截 IP 新注册 ({rule.AutoDurationHours}h)";
                }
                case "suspend_ip" when primaryType == "ip" && IsPublicEgress(primaryValue) && DatabaseHelper.Instance != null:
                {
                    IdentityBlockHelper.Block("ip", primaryValue,
                        $"风控自动临时封锁：{rule.Name}", expireAt,
                        registrationOnly: false, source: "auto_rule", ruleId: rule.RuleId);
                    AppendAudit(signal.TargetUid, primaryValue, 80, "auto_suspend_ip", "auto",
                        $"{rule.Name} 达自动阈值，临时封锁 IP {primaryValue} ({rule.AutoDurationHours}h)");
                    return $"临时封锁 IP ({rule.AutoDurationHours}h)";
                }
                case "suspend_device" when primaryType == "device" && DatabaseHelper.Instance != null:
                {
                    var readable = index.ReadableDeviceByKey.GetValueOrDefault(primaryValue, "");
                    IdentityBlockHelper.Block("device",
                        string.IsNullOrEmpty(readable) ? primaryValue : readable,
                        $"风控自动暂停设备：{rule.Name}", expireAt,
                        isIdentityKey: string.IsNullOrEmpty(readable), source: "auto_rule", ruleId: rule.RuleId);
                    AppendAudit(signal.TargetUid, ShortKey(primaryValue), 80, "auto_suspend_device", "auto",
                        $"{rule.Name} 达自动阈值，暂停设备 ({rule.AutoDurationHours}h)");
                    return $"暂停关联设备 ({rule.AutoDurationHours}h)";
                }
                case "suspend_account" when signal.TargetUid > 0:
                {
                    var acct = AccountData.GetAccountByUid(signal.TargetUid);
                    if (acct != null && !acct.GetBanStatus().IsActive)
                    {
                        acct.Ban($"风控临时暂停：{rule.Name}", expireAt);
                        AppendAudit(acct.Uid, acct.Username ?? "", 75, "auto_suspend_account", "auto",
                            $"{rule.Name} 达自动阈值，暂停账号 ({rule.AutoDurationHours}h)");
                        return $"暂停账号 ({rule.AutoDurationHours}h)";
                    }
                    break;
                }
                case "restrict_batch" when signal.TargetUid > 0:
                {
                    var row = GetOrCreateRow(signal.TargetUid, out var isNew);
                    if (!row.BatchRestricted)
                    {
                        row.BatchRestricted = true;
                        row.LastAutoAction = "auto_restrict";
                        row.LastAutoActionAt = now;
                        row.UpdatedAt = now;
                        PersistRow(row, isNew);
                        AppendAudit(signal.TargetUid, signal.Username, 68, "auto_restrict", "auto",
                            $"{rule.Name} 达自动阈值，已限制一键批量指令");
                        return "限制一键批量指令";
                    }
                    break;
                }
            }
        }
        catch
        {
            // Keep telemetry evaluation non-fatal.
        }

        return "";
    }

    private static void UpsertOpenCase(RiskRuleData rule, string primaryType, string primaryValue, int hitCount,
        List<int> uids, List<string> values, int triggerUid, string triggerIp, string autoAction, long now)
    {
        var severity = !string.IsNullOrEmpty(autoAction) ||
                       rule.RuleId is "r1_subnet_reg" or "r2_acct_multi_dev" or "r2_acct_ip_pwd"
            ? "high"
            : rule.RuleId == "r4_cmd_spam"
                ? "low"
                : "medium";
        var obsLine = $"{now}|{hitCount}|{(triggerUid > 0 ? $"UID {triggerUid}" : "-")}|{triggerIp}";

        lock (SyncRoot)
        {
            var existing = CasesById.Values.FirstOrDefault(c =>
                c.Status == "open" &&
                c.RuleId == rule.RuleId &&
                c.PrimaryType == primaryType &&
                string.Equals(c.PrimaryValue, primaryValue, StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                if (existing.Severity != "high" && severity == "high")
                    existing.Severity = "high";
                existing.HitCount = Math.Max(existing.HitCount, hitCount);
                existing.WindowMinutes = rule.WindowMinutes;
                existing.Summary = $"{rule.Name} · {existing.HitCount} 次命中";
                existing.InvolvedUids = existing.InvolvedUids.Union(uids).Order().Take(100).ToList();
                existing.EvidenceValues = values.Count > 0 ? values.Take(50).ToList() : existing.EvidenceValues;
                existing.RecentObservations = existing.RecentObservations.TakeLast(19).Append(obsLine).ToList();
                existing.TriggerUid = triggerUid > 0 ? triggerUid : existing.TriggerUid;
                existing.TriggerIp = !string.IsNullOrEmpty(triggerIp) ? triggerIp : existing.TriggerIp;
                if (!string.IsNullOrEmpty(autoAction)) existing.AutoAction = autoAction;
                existing.UpdatedAt = now;
                TrySaveEntity(existing, isNew: false);
                return;
            }

            var id = _nextCaseId;
            _nextCaseId = checked(_nextCaseId - 1);
            var created = new RiskCaseData
            {
                Uid = id,
                RuleId = rule.RuleId,
                Severity = severity,
                Status = "open",
                PrimaryType = primaryType,
                PrimaryValue = primaryValue,
                Summary = $"{rule.Name} · {hitCount} 次命中",
                HitCount = hitCount,
                WindowMinutes = rule.WindowMinutes,
                InvolvedUids = uids.Take(100).ToList(),
                EvidenceValues = values.Take(50).ToList(),
                RecentObservations = [obsLine],
                TriggerUid = triggerUid,
                TriggerIp = triggerIp,
                AutoAction = autoAction,
                CreatedAt = now,
                UpdatedAt = now
            };
            CasesById[id] = created;
            TrySaveEntity(created, isNew: true);

            while (CasesById.Count > MaxCaseEntries)
            {
                var removable = CasesById.Values
                    .OrderBy(c => c.Status == "open" ? 1 : 0)
                    .ThenBy(c => c.UpdatedAt)
                    .First();
                CasesById.Remove(removable.Uid);
                try { DatabaseHelper.Instance?.DeleteInstance(removable); }
                catch { /* non-fatal */ }
            }
        }
    }

    private static int GetOpenCaseScoreFloor(AccountData account)
    {
        lock (SyncRoot)
        {
            if (CasesById.Count == 0) return 0;
            var floor = 0;
            foreach (var c in CasesById.Values)
            {
                if (c.Status != "open") continue;
                if (!c.InvolvedUids.Contains(account.Uid) &&
                    !(c.PrimaryType == "account" && c.PrimaryValue == account.Uid.ToString()))
                    continue;
                floor = Math.Max(floor, c.Severity == "high" ? 68 : c.Severity == "medium" ? 42 : 24);
            }
            return floor;
        }
    }

    public static int GetOpenCaseCount()
    {
        lock (SyncRoot)
        {
            return CasesById.Values.Count(c => c.Status == "open");
        }
    }

    public static List<RiskRuleData> GetRulesSnapshot()
    {
        lock (SyncRoot)
        {
            EnsureInitializedCore();
            return RulesById.Values.OrderBy(r => r.GroupId).ThenBy(r => r.RuleId).ToList();
        }
    }

    public static RiskRuleData UpdateRule(string ruleId, bool enabled, int windowMinutes, int alertThreshold,
        int autoThreshold, string? autoAction, int autoDurationHours, int? extraParam = null)
    {
        if (windowMinutes is < 1 or > 4320)
            throw new ArgumentException("Window must be between 1 and 4320 minutes");
        if (alertThreshold is < 1 or > 1000)
            throw new ArgumentException("Alert threshold must be between 1 and 1000");
        if (autoThreshold < 0 || (autoThreshold > 0 && autoThreshold < alertThreshold) || autoThreshold > 1000)
            throw new ArgumentException("Auto threshold must be 0 (alert-only) or >= alert threshold");
        if (autoDurationHours is < 1 or > 8760)
            throw new ArgumentException("Auto duration must be between 1 and 8760 hours");

        RiskRuleData rule;
        lock (SyncRoot)
        {
            EnsureInitializedCore();
            if (!RulesById.TryGetValue(ruleId ?? "", out rule!))
                throw new KeyNotFoundException("Risk rule not found");

            rule.Enabled = enabled;
            rule.WindowMinutes = windowMinutes;
            rule.AlertThreshold = alertThreshold;
            rule.AutoThreshold = autoThreshold;
            if (autoAction != null) rule.AutoAction = Truncate(autoAction.Trim(), 32);
            rule.AutoDurationHours = autoDurationHours;
            if (extraParam.HasValue) rule.ExtraParam = Math.Clamp(extraParam.Value, 1, 720);
            rule.UpdatedAt = Extensions.GetUnixSec();
            TrySaveEntity(rule, isNew: false);
        }

        AppendAudit(0, rule.RuleId, 0, "rule_update", "admin",
            $"更新规则 {rule.Name}：{(enabled ? "启用" : "停用")} · 窗口 {windowMinutes}m · 告警 {alertThreshold} · 自动 {(autoThreshold > 0 ? autoThreshold.ToString() : "仅告警")}");
        return rule;
    }

    public static List<RiskCaseData> GetCasesSnapshot(string? status = null, string? severity = null, string? ruleId = null)
    {
        lock (SyncRoot)
        {
            EnsureInitializedCore();
            return CasesById.Values
                .Where(c => string.IsNullOrEmpty(status) || status == "all" || c.Status == status)
                .Where(c => string.IsNullOrEmpty(severity) || c.Severity == severity)
                .Where(c => string.IsNullOrEmpty(ruleId) || c.RuleId == ruleId)
                .OrderByDescending(c => c.Status == "open" ? 1 : 0)
                .ThenByDescending(c => c.UpdatedAt)
                .ThenBy(c => c.Uid)
                .Take(200)
                .ToList();
        }
    }

    public static RiskCaseData? TryGetCase(int caseId)
    {
        lock (SyncRoot)
        {
            return CasesById.GetValueOrDefault(caseId);
        }
    }

    public static RiskCaseData ResolveCaseState(int caseId, string status, string decision, string? note)
    {
        lock (SyncRoot)
        {
            if (!CasesById.TryGetValue(caseId, out var item))
                throw new KeyNotFoundException("Risk case not found");

            item.Status = status;
            item.HandledAt = Extensions.GetUnixSec();
            item.UpdatedAt = item.HandledAt;
            item.HandleDecision = Truncate(decision, 32);
            item.HandleNote = Truncate((note ?? "").Trim(), 240);
            TrySaveEntity(item, isNew: false);
            return item;
        }
    }

    public static List<RiskEventData> GetEventsSnapshot(int? uid = null, string? ip = null, string? device = null,
        string? source = null, string? result = null, int limit = 120)
    {
        var normIp = string.IsNullOrWhiteSpace(ip) ? null : (AccountBanHelper.NormalizeIpAddress(ip) ?? ip.Trim());
        var devFilter = string.IsNullOrWhiteSpace(device) ? null : device.Trim();
        lock (SyncRoot)
        {
            return Events
                .Where(e => !uid.HasValue || uid.Value <= 0 || e.TargetUid == uid.Value)
                .Where(e => normIp == null || string.Equals(e.Ip, normIp, StringComparison.OrdinalIgnoreCase))
                .Where(e => devFilter == null ||
                            e.DeviceKey.Contains(devFilter, StringComparison.OrdinalIgnoreCase) ||
                            e.DeviceLabel.Contains(devFilter, StringComparison.OrdinalIgnoreCase))
                .Where(e => string.IsNullOrEmpty(source) || e.Source == source)
                .Where(e => string.IsNullOrEmpty(result) || e.Result == result)
                .Take(Math.Clamp(limit, 1, 500))
                .ToList();
        }
    }

    public static void SetAccountTagsAndNote(AccountData account, IEnumerable<string>? tags, string? note)
    {
        var row = GetOrCreateRow(account.Uid, out var isNew);
        if (tags != null)
        {
            var normalized = tags.Select(t => t.Trim())
                .Where(t => t.Length is > 0 and <= 24 && !t.Any(char.IsControl))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(15);
            row.Tags = string.Join(",", normalized);
        }

        if (note != null)
            row.ManualNote = Truncate(note.Trim(), 240);

        row.UpdatedAt = Extensions.GetUnixSec();
        PersistRow(row, isNew);
    }

    public static EntityGraphResult BuildEntityGraph(string? rawType, string? rawValue, IReadOnlySet<int>? onlineUids = null)
    {
        var type = (rawType ?? "").Trim().ToLowerInvariant();
        var value = (rawValue ?? "").Trim();
        if (string.IsNullOrEmpty(value))
            throw new ArgumentException("Target value is required");

        var index = BuildClusterIndex();
        var evaluations = index.AccountsByUid.Values.ToDictionary(a => a.Uid, a => EvaluateAccount(a, index));
        var activeBlocks = IdentityBlockHelper.GetSnapshot()
            .Where(b => b.GetStatus().IsActive)
            .Select(b => b.IdentityKey)
            .ToHashSet(StringComparer.Ordinal);

        EntityGraphTarget primary;
        var seedAccounts = new HashSet<int>();
        var seedDeviceKeys = new HashSet<string>(StringComparer.Ordinal);
        var seedIps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        switch (type)
        {
            case "account":
            {
                var acct = int.TryParse(value, out var uid)
                    ? AccountData.GetAccountByUid(uid)
                    : AccountData.GetAccountByLoginIdentifier(value);
                if (acct == null)
                    throw new KeyNotFoundException("Account not found");
                seedAccounts.Add(acct.Uid);
                foreach (var dk in GetDeviceKeys(acct)) seedDeviceKeys.Add(dk);
                foreach (var ip in GetAccountNonLoopbackIps(acct)) seedIps.Add(ip);
                primary = new EntityGraphTarget("account", acct.Uid.ToString(),
                    $"{acct.Username} (UID {acct.Uid})", acct.Uid,
                    acct.GetBanStatus().IsActive, IsAccountWhitelisted(acct.Uid));
                break;
            }
            case "device":
            {
                var devKey = value.StartsWith("device:", StringComparison.Ordinal)
                    ? value
                    : (AccountBanHelper.CreateDeviceIdentityKey(value) ?? value);
                seedDeviceKeys.Add(devKey);
                if (index.ByDeviceKey.TryGetValue(devKey, out var peers))
                {
                    foreach (var p in peers)
                    {
                        seedAccounts.Add(p.Uid);
                        foreach (var ip in GetAccountNonLoopbackIps(p)) seedIps.Add(ip);
                    }
                }
                var readable = index.ReadableDeviceByKey.GetValueOrDefault(devKey, value);
                primary = new EntityGraphTarget("device", devKey, readable, 0,
                    activeBlocks.Contains(devKey), IsTargetExempt("device", devKey, deviceKey: devKey));
                break;
            }
            case "ip":
            {
                var normIp = AccountBanHelper.NormalizeIpAddress(value)
                             ?? throw new ArgumentException("Invalid IP address");
                seedIps.Add(normIp);
                foreach (var acct in index.AccountsByUid.Values)
                {
                    if (!GetAccountNonLoopbackIps(acct).Contains(normIp)) continue;
                    seedAccounts.Add(acct.Uid);
                    foreach (var dk in GetDeviceKeys(acct)) seedDeviceKeys.Add(dk);
                }
                var ipKey = AccountBanHelper.CreateIpIdentityKey(normIp) ?? "";
                primary = new EntityGraphTarget("ip", normIp, normIp, 0,
                    activeBlocks.Contains(ipKey), IsTargetExempt("ip", normIp, ip: normIp));
                break;
            }
            case "cidr":
            {
                var normCidr = AccountBanHelper.NormalizeCidr(value)
                               ?? throw new ArgumentException("Invalid CIDR prefix");
                var net = IPNetwork.Parse(normCidr);
                foreach (var acct in index.AccountsByUid.Values)
                {
                    foreach (var ip in GetAccountNonLoopbackIps(acct))
                    {
                        if (!IPAddress.TryParse(ip, out var parsed) || !net.Contains(parsed)) continue;
                        seedIps.Add(ip);
                        seedAccounts.Add(acct.Uid);
                        foreach (var dk in GetDeviceKeys(acct)) seedDeviceKeys.Add(dk);
                    }
                }
                var cidrKey = AccountBanHelper.CreateCidrIdentityKey(normCidr) ?? "";
                primary = new EntityGraphTarget("cidr", normCidr, normCidr, 0,
                    activeBlocks.Contains(cidrKey), IsTargetExempt("cidr", normCidr));
                break;
            }
            default:
                throw new ArgumentException("Type must be account, device, ip or cidr");
        }

        // Strong link: accounts sharing any recorded client device fingerprint with the primary target.
        var strongUids = new HashSet<int>();
        foreach (var dk in seedDeviceKeys)
        {
            if (!index.ByDeviceKey.TryGetValue(dk, out var peers)) continue;
            foreach (var p in peers)
            {
                if (primary.Type != "account" || p.Uid != primary.Uid)
                    strongUids.Add(p.Uid);
            }
        }

        var sameDeviceAccounts = strongUids
            .Where(index.AccountsByUid.ContainsKey)
            .Select(uid =>
            {
                var a = index.AccountsByUid[uid];
                var pd = DatabaseHelper.Instance?.GetInstance<PlayerData>(uid);
                return new EntityGraphPeerAccount(
                    uid, a.Username ?? "", pd?.Name ?? "",
                    onlineUids?.Contains(uid) ?? false,
                    a.GetBanStatus().IsActive,
                    IsAccountWhitelisted(uid),
                    evaluations.GetValueOrDefault(uid)?.Score ?? 0);
            })
            .OrderByDescending(p => p.Score)
            .ThenBy(p => p.Uid)
            .Take(80)
            .ToList();

        var associatedDevices = seedDeviceKeys
            .Select(dk =>
            {
                var peers = index.ByDeviceKey.GetValueOrDefault(dk, []);
                var readable = index.ReadableDeviceByKey.GetValueOrDefault(dk, $"device:{ShortKey(dk)}");
                var platform = peers
                    .Select(p => TryGetRow(p.Uid)?.LastClientPlatform ?? "")
                    .FirstOrDefault(s => !string.IsNullOrEmpty(s)) ?? "";
                var lastSeen = peers.Select(p => p.LastSeenAt).DefaultIfEmpty(0).Max();
                return new EntityGraphDevice(dk, readable, platform, peers.Count, activeBlocks.Contains(dk), lastSeen);
            })
            .OrderByDescending(d => d.LastSeenAt)
            .Take(50)
            .ToList();

        // Build global IP -> account map so weak-link peers report how many total accounts share that egress IP.
        var byAnyIp = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
        foreach (var acct in index.AccountsByUid.Values)
        {
            foreach (var ip in GetAccountNonLoopbackIps(acct))
            {
                if (!byAnyIp.TryGetValue(ip, out var set))
                    byAnyIp[ip] = set = [];
                set.Add(acct.Uid);
            }
        }

        var sameIpAccounts = new List<EntityGraphIpPeer>();
        foreach (var ip in seedIps)
        {
            if (!byAnyIp.TryGetValue(ip, out var ipUids)) continue;
            foreach (var uid in ipUids)
            {
                if (primary.Type == "account" && uid == primary.Uid) continue;
                if (strongUids.Contains(uid)) continue;
                if (!index.AccountsByUid.TryGetValue(uid, out var acct)) continue;
                sameIpAccounts.Add(new EntityGraphIpPeer(
                    uid, acct.Username ?? "", ip, ipUids.Count,
                    acct.GetBanStatus().IsActive,
                    evaluations.GetValueOrDefault(uid)?.Score ?? 0));
            }
        }
        sameIpAccounts = sameIpAccounts
            .GroupBy(x => x.Uid)
            .Select(g => g.OrderByDescending(x => x.SharedAccountCount).First())
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Uid)
            .Take(100)
            .ToList();

        var recentEvents = PrimaryEvents(primary, 30);
        return new EntityGraphResult(primary, sameDeviceAccounts, associatedDevices, sameIpAccounts, recentEvents);
    }

    private static List<RiskEventData> PrimaryEvents(EntityGraphTarget primary, int limit)
    {
        return primary.Type switch
        {
            "account" => GetEventsSnapshot(uid: primary.Uid, limit: limit),
            "ip" => GetEventsSnapshot(ip: primary.Value, limit: limit),
            "device" => GetEventsSnapshot(device: primary.Value, limit: limit),
            _ => GetEventsSnapshot(limit: limit)
        };
    }

    private static HashSet<string> GetAccountNonLoopbackIps(AccountData account)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (NormalizeNonLoopbackIp(account.RegistrationIp) is { } regIp) set.Add(regIp);
        if (NormalizeNonLoopbackIp(account.LastIp) is { } lastIp) set.Add(lastIp);
        foreach (var raw in account.KnownIpAddresses ?? [])
        {
            if (NormalizeNonLoopbackIp(raw) is { } known)
                set.Add(known);
        }
        return set;
    }

    private static (string Ip, string DeviceKey, string DeviceLabel) ExtractSignalIdentity(
        AccountData account, IEnumerable<string>? identityKeys)
    {
        var context = identityKeys as LoginIdentityContext;
        var ip = context?.IpAddress ?? account.LastIp ?? account.RegistrationIp ?? "";
        var rawDevice = context?.Devices.FirstOrDefault() ?? account.KnownDeviceIds?.LastOrDefault() ?? "";
        var deviceKey = !string.IsNullOrEmpty(rawDevice)
            ? (AccountBanHelper.CreateDeviceIdentityKey(rawDevice) ?? "")
            : GetDeviceKeys(account).FirstOrDefault() ?? "";
        var label = !string.IsNullOrEmpty(rawDevice) ? MaskMiddle(rawDevice, 20) : "";
        return (ip, deviceKey, label);
    }

    private static bool IsRuleRelevant(string ruleId, RiskEventData signal) => ruleId switch
    {
        "r1_ip_reg" or "r1_subnet_reg" => signal.Verified && signal.Result == "success" && signal.Source == "http_register",
        "r1_dev_new_reg" or "r3_dev_multi_acct" => signal.Verified && signal.Result == "success" &&
            signal.Source is "http_register" or "http_login" or "token_login" or "game_login",
        "r2_acct_multi_dev" => signal.Verified && signal.Result == "success" &&
            signal.Source is "http_login" or "token_login" or "game_login",
        "r2_acct_ip_pwd" => signal.Verified && signal.Result == "success" &&
            signal.Source is "web_password" or "http_login" or "token_login" or "game_login",
        "r4_auth_brute" => signal.Result is "failed" or "rate_limited",
        "r4_cmd_spam" => signal.Source == "batch_command",
        _ => false
    };

    private static void TrySaveEntity<T>(T entity, bool isNew) where T : BaseDatabaseDataHelper
    {
        if (DatabaseHelper.Instance == null) return;
        try
        {
            if (isNew) DatabaseHelper.SaveInstance(entity);
            else DatabaseHelper.SaveDatabaseType(entity);
        }
        catch
        {
            // Keep risk telemetry non-fatal if database is uninitialized or shutting down.
        }
    }
}
