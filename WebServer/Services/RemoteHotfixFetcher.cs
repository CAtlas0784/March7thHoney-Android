using Google.Protobuf;
using March7thHoney.Configuration;
using March7thHoney.Internationalization;
using March7thHoney.Proto;
using March7thHoney.Util;
using March7thHoney.WebServer.Request;

namespace March7thHoney.WebServer.Services;

public delegate ValueTask<(int StatusCode, string? Body)> RemoteHttpGetDelegate(
    string url, TimeSpan timeout, CancellationToken cancellationToken);

/// <summary>
///     Fetches official hotfix URLs with per-version-group TTL caching, single-flight deduplication and
///     per-upstream exponential failure backoff so client login spikes never flood official dispatch endpoints
///     or stall <c>/query_gateway</c> when an upstream host rate-limits or times out.
/// </summary>
public sealed class RemoteHotfixFetcher
{
    private static readonly string[] VersionBranches =
        ["PREbeta", "BETA", "PROD", "DEV", "PRE", "GM", "CECREATION"];

    private static readonly string[] VersionPlatforms = ["Win", "Android", "iOS"];

    private static readonly Logger Logger = new("GatewayServer");

    public static readonly TimeSpan DefaultSuccessTtl = TimeSpan.FromHours(1);

    public static readonly TimeSpan[] DefaultFailureBackoffSteps =
    [
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromMinutes(30),
        TimeSpan.FromHours(1)
    ];

    public static readonly TimeSpan DefaultUpstreamRequestTimeout = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan DefaultColdStartWaitTimeout = TimeSpan.FromSeconds(3.5);

    public static RemoteHotfixFetcher Default { get; set; } = new();

    private readonly object _gate = new();
    private readonly Dictionary<string, VersionCacheEntry> _versionEntries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, UpstreamBackoffState> _upstreamBackoffs = new(StringComparer.OrdinalIgnoreCase);

    private readonly RemoteHttpGetDelegate _httpGet;
    private readonly Func<DateTimeOffset> _utcNow;
    private readonly Func<IEnumerable<string>, DownloadUrlConfig, int> _persistHotfix;
    private readonly TimeSpan _successTtl;
    private readonly IReadOnlyList<TimeSpan> _failureBackoffSteps;
    private readonly TimeSpan _upstreamRequestTimeout;
    private readonly TimeSpan _coldStartWaitTimeout;

    public RemoteHotfixFetcher(
        RemoteHttpGetDelegate? httpGet = null,
        Func<DateTimeOffset>? utcNow = null,
        Func<IEnumerable<string>, DownloadUrlConfig, int>? persistHotfix = null,
        TimeSpan? successTtl = null,
        IReadOnlyList<TimeSpan>? failureBackoffSteps = null,
        TimeSpan? upstreamRequestTimeout = null,
        TimeSpan? coldStartWaitTimeout = null)
    {
        _httpGet = httpGet ?? HttpNetwork.SendGetRequest;
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        _persistHotfix = persistHotfix ?? ConfigManager.UpdateHotfixData;
        _successTtl = successTtl ?? DefaultSuccessTtl;
        _failureBackoffSteps = failureBackoffSteps is { Count: > 0 } ? failureBackoffSteps : DefaultFailureBackoffSteps;
        _upstreamRequestTimeout = upstreamRequestTimeout ?? DefaultUpstreamRequestTimeout;
        _coldStartWaitTimeout = coldStartWaitTimeout ?? DefaultColdStartWaitTimeout;
    }

    /// <summary>
    ///     Schedule a non-blocking single-flight background refresh when the cached remote hotfix is stale
    ///     and the upstream route group is not in failure cooldown. Used when local <c>Hotfix.json</c> already
    ///     has usable URLs so <c>/query_gateway</c> responds immediately.
    /// </summary>
    public void TriggerBackgroundRefreshIfNeeded(GateWayRequest req, CancellationToken applicationStopping)
    {
        if (applicationStopping.IsCancellationRequested)
            return;

        if (!TryParseVersion(req.version, out var region, out var branch, out var platform, out var number))
            return;

        var versionGroupKey = BuildVersionGroupKey(region, branch, number);
        var upstreamGroupKey = GetUpstreamGroupKey(region, branch);
        var canonicalVersion = $"{region}{branch}{platform}{number}";

        TaskCompletionSource<DownloadUrlConfig?>? ownedTcs = null;
        lock (_gate)
        {
            var now = _utcNow();
            var entry = GetOrCreateEntry(versionGroupKey);
            if (entry.InFlight != null || entry.ExpiresAt > now)
                return;

            if (IsUpstreamBlockedLocked(upstreamGroupKey, now))
                return;

            ownedTcs = new TaskCompletionSource<DownloadUrlConfig?>(TaskCreationOptions.RunContinuationsAsynchronously);
            entry.InFlight = ownedTcs.Task;
        }

        _ = RunSingleFlightAsync(req, canonicalVersion, versionGroupKey, upstreamGroupKey, ownedTcs, applicationStopping);
    }

    /// <summary>
    ///     Fetch remote hotfix URLs for a cold-start version missing from local <c>Hotfix.json</c>. Concurrent
    ///     callers share a single upstream fetch and bound their wait time below the game client's HTTP timeout.
    /// </summary>
    public async Task<DownloadUrlConfig?> FetchForColdStartAsync(
        GateWayRequest req,
        CancellationToken requestAborted,
        CancellationToken applicationStopping)
    {
        if (applicationStopping.IsCancellationRequested)
            return null;

        if (!TryParseVersion(req.version, out var region, out var branch, out var platform, out var number))
            return null;

        var versionGroupKey = BuildVersionGroupKey(region, branch, number);
        var upstreamGroupKey = GetUpstreamGroupKey(region, branch);
        var canonicalVersion = $"{region}{branch}{platform}{number}";

        Task<DownloadUrlConfig?> inFlight;
        TaskCompletionSource<DownloadUrlConfig?>? ownedTcs = null;

        lock (_gate)
        {
            var now = _utcNow();
            var entry = GetOrCreateEntry(versionGroupKey);

            if (entry.CachedUrls != null && entry.ExpiresAt > now)
                return CloneUrls(entry.CachedUrls);

            if (entry.InFlight != null)
            {
                inFlight = entry.InFlight;
            }
            else if (IsUpstreamBlockedLocked(upstreamGroupKey, now))
            {
                return null;
            }
            else
            {
                ownedTcs = new TaskCompletionSource<DownloadUrlConfig?>(TaskCreationOptions.RunContinuationsAsynchronously);
                entry.InFlight = ownedTcs.Task;
                inFlight = ownedTcs.Task;
            }
        }

        if (ownedTcs != null)
            _ = RunSingleFlightAsync(req, canonicalVersion, versionGroupKey, upstreamGroupKey, ownedTcs, applicationStopping);

        try
        {
            var result = await inFlight.WaitAsync(_coldStartWaitTimeout, requestAborted);
            return result != null ? CloneUrls(result) : null;
        }
        catch (TimeoutException)
        {
            return null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    public void ClearBackoff()
    {
        lock (_gate)
        {
            _upstreamBackoffs.Clear();
        }
    }

    public void NotifyLocalHotfixUpdated(IEnumerable<string> versions)
    {
        lock (_gate)
        {
            var expiresAt = _utcNow() + _successTtl;
            foreach (var version in versions)
            {
                if (!TryParseVersion(version, out var region, out var branch, out _, out var number))
                    continue;

                var entry = GetOrCreateEntry(BuildVersionGroupKey(region, branch, number));
                entry.CachedUrls = null;
                entry.ExpiresAt = expiresAt;
            }
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _versionEntries.Clear();
            _upstreamBackoffs.Clear();
        }
    }

    /// <summary>
    ///     Await all currently running single-flight tasks. Intended for clean teardown and deterministic tests.
    /// </summary>
    public async Task WaitForInFlightAsync(CancellationToken cancellationToken = default)
    {
        while (true)
        {
            List<Task> tasks;
            lock (_gate)
            {
                tasks = _versionEntries.Values
                    .Where(e => e.InFlight != null)
                    .Select(e => (Task)e.InFlight!)
                    .ToList();
            }

            if (tasks.Count == 0)
                return;

            await Task.WhenAll(tasks).WaitAsync(cancellationToken);
        }
    }

    private async Task RunSingleFlightAsync(
        GateWayRequest req,
        string canonicalVersion,
        string versionGroupKey,
        string upstreamGroupKey,
        TaskCompletionSource<DownloadUrlConfig?> tcs,
        CancellationToken applicationStopping)
    {
        DownloadUrlConfig? result = null;
        try
        {
            var remoteGateServer = await FetchRemoteHotfixForVersionAsync(req, canonicalVersion, applicationStopping);
            if (remoteGateServer != null)
            {
                result = ToDownloadUrlConfig(remoteGateServer);
                PersistHotfixForPlatforms(canonicalVersion, result);

                lock (_gate)
                {
                    var now = _utcNow();
                    var entry = GetOrCreateEntry(versionGroupKey);
                    entry.CachedUrls = CloneUrls(result);
                    entry.ExpiresAt = now + _successTtl;

                    if (_upstreamBackoffs.TryGetValue(upstreamGroupKey, out var backoff))
                    {
                        backoff.ConsecutiveFailures = 0;
                        backoff.BlockedUntil = DateTimeOffset.MinValue;
                    }
                }

                // For BETA builds, trigger a separate non-blocking peer-region refresh through the same
                // TTL, single-flight and circuit-breaker path so a peer outage never blocks the caller.
                var peerVersion = GetPeerRegionVersion(canonicalVersion);
                if (peerVersion != null && !applicationStopping.IsCancellationRequested)
                {
                    TriggerBackgroundRefreshIfNeeded(CloneRequestWithVersion(req, peerVersion), applicationStopping);
                }
            }
            else if (!applicationStopping.IsCancellationRequested)
            {
                RecordFailure(upstreamGroupKey);
            }
        }
        catch (OperationCanceledException) when (applicationStopping.IsCancellationRequested)
        {
            // Host is shutting down; do not record a spurious upstream failure.
        }
        catch (Exception ex)
        {
            Logger.Warn(I18NManager.Translate("Server.Log.RemoteHotfixFailed", canonicalVersion, ex.Message));
            if (!applicationStopping.IsCancellationRequested)
                RecordFailure(upstreamGroupKey);
        }
        finally
        {
            lock (_gate)
            {
                if (_versionEntries.TryGetValue(versionGroupKey, out var entry) &&
                    ReferenceEquals(entry.InFlight, tcs.Task))
                {
                    entry.InFlight = null;
                }
            }

            tcs.TrySetResult(result);
        }
    }

    private void RecordFailure(string upstreamGroupKey)
    {
        TimeSpan delay;
        int failures;
        lock (_gate)
        {
            if (!_upstreamBackoffs.TryGetValue(upstreamGroupKey, out var state))
            {
                state = new UpstreamBackoffState();
                _upstreamBackoffs[upstreamGroupKey] = state;
            }

            state.ConsecutiveFailures++;
            failures = state.ConsecutiveFailures;
            var stepIndex = Math.Min(failures - 1, _failureBackoffSteps.Count - 1);
            delay = _failureBackoffSteps[stepIndex];
            state.BlockedUntil = _utcNow() + delay;
        }

        Logger.Warn(
            $"Remote hotfix upstream [{upstreamGroupKey}] failed ({failures}x); pausing upstream fetches for {FormatDuration(delay)}.");
    }

    private async Task<GateServer?> FetchRemoteHotfixForVersionAsync(
        GateWayRequest req, string version, CancellationToken cancellationToken)
    {
        try
        {
            var gatewayUrl = await GetGatewayUrlByVersionAsync(version, cancellationToken);
            var queryParams = new Dictionary<string, string>
            {
                ["version"] = version,
                ["language_type"] = ValueOrDefault(req.language_type, "3"),
                ["platform_type"] = ValueOrDefault(req.platform_type, "1"),
                ["dispatch_seed"] = req.dispatch_seed ?? string.Empty,
                ["channel_id"] = ValueOrDefault(req.channel_id, "1"),
                ["sub_channel_id"] = ValueOrDefault(req.sub_channel_id, "1"),
                ["is_need_url"] = ValueOrDefault(req.is_need_url, "1")
            };

            var fullUrl = $"{gatewayUrl}?{BuildQueryString(queryParams)}";
            var (statusCode, response) = await _httpGet(fullUrl, _upstreamRequestTimeout, cancellationToken);

            if (statusCode == 200 && !string.IsNullOrEmpty(response))
            {
                try
                {
                    var bytes = Convert.FromBase64String(response);
                    var remoteGateServer = GateServer.Parser.ParseFrom(bytes);

                    if (HasHotfixUrl(remoteGateServer))
                        return remoteGateServer;

                    Logger.Warn(I18NManager.Translate("Server.Log.RemoteHotfixFailed", version,
                        $"retcode {remoteGateServer.Retcode}"));
                }
                catch (Exception ex)
                {
                    Logger.Warn(I18NManager.Translate("Server.Log.RemoteHotfixFailed", version, ex.Message));
                }
            }
            else
            {
                Logger.Warn(I18NManager.Translate("Server.Log.RemoteHotfixFailed", version,
                    FormatHttpError(statusCode, response)));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Warn(I18NManager.Translate("Server.Log.RemoteHotfixFailed", version, ex.Message));
        }

        return null;
    }

    private async Task<string> GetGatewayUrlByVersionAsync(string version, CancellationToken cancellationToken)
    {
        var fallback = GetFallbackGatewayUrlByVersion(version);

        try
        {
            var queryParams = new Dictionary<string, string>
            {
                ["version"] = version,
                ["language_type"] = "3",
                ["platform_type"] = "3",
                ["channel_id"] = "1",
                ["sub_channel_id"] = "1",
                ["is_new_format"] = "1"
            };
            var dispatchUrl = GetDispatchUrlByVersion(version);
            var (statusCode, response) = await _httpGet(
                $"{dispatchUrl}?{BuildQueryString(queryParams)}", _upstreamRequestTimeout, cancellationToken);

            if (statusCode != 200 || string.IsNullOrWhiteSpace(response))
            {
                Logger.Warn(I18NManager.Translate("Server.Log.RemoteDispatchFallback",
                    FormatHttpError(statusCode, response)));
                return fallback;
            }

            var dispatch = Dispatch.Parser.ParseFrom(Convert.FromBase64String(response));
            var region = SelectPreferredRegion(dispatch, version);
            if (region == null || string.IsNullOrWhiteSpace(region.DispatchUrl))
            {
                Logger.Warn(I18NManager.Translate("Server.Log.RemoteDispatchFallback", "no usable gateway"));
                return fallback;
            }

            if (ConfigManager.Config.ServerOption.LogOption.EnableGamePacketLog)
                Logger.Debug($"Remote dispatch selected gateway: region={region.Name} url={region.DispatchUrl}");

            return region.DispatchUrl;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Warn(I18NManager.Translate("Server.Log.RemoteDispatchFallback", ex.Message));
            return fallback;
        }
    }

    private void PersistHotfixForPlatforms(string version, DownloadUrlConfig urls)
    {
        try
        {
            var versions = GetSameRegionPlatformVersions(version);
            var changedCount = _persistHotfix(versions, urls);
            if (changedCount > 0)
                Logger.Info(I18NManager.Translate("Server.Log.RemoteHotfixSaved", string.Join(", ", versions)));
        }
        catch (Exception ex)
        {
            Logger.Warn(I18NManager.Translate("Server.Log.RemoteHotfixSaveFailed", version, ex.Message));
        }
    }

    private VersionCacheEntry GetOrCreateEntry(string versionGroupKey)
    {
        if (!_versionEntries.TryGetValue(versionGroupKey, out var entry))
        {
            entry = new VersionCacheEntry();
            _versionEntries[versionGroupKey] = entry;
        }

        return entry;
    }

    private bool IsUpstreamBlockedLocked(string upstreamGroupKey, DateTimeOffset now)
    {
        return _upstreamBackoffs.TryGetValue(upstreamGroupKey, out var state) && state.BlockedUntil > now;
    }

    public static bool HasHotfixUrl(GateServer? gateServer)
    {
        if (gateServer == null) return false;
        return !string.IsNullOrWhiteSpace(gateServer.AssetBundleUrl)
               || !string.IsNullOrWhiteSpace(gateServer.AssetBundleUrlAndroid)
               || !string.IsNullOrWhiteSpace(gateServer.ExResourceUrl)
               || !string.IsNullOrWhiteSpace(gateServer.LuaUrl)
               || !string.IsNullOrWhiteSpace(gateServer.IfixUrl);
    }

    public static bool HasHotfixUrl(DownloadUrlConfig? urls)
    {
        if (urls == null) return false;
        return !string.IsNullOrWhiteSpace(urls.AssetBundleUrl)
               || !string.IsNullOrWhiteSpace(urls.ExAssetBundleUrl)
               || !string.IsNullOrWhiteSpace(urls.ExResourceUrl)
               || !string.IsNullOrWhiteSpace(urls.LuaUrl)
               || !string.IsNullOrWhiteSpace(urls.IfixUrl);
    }

    public static string? CanonicalizeVersion(string? version)
    {
        if (!TryParseVersion(version, out var region, out var branch, out var platform, out var number))
            return null;

        return $"{region}{branch}{platform}{number}";
    }

    public static string[] GetSameRegionPlatformVersions(string version)
    {
        if (!TryParseVersion(version, out var region, out var branch, out _, out var number))
            return [version];

        return VersionPlatforms.Select(platform => $"{region}{branch}{platform}{number}").ToArray();
    }

    public static string? GetPeerRegionVersion(string version)
    {
        if (!TryParseVersion(version, out var region, out var branch, out var platform, out var number)
            || !branch.Equals("BETA", StringComparison.OrdinalIgnoreCase))
            return null;

        var peerRegion = region.Equals("CN", StringComparison.OrdinalIgnoreCase) ? "OS" : "CN";
        return $"{peerRegion}{branch}{platform}{number}";
    }

    public static bool TryParseVersion(
        string? version, out string region, out string branch, out string platform, out string number)
    {
        region = string.Empty;
        branch = string.Empty;
        platform = string.Empty;
        number = string.Empty;

        if (string.IsNullOrWhiteSpace(version))
            return false;

        var trimmed = version.Trim();
        if (trimmed.StartsWith("CN", StringComparison.OrdinalIgnoreCase))
            region = "CN";
        else if (trimmed.StartsWith("OS", StringComparison.OrdinalIgnoreCase))
            region = "OS";
        else
            return false;

        var remainder = trimmed[2..];
        branch = VersionBranches.FirstOrDefault(candidate =>
            remainder.StartsWith(candidate, StringComparison.OrdinalIgnoreCase)) ?? string.Empty;
        if (branch.Length == 0)
            return false;

        remainder = remainder[branch.Length..];
        platform = VersionPlatforms.FirstOrDefault(candidate =>
            remainder.StartsWith(candidate, StringComparison.OrdinalIgnoreCase)) ?? string.Empty;
        if (platform.Length == 0)
            return false;

        number = remainder[platform.Length..];
        return number.Length > 0 && number.Length <= 32 && !number.Any(char.IsWhiteSpace);
    }

    private static string BuildVersionGroupKey(string region, string branch, string number)
        => $"{region}{branch}{number}";

    private static string GetUpstreamGroupKey(string region, string branch)
    {
        var isBeta = branch.Contains("BETA", StringComparison.OrdinalIgnoreCase);
        var isCn = region.Equals("CN", StringComparison.OrdinalIgnoreCase);
        return (isCn, isBeta) switch
        {
            (true, true) => "CNBETA",
            (true, false) => "CNPROD",
            (false, true) => "OSBETA",
            (false, false) => "OSPROD"
        };
    }

    private static RegionInfo? SelectPreferredRegion(Dispatch dispatch, string version)
    {
        var regions = dispatch.RegionList.Where(region => !string.IsNullOrWhiteSpace(region.DispatchUrl));
        if (version.StartsWith("OS", StringComparison.OrdinalIgnoreCase))
            return regions.FirstOrDefault(region =>
                       region.Name.Contains("asia", StringComparison.OrdinalIgnoreCase))
                   ?? regions.FirstOrDefault();

        return regions.FirstOrDefault();
    }

    private static string GetDispatchUrlByVersion(string version)
    {
        if (version.Contains("CNBETA", StringComparison.OrdinalIgnoreCase))
            return GateWayBaseUrl.CNBETA_DISPATCH;
        if (version.Contains("CNPROD", StringComparison.OrdinalIgnoreCase))
            return GateWayBaseUrl.CNPROD_DISPATCH;
        if (version.Contains("OSBETA", StringComparison.OrdinalIgnoreCase))
            return GateWayBaseUrl.OSBETA_DISPATCH;
        return GateWayBaseUrl.OSPROD_DISPATCH;
    }

    private static string GetFallbackGatewayUrlByVersion(string version)
    {
        if (version.Contains("CNPROD", StringComparison.OrdinalIgnoreCase))
            return GateWayBaseUrl.CNPROD;
        if (version.Contains("CNBETA", StringComparison.OrdinalIgnoreCase))
            return GateWayBaseUrl.CNBETA;
        if (version.Contains("OSPROD", StringComparison.OrdinalIgnoreCase))
            return GateWayBaseUrl.OSPROD;
        if (version.Contains("OSBETA", StringComparison.OrdinalIgnoreCase))
            return GateWayBaseUrl.OSBETA;

        return version.StartsWith("CN", StringComparison.OrdinalIgnoreCase)
            ? GateWayBaseUrl.CNPROD
            : GateWayBaseUrl.OSPROD;
    }

    private static DownloadUrlConfig ToDownloadUrlConfig(GateServer source) => new()
    {
        AssetBundleUrl = source.AssetBundleUrl ?? string.Empty,
        ExAssetBundleUrl = source.AssetBundleUrlAndroid ?? string.Empty,
        ExResourceUrl = source.ExResourceUrl ?? string.Empty,
        LuaUrl = source.LuaUrl ?? string.Empty,
        IfixUrl = source.IfixUrl ?? string.Empty
    };

    private static DownloadUrlConfig CloneUrls(DownloadUrlConfig source) => new()
    {
        AssetBundleUrl = source.AssetBundleUrl ?? string.Empty,
        ExAssetBundleUrl = source.ExAssetBundleUrl ?? string.Empty,
        ExResourceUrl = source.ExResourceUrl ?? string.Empty,
        LuaUrl = source.LuaUrl ?? string.Empty,
        IfixUrl = source.IfixUrl ?? string.Empty
    };

    private static GateWayRequest CloneRequestWithVersion(GateWayRequest req, string version) => new()
    {
        version = version,
        t = req.t,
        uid = req.uid,
        language_type = req.language_type,
        platform_type = req.platform_type,
        dispatch_seed = req.dispatch_seed,
        channel_id = req.channel_id,
        sub_channel_id = req.sub_channel_id,
        is_need_url = req.is_need_url,
        is_new_format = req.is_new_format,
        game_version = req.game_version,
        account_type = req.account_type,
        account_uid = req.account_uid
    };

    private static string BuildQueryString(IEnumerable<KeyValuePair<string, string>> parameters)
    {
        return string.Join("&", parameters.Select(pair =>
            $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));
    }

    private static string ValueOrDefault(string? value, string fallback)
        => string.IsNullOrWhiteSpace(value) ? fallback : value;

    private static string FormatHttpError(int statusCode, string? detail)
    {
        if (statusCode > 0)
            return $"HTTP {statusCode}";

        return string.IsNullOrWhiteSpace(detail) ? "network error" : detail;
    }

    private static string FormatDuration(TimeSpan duration)
    {
        if (duration.TotalMinutes >= 1 && duration.Seconds == 0)
            return $"{(int)duration.TotalMinutes}m";

        return $"{duration.TotalSeconds:0.#}s";
    }

    private sealed class VersionCacheEntry
    {
        public DownloadUrlConfig? CachedUrls;
        public DateTimeOffset ExpiresAt = DateTimeOffset.MinValue;
        public Task<DownloadUrlConfig?>? InFlight;
    }

    private sealed class UpstreamBackoffState
    {
        public int ConsecutiveFailures;
        public DateTimeOffset BlockedUntil = DateTimeOffset.MinValue;
    }
}
