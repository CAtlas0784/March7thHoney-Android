using System.Diagnostics;
using Google.Protobuf;
using March7thHoney.Configuration;
using March7thHoney.Proto;
using March7thHoney.Util;
using March7thHoney.WebServer.Request;
using March7thHoney.WebServer.Services;

internal static class RemoteHotfixChecks
{
    public static async Task Run(HttpClient client, string scratchDir, Action<string, bool> check)
    {
        var originalFetcher = RemoteHotfixFetcher.Default;
        var originalConfigPath = ConfigManager.Config.Path.ConfigPath;
        var originalSendHotfix = ConfigManager.Config.HttpServer.SendHotfix;
        var originalFetchRemote = ConfigManager.Config.HttpServer.UseFetchRemoteHotfix;
        var hotfixScratch = Path.Combine(scratchDir, "HotfixConfig");
        Directory.CreateDirectory(hotfixScratch);

        try
        {
            await RunSingleFlightAndTtlChecks(check);
            await RunBackoffAndIsolationChecks(check);
            await RunInvalidVersionChecks(check);
            await RunGatewayEndToEndChecks(client, hotfixScratch, check);
        }
        finally
        {
            RemoteHotfixFetcher.Default = originalFetcher;
            ConfigManager.Config.Path.ConfigPath = originalConfigPath;
            ConfigManager.Config.HttpServer.SendHotfix = originalSendHotfix;
            ConfigManager.Config.HttpServer.UseFetchRemoteHotfix = originalFetchRemote;
            ConfigManager.Hotfix.HotfixData.Clear();
        }
    }

    private static async Task RunSingleFlightAndTtlChecks(Action<string, bool> check)
    {
        var now = new DateTimeOffset(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
        var dispatchCalls = 0;
        var gatewayCalls = 0;
        var persistedCount = 0;
        var releaseUpstream = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var fetcher = new RemoteHotfixFetcher(
            httpGet: async (url, _, ct) =>
            {
                if (url.Contains("query_dispatch", StringComparison.Ordinal))
                {
                    Interlocked.Increment(ref dispatchCalls);
                    await releaseUpstream.Task.WaitAsync(ct);
                    return (200, BuildDispatchResponse("https://cn-gate.example.invalid/query_gateway", "prod_gf_cn"));
                }

                Interlocked.Increment(ref gatewayCalls);
                return (200, BuildGateResponse("https://autopatchcn.bhsr.com/asb/V4.7Live/output_test"));
            },
            utcNow: () => now,
            persistHotfix: (_, _) =>
            {
                Interlocked.Increment(ref persistedCount);
                return 3;
            },
            successTtl: TimeSpan.FromHours(1),
            upstreamRequestTimeout: TimeSpan.FromSeconds(2),
            coldStartWaitTimeout: TimeSpan.FromSeconds(5));

        // 15 concurrent cold-start callers across Android, Win, iOS and lowercase casing must collapse into 1 fetch.
        var versions = new[] { "CNPRODAndroid4.7.0", "CNPRODWin4.7.0", "CNPRODiOS4.7.0", "cnprodandroid4.7.0" };
        var tasks = Enumerable.Range(0, 15)
            .Select(i => fetcher.FetchForColdStartAsync(
                new GateWayRequest { version = versions[i % versions.Length] },
                CancellationToken.None,
                CancellationToken.None))
            .ToArray();

        // Give all tasks a moment to join the single-flight before releasing upstream.
        await Task.Delay(50);
        releaseUpstream.TrySetResult();
        var results = await Task.WhenAll(tasks);

        check("concurrent cold-start hotfix requests collapse into one upstream fetch across platforms",
            dispatchCalls == 1 && gatewayCalls == 1 && persistedCount == 1 &&
            results.All(r => r?.AssetBundleUrl == "https://autopatchcn.bhsr.com/asb/V4.7Live/output_test"));

        // Requests within TTL must not touch upstream at all.
        now = now.AddMinutes(30);
        for (var i = 0; i < 5; i++)
        {
            var cached = await fetcher.FetchForColdStartAsync(
                new GateWayRequest { version = "CNPRODAndroid4.7.0" },
                CancellationToken.None,
                CancellationToken.None);
            if (cached?.AssetBundleUrl != "https://autopatchcn.bhsr.com/asb/V4.7Live/output_test")
                check("TTL cache returns valid hotfix without calling upstream", false);
        }

        check("hotfix requests within TTL make zero upstream calls", dispatchCalls == 1 && gatewayCalls == 1);

        // Once TTL expires, one refresh runs.
        now = now.AddMinutes(31);
        var refreshed = await fetcher.FetchForColdStartAsync(
            new GateWayRequest { version = "CNPRODWin4.7.0" },
            CancellationToken.None,
            CancellationToken.None);
        check("expired TTL triggers exactly one refresh",
            refreshed != null && dispatchCalls == 2 && gatewayCalls == 2);

        // Manual hotfix update extends TTL so background refresh does not overwrite immediately.
        now = now.AddHours(2);
        fetcher.NotifyLocalHotfixUpdated(["CNPRODAndroid4.7.0"]);
        fetcher.TriggerBackgroundRefreshIfNeeded(
            new GateWayRequest { version = "CNPRODWin4.7.0" }, CancellationToken.None);
        await fetcher.WaitForInFlightAsync();
        check("manual hotfix update suppresses immediate remote overwrite",
            dispatchCalls == 2 && gatewayCalls == 2);
    }

    private static async Task RunBackoffAndIsolationChecks(Action<string, bool> check)
    {
        var now = new DateTimeOffset(2026, 12, 5, 13, 0, 0, TimeSpan.Zero);
        var cnCalls = 0;
        var osCalls = 0;

        var fetcher = new RemoteHotfixFetcher(
            httpGet: (url, _, _) =>
            {
                if (url.Contains(".bhsr.com", StringComparison.OrdinalIgnoreCase))
                {
                    Interlocked.Increment(ref cnCalls);
                    return ValueTask.FromResult<(int, string?)>((0, "timeout after 3s"));
                }

                Interlocked.Increment(ref osCalls);
                if (url.Contains("query_dispatch", StringComparison.Ordinal))
                    return ValueTask.FromResult<(int, string?)>((200,
                        BuildDispatchResponse("https://os-gate.example.invalid/query_gateway", "prod_official_asia")));
                return ValueTask.FromResult<(int, string?)>((200,
                    BuildGateResponse("https://autopatchos.starrails.com/asb/V4.7Live/output_os")));
            },
            utcNow: () => now,
            persistHotfix: (_, _) => 0,
            successTtl: TimeSpan.FromHours(1),
            failureBackoffSteps: [TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(30)],
            upstreamRequestTimeout: TimeSpan.FromSeconds(1),
            coldStartWaitTimeout: TimeSpan.FromSeconds(2));

        // 1st CN failure -> 2 calls (dispatch + fallback gateway) -> 5m cooldown.
        var first = await fetcher.FetchForColdStartAsync(
            new GateWayRequest { version = "CNPRODAndroid4.7.0" }, CancellationToken.None, CancellationToken.None);
        var callsAfterFirst = cnCalls;

        // Retries during 5m cooldown (including another CNPROD platform/version) must make 0 upstream calls.
        now = now.AddMinutes(4);
        await fetcher.FetchForColdStartAsync(
            new GateWayRequest { version = "CNPRODWin4.7.0" }, CancellationToken.None, CancellationToken.None);
        await fetcher.FetchForColdStartAsync(
            new GateWayRequest { version = "CNPRODAndroid4.6.0" }, CancellationToken.None, CancellationToken.None);
        check("CNPROD failure cooldown blocks repeated CN upstream requests",
            first == null && callsAfterFirst == 2 && cnCalls == 2);

        // OSPROD must remain completely unaffected while CNPROD is in cooldown.
        var osResult = await fetcher.FetchForColdStartAsync(
            new GateWayRequest { version = "OSPRODWin4.7.0" }, CancellationToken.None, CancellationToken.None);
        check("CNPROD cooldown does not affect OSPROD upstream fetches",
            osResult?.AssetBundleUrl == "https://autopatchos.starrails.com/asb/V4.7Live/output_os" && osCalls == 2);

        // After 5m, 2nd CN failure -> 15m cooldown (exponential backoff).
        now = now.AddMinutes(2);
        await fetcher.FetchForColdStartAsync(
            new GateWayRequest { version = "CNPRODAndroid4.7.0" }, CancellationToken.None, CancellationToken.None);
        var callsAfterSecond = cnCalls;

        now = now.AddMinutes(14);
        await fetcher.FetchForColdStartAsync(
            new GateWayRequest { version = "CNPRODAndroid4.7.0" }, CancellationToken.None, CancellationToken.None);
        check("second consecutive failure increases backoff window to 15m",
            callsAfterSecond == 4 && cnCalls == 4);

        // ClearBackoff allows an immediate retry (e.g. when admin re-enables remote fetch).
        fetcher.ClearBackoff();
        await fetcher.FetchForColdStartAsync(
            new GateWayRequest { version = "CNPRODAndroid4.7.0" }, CancellationToken.None, CancellationToken.None);
        check("ClearBackoff allows a fresh attempt immediately", cnCalls == 6);
    }

    private static async Task RunInvalidVersionChecks(Action<string, bool> check)
    {
        var calls = 0;
        var fetcher = new RemoteHotfixFetcher(
            httpGet: (_, _, _) =>
            {
                Interlocked.Increment(ref calls);
                return ValueTask.FromResult<(int, string?)>((200, string.Empty));
            },
            persistHotfix: (_, _) => 0);

        foreach (var bogus in new[] { "", "a", "   ", "INVALID", "CNPROD", "../../etc/passwd" })
        {
            var r = await fetcher.FetchForColdStartAsync(
                new GateWayRequest { version = bogus }, CancellationToken.None, CancellationToken.None);
            fetcher.TriggerBackgroundRefreshIfNeeded(new GateWayRequest { version = bogus }, CancellationToken.None);
            if (r != null) check($"invalid version '{bogus}' returns null", false);
        }

        await fetcher.WaitForInFlightAsync();
        check("malformed or empty versions never call upstream or throw", calls == 0);
    }

    private static async Task RunGatewayEndToEndChecks(HttpClient client, string hotfixScratch, Action<string, bool> check)
    {
        ConfigManager.Config.Path.ConfigPath = hotfixScratch;
        ConfigManager.Config.HttpServer.SendHotfix = true;
        ConfigManager.Config.HttpServer.UseFetchRemoteHotfix = true;

        // Seed local Hotfix.json with an existing CNPRODAndroid4.7.0 entry.
        const string localAb = "https://autopatchcn.bhsr.com/asb/V4.7Live/output_local";
        ConfigManager.ReplaceHotfixData(["CNPRODAndroid4.7.0"], new DownloadUrlConfig
        {
            AssetBundleUrl = localAb,
            ExResourceUrl = "https://autopatchcn.bhsr.com/design_data/V4.7Live/output_local"
        });

        var now = new DateTimeOffset(2026, 12, 5, 14, 0, 0, TimeSpan.Zero);
        var upstreamHits = 0;
        var releaseSlowUpstream = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Simulate a blackholed/hanging CN upstream (like huaian's TLS timeout).
        var slowFetcher = new RemoteHotfixFetcher(
            httpGet: async (_, timeout, ct) =>
            {
                Interlocked.Increment(ref upstreamHits);
                using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                delayCts.CancelAfter(timeout);
                try
                {
                    await releaseSlowUpstream.Task.WaitAsync(delayCts.Token);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    return (0, "timeout");
                }

                return (0, "timeout");
            },
            utcNow: () => now,
            upstreamRequestTimeout: TimeSpan.FromMilliseconds(350),
            coldStartWaitTimeout: TimeSpan.FromMilliseconds(120));

        RemoteHotfixFetcher.Default = slowFetcher;

        // With existing local hotfix, /query_gateway must return immediately (never wait on hanging upstream).
        var sw = Stopwatch.StartNew();
        using (var resp = await client.GetAsync("/query_gateway?version=CNPRODAndroid4.7.0&platform_type=2"))
        {
            sw.Stop();
            resp.EnsureSuccessStatusCode();
            var gate = GateServer.Parser.ParseFrom(Convert.FromBase64String(await resp.Content.ReadAsStringAsync()));
            check("local-first /query_gateway returns local hotfix immediately even when upstream hangs",
                sw.Elapsed < TimeSpan.FromMilliseconds(300) && gate.AssetBundleUrl == localAb);
        }

        // Wait for the single background refresh to time out and enter failure backoff.
        await slowFetcher.WaitForInFlightAsync();
        var hitsAfterFirst = upstreamHits;

        // Burst of 10 retries must all respond immediately and make 0 additional upstream requests.
        var burstTasks = Enumerable.Range(0, 10)
            .Select(_ => client.GetAsync("/query_gateway?version=CNPRODAndroid4.7.0&platform_type=2"))
            .ToArray();
        var burstResponses = await Task.WhenAll(burstTasks);
        var allOk = true;
        foreach (var r in burstResponses)
        {
            allOk &= r.IsSuccessStatusCode;
            r.Dispose();
        }

        await slowFetcher.WaitForInFlightAsync();
        check("burst of /query_gateway retries during cooldown triggers zero extra upstream calls",
            allOk && hitsAfterFirst == 2 && upstreamHits == 2);

        // Cold-start version with hanging upstream must still return within the bounded cold-start wait timeout.
        slowFetcher.ClearBackoff();
        var coldSw = Stopwatch.StartNew();
        using (var resp = await client.GetAsync("/query_gateway?version=CNPRODAndroid4.8.0&platform_type=2"))
        {
            coldSw.Stop();
            resp.EnsureSuccessStatusCode();
            check("cold-start /query_gateway bounds wait time below client timeout when upstream hangs",
                coldSw.Elapsed < TimeSpan.FromMilliseconds(500));
        }

        releaseSlowUpstream.TrySetResult();
        await slowFetcher.WaitForInFlightAsync();
    }

    private static string BuildDispatchResponse(string gatewayUrl, string regionName)
    {
        var dispatch = new Dispatch();
        dispatch.RegionList.Add(new RegionInfo
        {
            Name = regionName,
            DispatchUrl = gatewayUrl
        });
        return Convert.ToBase64String(dispatch.ToByteArray());
    }

    private static string BuildGateResponse(string assetBundleUrl)
    {
        var gate = new GateServer
        {
            AssetBundleUrl = assetBundleUrl,
            ExResourceUrl = assetBundleUrl + "_ex"
        };
        return Convert.ToBase64String(gate.ToByteArray());
    }
}
