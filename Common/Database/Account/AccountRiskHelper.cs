using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using March7thHoney.Command;
using March7thHoney.Configuration;
using March7thHoney.Util;

namespace March7thHoney.Database.Account;

public static partial class AccountRiskHelper
{
    private const int MaxAuditEntries = 300;
    private static readonly Logger Logger = new("RiskControl");
    private static readonly object SyncRoot = new();
    private static readonly ConcurrentDictionary<int, AccountRiskData> Rows = new();
    private static readonly List<RiskAuditData> Audits = [];
    private static int _nextAuditId = -100000;

    private static readonly HashSet<string> MainstreamMailDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "gmail.com", "googlemail.com", "outlook.com", "hotmail.com", "live.com", "msn.com",
        "icloud.com", "me.com", "qq.com", "foxmail.com", "163.com", "126.com", "yeah.net",
        "sina.com", "sohu.com", "aliyun.com", "139.com", "189.cn", "wo.cn",
        "yahoo.com", "proton.me", "protonmail.com", "naver.com", "daum.net", "yahoo.co.jp"
    };

    private static readonly HashSet<string> DisposableMailDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "tempmail.com", "temp-mail.org", "10minutemail.com", "guerrillamail.com", "sharklasers.com",
        "mailinator.com", "yopmail.com", "trashmail.com", "dispostable.com", "maildrop.cc",
        "getnada.com", "mohmal.com", "2925.com", "linshiyouxiang.net", "bccto.me", "chacuo.net"
    };

    public readonly record struct RiskFactorItem(string Code, int Points, string Detail);

    public sealed record RiskEvaluation(
        int Uid,
        int Score,
        string Level,
        int ManualState,
        string ManualNote,
        bool BatchRestricted,
        string LastAutoAction,
        long LastAutoActionAt,
        int TotalCommands,
        int BatchCommands,
        int FailedLogins,
        int PasswordChanges,
        string EvidenceStage,
        int PreparedOnDevice,
        int MaxDevicePeers,
        int RegIpBurstPeers,
        int NamePatternPeers,
        string? PreparationDeviceKey,
        List<int> RelatedUids,
        List<RiskFactorItem> Factors);

    public sealed record RiskClusterInfo(
        string ClusterId,
        string Kind,
        string Label,
        string RawValue,
        string IdentityKey,
        int AccountCount,
        int BannedCount,
        int MaxScore,
        long EarliestCreatedAt,
        long LatestCreatedAt,
        List<int> Uids);

    public sealed class ClusterIndex
    {
        public Dictionary<int, AccountData> AccountsByUid { get; } = [];
        public Dictionary<string, List<AccountData>> ByDeviceKey { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string> ReadableDeviceByKey { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, List<AccountData>> ByRegIp { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, List<AccountData>> ByRegSubnet { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, List<AccountData>> ByNameStem { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, List<AccountData>> ByCustomEmailDomain { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public static void Initialize()
    {
        lock (SyncRoot)
        {
            Rows.Clear();
            foreach (var row in DatabaseHelper.GetAllInstanceFromMap<AccountRiskData>() ?? [])
            {
                if (row.Uid > 0)
                    Rows[row.Uid] = row;
            }

            Audits.Clear();
            foreach (var audit in (DatabaseHelper.GetAllInstanceFromMap<RiskAuditData>() ?? [])
                     .OrderByDescending(x => x.CreatedAt)
                     .ThenBy(x => x.Uid))
            {
                Audits.Add(audit);
            }

            if (Audits.Count > 0)
                _nextAuditId = Math.Min(_nextAuditId, checked(Audits.Min(a => a.Uid) - 1));

            InitializeAllowlistCore();
            InitializeRulesCasesAndEventsCore();
        }
    }

    public static AccountRiskData? TryGetRow(int uid) => Rows.GetValueOrDefault(uid);

    public static List<RiskAuditData> GetAuditSnapshot(int limit = 150)
    {
        lock (SyncRoot)
        {
            return Audits
                .OrderByDescending(x => x.CreatedAt)
                .ThenBy(x => x.Uid)
                .Take(Math.Clamp(limit, 1, MaxAuditEntries))
                .ToList();
        }
    }

    public static int ClearAuditLog()
    {
        lock (SyncRoot)
        {
            var count = Audits.Count;
            foreach (var audit in Audits)
                DatabaseHelper.Instance?.DeleteInstance(audit);
            Audits.Clear();
            return count;
        }
    }

    public static ClusterIndex BuildClusterIndex(IEnumerable<AccountData>? accounts = null)
    {
        var list = (accounts ?? DatabaseHelper.GetAllInstanceFromMap<AccountData>() ?? [])
            .Where(a => a.Uid > 0 && !a.IsDeleting && !DatabaseHelper.IsUidDeleted(a.Uid))
            .GroupBy(a => a.Uid)
            .Select(g => g.First())
            .ToList();

        var index = new ClusterIndex();
        foreach (var account in list)
        {
            index.AccountsByUid[account.Uid] = account;

            foreach (var rawDevice in account.KnownDeviceIds ?? [])
            {
                var normalized = AccountBanHelper.NormalizeDeviceValue(rawDevice);
                var key = AccountBanHelper.CreateDeviceIdentityKey(normalized);
                if (normalized != null && key != null)
                    index.ReadableDeviceByKey.TryAdd(key, normalized);
            }

            foreach (var deviceKey in GetDeviceKeys(account))
            {
                if (!index.ByDeviceKey.TryGetValue(deviceKey, out var peers))
                    index.ByDeviceKey[deviceKey] = peers = [];
                peers.Add(account);
            }

            var regIp = NormalizeNonLoopbackIp(account.RegistrationIp);
            if (regIp != null)
            {
                if (!index.ByRegIp.TryGetValue(regIp, out var ipPeers))
                    index.ByRegIp[regIp] = ipPeers = [];
                ipPeers.Add(account);

                var subnet = ExtractSubnet(regIp);
                if (subnet != null)
                {
                    if (!index.ByRegSubnet.TryGetValue(subnet, out var subPeers))
                        index.ByRegSubnet[subnet] = subPeers = [];
                    subPeers.Add(account);
                }
            }

            var stem = ExtractSequentialStem(account.Username);
            if (stem != null)
            {
                if (!index.ByNameStem.TryGetValue(stem, out var stemPeers))
                    index.ByNameStem[stem] = stemPeers = [];
                stemPeers.Add(account);
            }

            var domain = ExtractEmailDomain(account.NormalizedEmail ?? account.Email);
            if (domain != null && !MainstreamMailDomains.Contains(domain) &&
                !domain.EndsWith(".invalid", StringComparison.OrdinalIgnoreCase) &&
                !domain.EndsWith(".local", StringComparison.OrdinalIgnoreCase) &&
                !domain.EndsWith(".test", StringComparison.OrdinalIgnoreCase))
            {
                if (!index.ByCustomEmailDomain.TryGetValue(domain, out var domPeers))
                    index.ByCustomEmailDomain[domain] = domPeers = [];
                domPeers.Add(account);
            }
        }

        return index;
    }

    public static RiskEvaluation EvaluateAccount(AccountData account, ClusterIndex? index = null)
    {
        index ??= BuildClusterIndex();
        var option = ConfigManager.Config.ServerOption.Auth.RiskControl;
        var row = TryGetRow(account.Uid);
        var manualState = row?.ManualState ?? AccountRiskData.StateAuto;
        var manualNote = row?.ManualNote ?? "";
        var factors = new List<RiskFactorItem>();
        var related = new HashSet<int>();

        // 1. Shared client device fingerprint (primary reseller staging / multi-account signal)
        var earlyBatch = HasEarlyBatch(account, row);
        var preparedOnDevice = 0;
        var windowSeconds = Math.Max(1, option.IpBurstWindowMinutes) * 60L;
        var maxDevicePeers = 1;
        var bannedDevicePeers = 0;
        string? preparationDeviceKey = null;
        foreach (var deviceKey in GetDeviceKeys(account))
        {
            if (!index.ByDeviceKey.TryGetValue(deviceKey, out var peers)) continue;
            foreach (var peer in peers)
            {
                if (peer.Uid != account.Uid) related.Add(peer.Uid);
            }

            maxDevicePeers = Math.Max(maxDevicePeers, peers.Count);
            if (earlyBatch)
            {
                var prepared = peers.Count(peer =>
                {
                    var peerRow = TryGetRow(peer.Uid);
                    return HasEarlyBatch(peer, peerRow) && Math.Abs(peer.CreatedAt - account.CreatedAt) <= windowSeconds &&
                        peerRow?.ManualState != AccountRiskData.StateWhitelisted && !IsExemptRole(peer);
                });
                if (prepared > preparedOnDevice)
                {
                    preparedOnDevice = prepared;
                    preparationDeviceKey = deviceKey;
                }
            }

            var bannedHere = peers.Count(p => p.Uid != account.Uid && p.GetBanStatus().IsActive);
            if (bannedHere > bannedDevicePeers)
                bannedDevicePeers = bannedHere;
        }

        var devThreshold = Math.Max(2, option.DeviceSharedThreshold);
        if (maxDevicePeers >= 10)
            factors.Add(new RiskFactorItem("device_mass_farm", 65, $"同一客户端设备关联 {maxDevicePeers} 个账号"));
        else if (maxDevicePeers >= 6)
            factors.Add(new RiskFactorItem("device_farm", 48, $"同一客户端设备关联 {maxDevicePeers} 个账号"));
        else if (maxDevicePeers >= 4)
            factors.Add(new RiskFactorItem("device_shared_many", 26, $"同一客户端设备关联 {maxDevicePeers} 个账号"));
        else if (maxDevicePeers >= devThreshold)
            factors.Add(new RiskFactorItem("device_shared", 14, $"同一客户端设备关联 {maxDevicePeers} 个账号"));

        if (bannedDevicePeers >= 2)
            factors.Add(new RiskFactorItem("banned_device_cluster", 42, $"同设备已有 {bannedDevicePeers} 个封禁账号"));
        else if (bannedDevicePeers == 1)
            factors.Add(new RiskFactorItem("banned_device_peer", 24, "同设备存在 1 个已封禁账号"));

        // 2. Public registration IP & subnet velocity (ignores loopback addresses)
        var regBurstPeers = 1;
        var regIp = NormalizeNonLoopbackIp(account.RegistrationIp);
        if (regIp != null && index.ByRegIp.TryGetValue(regIp, out var ipPeers))
        {
            foreach (var peer in ipPeers)
            {
                if (peer.Uid != account.Uid) related.Add(peer.Uid);
            }

            regBurstPeers = account.CreatedAt > 0
                ? ipPeers.Count(p => p.CreatedAt > 0 && Math.Abs(p.CreatedAt - account.CreatedAt) <= windowSeconds)
                : 1;

            var ipThreshold = Math.Max(2, option.IpBurstThreshold);
            if (regBurstPeers >= 8)
                factors.Add(new RiskFactorItem("reg_ip_mass_burst", 45, $"同注册 IP ({regIp}) {option.IpBurstWindowMinutes} 分钟内密集注册 {regBurstPeers} 个号"));
            else if (regBurstPeers >= 5)
                factors.Add(new RiskFactorItem("reg_ip_burst_high", 34, $"同注册 IP ({regIp}) {option.IpBurstWindowMinutes} 分钟内注册 {regBurstPeers} 个号"));
            else if (regBurstPeers >= ipThreshold)
                factors.Add(new RiskFactorItem("reg_ip_burst", 20, $"同注册 IP ({regIp}) {option.IpBurstWindowMinutes} 分钟内注册 {regBurstPeers} 个号"));

            if (ipPeers.Count >= 6 && regBurstPeers < ipThreshold)
                factors.Add(new RiskFactorItem("reg_ip_accumulated", 15, $"同注册 IP ({regIp}) 累计注册 {ipPeers.Count} 个号"));

            var subnet = ExtractSubnet(regIp);
            if (subnet != null && index.ByRegSubnet.TryGetValue(subnet, out var subPeers))
            {
                var distinctIps = subPeers.Select(p => NormalizeNonLoopbackIp(p.RegistrationIp)).Distinct().Count();
                var subBurst = account.CreatedAt > 0
                    ? subPeers.Count(p => p.CreatedAt > 0 && Math.Abs(p.CreatedAt - account.CreatedAt) <= 1800)
                    : 0;
                if (distinctIps >= 2 && subBurst >= 5)
                    factors.Add(new RiskFactorItem("subnet_burst", 20, $"同网段 ({subnet}) 30 分钟内跨 {distinctIps} 个 IP 注册 {subBurst} 个号"));
            }
        }

        // 3. Sequential / templated batch usernames & disposable email patterns
        var namePatternPeers = 1;
        var stem = ExtractSequentialStem(account.Username);
        if (stem != null && index.ByNameStem.TryGetValue(stem, out var stemPeers) && stemPeers.Count >= 3)
        {
            var clusteredStem = account.CreatedAt > 0
                ? stemPeers.Where(p => p.CreatedAt > 0 && Math.Abs(p.CreatedAt - account.CreatedAt) <= 86400).ToList()
                : stemPeers;
            var effectivePeers = clusteredStem.Count >= 3 ? clusteredStem : (stemPeers.Count >= 5 ? stemPeers : []);
            if (effectivePeers.Count >= 3)
            {
                namePatternPeers = effectivePeers.Count;
                foreach (var peer in effectivePeers)
                {
                    if (peer.Uid != account.Uid) related.Add(peer.Uid);
                }

                factors.Add(new RiskFactorItem(
                    effectivePeers.Count >= 5 ? "sequential_name_batch" : "sequential_name",
                    effectivePeers.Count >= 5 ? 24 : 16,
                    $"账号名前缀 \"{stem}*\" 连号/模板聚簇 ({effectivePeers.Count} 个号)"));
            }
        }

        var email = account.NormalizedEmail ?? AccountData.NormalizeEmail(account.Email);
        var domain = ExtractEmailDomain(email);
        if (domain != null)
        {
            if (DisposableMailDomains.Contains(domain))
            {
                factors.Add(new RiskFactorItem("disposable_email", 18, $"使用临时/别名邮箱域名 ({domain})"));
            }
            else if (HasPlusAlias(email))
            {
                factors.Add(new RiskFactorItem("email_plus_alias", 14, "邮箱使用 + 号子别名批量投递格式"));
            }
            else if (index.ByCustomEmailDomain.TryGetValue(domain, out var domPeers) && domPeers.Count >= 5)
            {
                var recentDom = account.CreatedAt > 0
                    ? domPeers.Count(p => p.CreatedAt > 0 && Math.Abs(p.CreatedAt - account.CreatedAt) <= 86400)
                    : domPeers.Count;
                if (recentDom >= 5)
                    factors.Add(new RiskFactorItem("custom_domain_cluster", 14, $"非主流邮箱后缀 @{domain} 24 小时内扎堆注册 {recentDom} 个号"));
            }
        }

        // 4. Reseller finished-account farming & account handover lifecycle
        var repeated = earlyBatch && preparedOnDevice >= Math.Max(3, devThreshold);
        var handover = false;
        if (repeated)
            factors.Add(new RiskFactorItem("repeated_preparation", 35, $"同设备 {preparedOnDevice} 个同期新号都在注册后 20 分钟内请求批量指令"));
        if (row != null)
        {
            if (earlyBatch)
                factors.Add(new RiskFactorItem("early_batch", 12, $"注册后 20 分钟内请求过批量指令（累计 {row.BatchCommands} 次）"));

            var publicSubnets = (account.KnownIpAddresses ?? [])
                .Select(NormalizeNonLoopbackIp)
                .OfType<string>()
                .Where(IsPublicEgress)
                .Select(ExtractSubnet)
                .Where(s => s != null)
                .Distinct(StringComparer.Ordinal)
                .Count();
            var deviceCount = GetDeviceKeys(account).Count;
            var now = Extensions.GetUnixSec();
            handover = repeated && deviceCount >= 2 && publicSubnets >= 2 && row.PasswordChanges > 0 &&
                row.LastPasswordChangeAt > row.FirstBatchCommandAt &&
                row.LastPasswordChangeAt <= now &&
                now - row.FirstBatchCommandAt <= 7 * 86400L;

            if (deviceCount >= 2 && publicSubnets >= 2 &&
                (row.BatchCommands > 0 || maxDevicePeers >= 3 || regBurstPeers >= 3))
            {
                factors.Add(new RiskFactorItem("handover_transfer", 18, $"存在制号/同源特征且跨 {deviceCount} 台设备、{publicSubnets} 个网段切换（疑似转手交割）"));
            }

            if (row.PasswordChanges > 0 && account.CreatedAt > 0 &&
                row.LastPasswordChangeAt > account.CreatedAt + 120 &&
                (deviceCount >= 2 || publicSubnets >= 2))
            {
                factors.Add(new RiskFactorItem("handover_password_change", 12, "有密码变更记录，同时出现多个设备或网段"));
            }

            if (row.FailedLogins >= 10)
                factors.Add(new RiskFactorItem("failed_logins_high", 18, $"累计密码错误 {row.FailedLogins} 次"));
            else if (row.FailedLogins >= 5)
                factors.Add(new RiskFactorItem("failed_logins", 10, $"累计密码错误 {row.FailedLogins} 次"));
        }

        if (account.LastSeenAt > 0 && GetDeviceKeys(account).Count == 0 && account.WebsiteBindingOwner == null)
        {
            factors.Add(new RiskFactorItem("missing_device_fp", 8, "已有登录活动但未上报任何有效客户端设备指纹"));
        }

        if (manualState == AccountRiskData.StateWatched)
        {
            factors.Add(new RiskFactorItem("manual_watch", 15, "管理员标记为重点观察"));
        }

        // Scores rank investigations. Corroborated stages unlock higher auto-enforcement ceilings, while open R1-R4
        // cases also surface high/medium risk scores so registration bursts and multi-account farms are visible early.
        var stage = handover ? "handover" : repeated ? "repeated" : earlyBatch ? "preparation" : "context";
        var scoreLimit = handover ? 100 : repeated ? 84 : earlyBatch ? 64 : 34;
        var caseFloor = GetOpenCaseScoreFloor(account);
        var whitelisted = IsAccountWhitelisted(account.Uid);
        var rawScore = Math.Max(Math.Clamp(factors.Sum(f => f.Points), 0, scoreLimit), caseFloor);
        var score = whitelisted ? 0 : rawScore;
        var level = whitelisted
            ? "whitelisted"
            : score >= 85
                ? "critical"
                : score >= 65
                    ? "high"
                    : score >= 35
                        ? "medium"
                        : "low";

        if (row != null && (row.LastScore != score || !string.Equals(row.LastLevel, level, StringComparison.Ordinal)))
        {
            row.LastScore = score;
            row.LastLevel = level;
            PersistRow(row, false);
        }

        return new RiskEvaluation(
            account.Uid,
            score,
            level,
            whitelisted ? AccountRiskData.StateWhitelisted : manualState,
            manualNote,
            !whitelisted && (row?.BatchRestricted ?? false),
            row?.LastAutoAction ?? "",
            row?.LastAutoActionAt ?? 0,
            row?.TotalCommands ?? 0,
            row?.BatchCommands ?? 0,
            row?.FailedLogins ?? 0,
            row?.PasswordChanges ?? 0,
            stage,
            preparedOnDevice,
            maxDevicePeers,
            regBurstPeers,
            namePatternPeers,
            preparationDeviceKey,
            related.Order().Take(60).ToList(),
            factors.OrderByDescending(f => f.Points).ToList());
    }

    private static bool HasEarlyBatch(AccountData account, AccountRiskData? row) =>
        account.CreatedAt > 0 && row is { BatchCommands: > 0 } &&
        row.FirstBatchCommandAt >= account.CreatedAt && row.FirstBatchCommandAt - account.CreatedAt <= 1200;

    public static List<RiskClusterInfo> BuildClusters(ClusterIndex index, IReadOnlyDictionary<int, RiskEvaluation> evaluations)
    {
        var clusters = new List<RiskClusterInfo>();

        foreach (var (deviceKey, peers) in index.ByDeviceKey)
        {
            if (peers.Count < 2) continue;
            var rawDevice = index.ReadableDeviceByKey.GetValueOrDefault(deviceKey, "");
            var label = string.IsNullOrEmpty(rawDevice)
                ? $"设备哈希 {ShortKey(deviceKey)}"
                : $"设备 {MaskMiddle(rawDevice, 18)}";
            clusters.Add(CreateCluster($"dev:{ShortKey(deviceKey)}", "device", label, rawDevice, deviceKey, peers, evaluations));
        }

        foreach (var (regIp, peers) in index.ByRegIp)
        {
            if (peers.Count < 2) continue;
            var ipKey = AccountBanHelper.CreateIpIdentityKey(regIp) ?? "";
            clusters.Add(CreateCluster($"ip:{regIp}", "reg_ip", $"注册 IP {regIp}", regIp, ipKey, peers, evaluations));
        }

        foreach (var (subnet, peers) in index.ByRegSubnet)
        {
            var distinctIps = peers.Select(p => NormalizeNonLoopbackIp(p.RegistrationIp)).Distinct().Count();
            if (peers.Count < 4 || distinctIps < 2) continue;
            clusters.Add(CreateCluster($"sub:{subnet}", "subnet", $"注册网段 {subnet}", subnet, "", peers, evaluations));
        }

        foreach (var (stem, peers) in index.ByNameStem)
        {
            if (peers.Count < 3) continue;
            clusters.Add(CreateCluster($"name:{stem.ToLowerInvariant()}", "name_batch", $"连号前缀 {stem}*", stem, "", peers, evaluations));
        }

        return clusters
            .OrderByDescending(c => c.MaxScore)
            .ThenByDescending(c => c.AccountCount)
            .Take(100)
            .ToList();
    }

    private static RiskClusterInfo CreateCluster(string id, string kind, string label, string rawValue, string identityKey,
        List<AccountData> peers, IReadOnlyDictionary<int, RiskEvaluation> evaluations)
    {
        var uids = peers.Select(p => p.Uid).Distinct().Order().ToList();
        var maxScore = uids.Select(u => evaluations.TryGetValue(u, out var ev) ? ev.Score : 0).DefaultIfEmpty(0).Max();
        var bannedCount = peers.Count(p => p.GetBanStatus().IsActive);
        var createdTimes = peers.Where(p => p.CreatedAt > 0).Select(p => p.CreatedAt).ToList();
        return new RiskClusterInfo(
            id,
            kind,
            label,
            rawValue,
            identityKey,
            uids.Count,
            bannedCount,
            maxScore,
            createdTimes.Count > 0 ? createdTimes.Min() : 0,
            createdTimes.Count > 0 ? createdTimes.Max() : 0,
            uids);
    }

    public static RiskEvaluation RecordRegistration(AccountData account, string? userAgent = null,
        IEnumerable<string>? identityKeys = null)
    {
        var row = GetOrCreateRow(account.Uid, out var isNew);
        if (!string.IsNullOrWhiteSpace(userAgent))
            row.RegistrationUserAgent = Truncate(userAgent.Trim(), 160);
        row.UpdatedAt = Extensions.GetUnixSec();
        PersistRow(row, isNew);

        var (ip, devKey, devLabel) = ExtractSignalIdentity(account, identityKeys);
        RecordAuthEvent("http_register", account.Uid, account.Username ?? "", ip, devKey, devLabel, true, "success",
            row.RegistrationUserAgent);
        return EvaluateAndEnforce(account, "registration");
    }

    public static RiskEvaluation RecordLoginSuccess(AccountData account, bool isConsole = false,
        string? sourceOverride = null, IEnumerable<string>? identityKeys = null, string? clientPlatform = null)
    {
        var row = GetOrCreateRow(account.Uid, out var isNew);
        var now = Extensions.GetUnixSec();
        var source = sourceOverride ?? (isConsole ? "console_login" : "game_login");
        if (isConsole) row.ConsoleLogins++;
        if (source == "game_login")
        {
            row.GameLogins++;
            row.LastGameLoginAt = now;
        }
        if (!string.IsNullOrWhiteSpace(clientPlatform))
            row.LastClientPlatform = Truncate(clientPlatform.Trim(), 48);
        row.UpdatedAt = now;
        PersistRow(row, isNew);

        var (ip, devKey, devLabel) = ExtractSignalIdentity(account, identityKeys);
        RecordAuthEvent(source, account.Uid, account.Username ?? "", ip, devKey,
            string.IsNullOrWhiteSpace(clientPlatform) ? devLabel : $"{clientPlatform} · {devLabel}".Trim(' ', '·'),
            true, "success", "");
        return EvaluateAndEnforce(account, source);
    }

    public static void RecordLoginFailure(AccountData? account, string? ipOverride = null, string source = "http_login")
    {
        var now = Extensions.GetUnixSec();
        if (account != null && account.Uid > 0 && !account.IsDeleting && !DatabaseHelper.IsUidDeleted(account.Uid))
        {
            var row = GetOrCreateRow(account.Uid, out var isNew);
            row.FailedLogins++;
            row.LastFailedLoginAt = now;
            row.UpdatedAt = now;
            PersistRow(row, isNew);
        }

        var ip = ipOverride ?? account?.LastIp ?? "";
        RecordAuthEvent(source, account?.Uid ?? 0, account?.Username ?? "", ip, "", "", false, "failed", "invalid_credentials");
    }

    public static RiskEvaluation RecordPasswordChange(AccountData account, string? ipOverride = null)
    {
        var row = GetOrCreateRow(account.Uid, out var isNew);
        var now = Extensions.GetUnixSec();
        row.PasswordChanges++;
        row.LastPasswordChangeAt = now;
        row.UpdatedAt = now;
        PersistRow(row, isNew);

        RecordAuthEvent("web_password", account.Uid, account.Username ?? "", ipOverride ?? account.LastIp ?? "", "", "",
            true, "success", "password_changed");
        return EvaluateAndEnforce(account, "password_change");
    }

    public static bool TryAuthorizeAndRecordCommand(int uid, string commandName, IReadOnlyList<string> args,
        out string denyMessage)
    {
        denyMessage = "";
        if (uid <= 0) return true;

        var account = AccountData.GetAccountByUid(uid);
        if (account == null) return true;

        var option = ConfigManager.Config.ServerOption.Auth.RiskControl;
        var isBatch = IsBatchFarmingCommand(commandName, args);
        var row = GetOrCreateRow(uid, out var isNew);
        var now = Extensions.GetUnixSec();

        // Count attempts before deciding whether the triggering command may grant anything.
        lock (row)
        {
            row.TotalCommands++;
            if (isBatch)
            {
                row.BatchCommands++;
                if (row.FirstBatchCommandAt <= 0) row.FirstBatchCommandAt = now;
                row.LastBatchCommandAt = now;
            }
            row.UpdatedAt = now;
            PersistRow(row, isNew);
        }

        if (option.Enabled && isBatch && !IsAccountWhitelisted(uid) && !IsExemptRole(account))
        {
            var (ip, devKey, devLabel) = ExtractSignalIdentity(account, null);
            RecordAuthEvent("batch_command", uid, account.Username ?? "", ip, devKey, devLabel, true, "attempt", commandName);
            var evaluation = EvaluateAndEnforce(account, "batch_command");
            if (evaluation.BatchRestricted || account.GetBanStatus().IsActive)
            {
                denyMessage = "当前账号触发批量异常风控，已限制一键批量指令；如需申诉或解除请联系服主。 / Batch command restricted by risk control.";
                return false;
            }
        }
        return true;
    }

    public static RiskEvaluation EvaluateAndEnforce(AccountData account, string trigger)
    {
        var option = ConfigManager.Config.ServerOption.Auth.RiskControl;
        var index = BuildClusterIndex();
        var evaluation = EvaluateAccount(account, index);
        if (!option.Enabled || evaluation.ManualState == AccountRiskData.StateWhitelisted || IsExemptRole(account))
            return evaluation;

        var row = GetOrCreateRow(account.Uid, out var isNew);
        var now = Extensions.GetUnixSec();
        var topFactors = string.Join("；", evaluation.Factors.Take(3).Select(f => $"{f.Detail}(+{f.Points})"));

        if (option.AutoRestrictBatchCommands && (evaluation.EvidenceStage is "repeated" or "handover") &&
            evaluation.Score >= option.RestrictBatchScore && !row.BatchRestricted)
        {
            row.BatchRestricted = true;
            row.LastAutoAction = "auto_restrict";
            row.LastAutoActionAt = now;
            row.UpdatedAt = now;
            PersistRow(row, isNew);
            isNew = false;

            AppendAudit(account.Uid, account.Username ?? "", evaluation.Score, "auto_restrict", "auto",
                $"触发批量指令限制（{trigger}）：{topFactors}");
            Logger.Info($"Auto-restricted batch commands for uid={account.Uid} score={evaluation.Score} trigger={trigger}");
        }

        if (option.AutoBanEnabled && evaluation.EvidenceStage == "handover" &&
            evaluation.Score >= option.AutoBanScore && !account.GetBanStatus().IsActive &&
            (row.LastAutoAction != "auto_ban" || row.LastAutoActionAt < row.LastPasswordChangeAt))
        {
            var expireAt = ResolveAutoBanExpireAt(option.AutoBanDuration, now);
            account.Ban($"风控自动封禁（风险指数 {evaluation.Score}）", expireAt);
            row.BatchRestricted = true;
            row.LastAutoAction = "auto_ban";
            row.LastAutoActionAt = now;
            row.UpdatedAt = now;
            PersistRow(row, isNew);
            isNew = false;

            AppendAudit(account.Uid, account.Username ?? "", evaluation.Score, "auto_ban", "auto",
                $"达到高危阈值自动封号（{trigger}）：{topFactors}");
            Logger.Warn($"Auto-banned uid={account.Uid} score={evaluation.Score} trigger={trigger}");

            if (option.AutoBlockDeviceOnCritical && DatabaseHelper.Instance != null &&
                evaluation.PreparationDeviceKey is { } key && index.ByDeviceKey.TryGetValue(key, out var members) &&
                members.Count >= 8 && index.ReadableDeviceByKey.TryGetValue(key, out var deviceId) &&
                members.All(a => a.GetBanStatus().IsActive && !IsExemptRole(a) &&
                    TryGetRow(a.Uid)?.ManualState != AccountRiskData.StateWhitelisted))
            {
                try
                {
                    IdentityBlockHelper.Block("device", deviceId,
                        $"风控自动封锁高危多开设备（关联 {members.Count} 号）", expireAt);
                    AppendAudit(account.Uid, account.Username ?? "", evaluation.Score, "auto_device_block", "auto",
                        $"自动封锁母机设备（关联 {members.Count} 个账号）");
                }
                catch
                {
                    // Ignore if already blocked or invalid.
                }
            }
        }
        else if (isNew)
        {
            PersistRow(row, true);
        }

        return EvaluateAccount(account, index);
    }

    public static RiskEvaluation SetManualState(AccountData account, int manualState, string? note, bool liftBan = false)
    {
        manualState = manualState switch
        {
            AccountRiskData.StateWhitelisted => AccountRiskData.StateWhitelisted,
            AccountRiskData.StateWatched => AccountRiskData.StateWatched,
            _ => AccountRiskData.StateAuto
        };

        var row = GetOrCreateRow(account.Uid, out var isNew);
        var now = Extensions.GetUnixSec();
        row.ManualState = manualState;
        if (note != null) row.ManualNote = Truncate(note.Trim(), 240);
        if (manualState == AccountRiskData.StateWhitelisted)
        {
            row.BatchRestricted = false;
            if (liftBan && account.GetBanStatus().IsActive)
                account.ClearBan();
        }

        row.UpdatedAt = now;
        PersistRow(row, isNew);
        SyncAccountAllowlistFromManualState(account, manualState, row.ManualNote);

        var eval = EvaluateAccount(account);
        var actionName = manualState == AccountRiskData.StateWhitelisted
            ? "manual_whitelist"
            : manualState == AccountRiskData.StateWatched
                ? "manual_watch"
                : "manual_reset";
        AppendAudit(account.Uid, account.Username ?? "", eval.Score, actionName, "admin",
            string.IsNullOrWhiteSpace(row.ManualNote) ? $"状态调整为 {actionName}" : row.ManualNote);
        return eval;
    }

    public static RiskEvaluation LiftRestrictions(AccountData account, bool unban)
    {
        var row = GetOrCreateRow(account.Uid, out var isNew);
        row.BatchRestricted = false;
        row.FailedLogins = 0;
        row.UpdatedAt = Extensions.GetUnixSec();
        PersistRow(row, isNew);

        if (unban && account.GetBanStatus().IsActive)
            account.ClearBan();

        var eval = EvaluateAccount(account);
        AppendAudit(account.Uid, account.Username ?? "", eval.Score, "manual_unrestrict", "admin",
            unban ? "人工解除指令限制并解封账号" : "人工解除批量指令限制");
        return eval;
    }

    public static void RecordAdminAudit(int targetUid, string username, int score, string action, string summary)
    {
        AppendAudit(targetUid, username, score, action, "admin", summary);
    }

    private static bool IsExemptRole(AccountData account)
    {
        var role = account.GetRole();
        return string.Equals(role, CommandRoles.Administrator, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(role, CommandRoles.Developer, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsBatchFarmingCommand(string commandName, IReadOnlyList<string> args)
    {
        if (string.Equals(commandName, "giveall", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(commandName, "unlockall", StringComparison.OrdinalIgnoreCase))
            return true;

        if (string.Equals(commandName, "avatar", StringComparison.OrdinalIgnoreCase) &&
            args.Any(a => a == "-1"))
            return true;

        if (string.Equals(commandName, "relic", StringComparison.OrdinalIgnoreCase) &&
            args.Any(a => a.StartsWith("x", StringComparison.OrdinalIgnoreCase) &&
                          int.TryParse(a.AsSpan(1), out var count) && count >= 10))
            return true;

        return false;
    }

    private static long ResolveAutoBanExpireAt(string? duration, long now)
    {
        var trimmed = (duration ?? "").Trim();
        if (trimmed.Length == 0 || trimmed == "0" ||
            string.Equals(trimmed, "permanent", StringComparison.OrdinalIgnoreCase))
            return 0;

        if (DurationParser.TryParseSeconds(trimmed, out var seconds) && seconds > 0)
            return now + seconds;

        return now + 7 * 86400L;
    }

    private static AccountRiskData GetOrCreateRow(int uid, out bool isNew)
    {
        lock (SyncRoot)
        {
            if (Rows.TryGetValue(uid, out var existing))
            {
                isNew = false;
                return existing;
            }

            var created = new AccountRiskData
            {
                Uid = uid,
                UpdatedAt = Extensions.GetUnixSec()
            };
            Rows[uid] = created;
            isNew = true;
            return created;
        }
    }

    private static void PersistRow(AccountRiskData row, bool isNew)
    {
        if (DatabaseHelper.Instance == null) return;
        try
        {
            if (isNew)
                DatabaseHelper.SaveInstance(row);
            else
                DatabaseHelper.SaveDatabaseType(row);
        }
        catch
        {
            // Keep risk telemetry non-fatal if database is shutting down or uninitialized.
        }
    }

    private static void AppendAudit(int targetUid, string username, int score, string action, string source, string summary)
    {
        lock (SyncRoot)
        {
            var id = _nextAuditId;
            _nextAuditId = checked(_nextAuditId - 1);
            var entry = new RiskAuditData
            {
                Uid = id,
                TargetUid = targetUid,
                Username = Truncate(username, 64),
                Score = score,
                Action = Truncate(action, 40),
                Source = Truncate(source, 24),
                Summary = Truncate(summary, 300),
                CreatedAt = Extensions.GetUnixSec()
            };

            Audits.Insert(0, entry);
            if (DatabaseHelper.Instance != null)
            {
                try { DatabaseHelper.SaveInstance(entry); }
                catch { /* non-fatal */ }
            }

            while (Audits.Count > MaxAuditEntries)
            {
                var oldest = Audits[^1];
                Audits.RemoveAt(Audits.Count - 1);
                try { DatabaseHelper.Instance?.DeleteInstance(oldest); }
                catch { /* non-fatal */ }
            }
        }
    }

    private static HashSet<string> GetDeviceKeys(AccountData account)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var parsed in AccountBanHelper.ParseIdentityKeys(account.KnownIdentityKeys))
        {
            if (parsed.StartsWith("device:", StringComparison.Ordinal))
                keys.Add(parsed);
        }

        foreach (var raw in account.KnownDeviceIds ?? [])
        {
            var key = AccountBanHelper.CreateDeviceIdentityKey(raw);
            if (!string.IsNullOrEmpty(key))
                keys.Add(key);
        }

        return keys;
    }

    // Local, shared, documentation and other special-use prefixes give no handover evidence.
    private static readonly IPNetwork[] NonPublicPrefixes = [
        IPNetwork.Parse("0.0.0.0/8"), IPNetwork.Parse("10.0.0.0/8"), IPNetwork.Parse("100.64.0.0/10"),
        IPNetwork.Parse("127.0.0.0/8"), IPNetwork.Parse("169.254.0.0/16"), IPNetwork.Parse("172.16.0.0/12"),
        IPNetwork.Parse("192.0.0.0/24"), IPNetwork.Parse("192.0.2.0/24"), IPNetwork.Parse("192.168.0.0/16"),
        IPNetwork.Parse("198.18.0.0/15"), IPNetwork.Parse("198.51.100.0/24"), IPNetwork.Parse("203.0.113.0/24"),
        IPNetwork.Parse("224.0.0.0/4"), IPNetwork.Parse("240.0.0.0/4"), IPNetwork.Parse("2001:db8::/32"),
        IPNetwork.Parse("3fff::/20")
    ];
    private static readonly IPNetwork GlobalUnicastV6 = IPNetwork.Parse("2000::/3");

    private static bool IsPublicEgress(string normalizedIp) =>
        IPAddress.TryParse(normalizedIp, out var address) &&
        (address.AddressFamily == AddressFamily.InterNetwork || GlobalUnicastV6.Contains(address)) &&
        !NonPublicPrefixes.Any(prefix => prefix.Contains(address));

    private static string? NormalizeNonLoopbackIp(string? ip)
    {
        var normalized = AccountBanHelper.NormalizeIpAddress(ip);
        if (string.IsNullOrEmpty(normalized) || !IPAddress.TryParse(normalized, out var parsed))
            return null;

        if (IPAddress.IsLoopback(parsed))
            return null;

        return normalized;
    }

    private static string? ExtractSubnet(string normalizedIp)
    {
        if (!IPAddress.TryParse(normalizedIp, out var parsed))
            return null;

        if (parsed.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = parsed.GetAddressBytes();
            return $"{bytes[0]}.{bytes[1]}.{bytes[2]}.0/24";
        }

        if (parsed.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var bytes = parsed.GetAddressBytes();
            return $"{bytes[0]:x2}{bytes[1]:x2}:{bytes[2]:x2}{bytes[3]:x2}:{bytes[4]:x2}{bytes[5]:x2}:{bytes[6]:x2}{bytes[7]:x2}::/64";
        }

        return null;
    }

    private static string? ExtractSequentialStem(string? username)
    {
        if (string.IsNullOrWhiteSpace(username)) return null;
        var trimmed = username.Trim();
        if (trimmed.StartsWith("os_", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("fixture", StringComparison.OrdinalIgnoreCase))
            return null;

        var end = trimmed.Length;
        while (end > 0 && char.IsAsciiDigit(trimmed[end - 1]))
            end--;

        var digitLen = trimmed.Length - end;
        if (digitLen < 1 || end < 3) return null;

        var stem = trimmed[..end].TrimEnd('_', '-', '.');
        return stem.Length >= 3 ? stem.ToLowerInvariant() : null;
    }

    private static string? ExtractEmailDomain(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return null;
        var at = email.LastIndexOf('@');
        if (at <= 0 || at >= email.Length - 1) return null;
        return email[(at + 1)..].Trim().ToLowerInvariant();
    }

    private static bool HasPlusAlias(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return false;
        var at = email.IndexOf('@');
        return at > 1 && email[..at].Contains('+', StringComparison.Ordinal);
    }

    private static string ShortKey(string key)
    {
        var colon = key.IndexOf(':');
        var raw = colon >= 0 ? key[(colon + 1)..] : key;
        return raw.Length <= 10 ? raw : raw[..10];
    }

    private static string MaskMiddle(string text, int maxLen)
    {
        if (text.Length <= maxLen) return text;
        return $"{text[..10]}…{text[^4..]}";
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
