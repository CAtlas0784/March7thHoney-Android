using Google.Protobuf;
using March7thHoney.Configuration;
using March7thHoney.Database.Account;
using March7thHoney.Internationalization;
using March7thHoney.Proto;
using March7thHoney.Util;
using March7thHoney.WebServer.Controllers;
using March7thHoney.WebServer.Request;
using March7thHoney.WebServer.Services;

namespace March7thHoney.WebServer.Handler;

internal static class QueryGatewayHandler
{
    private static readonly Logger Logger = new("GatewayServer");
    private static bool GatewayDebugEnabled => ConfigManager.Config.ServerOption.LogOption.EnableGamePacketLog;

    private static void Debug(string message)
    {
        if (GatewayDebugEnabled)
            Logger.Debug(message);
    }

    public static async Task<string> HandleAsync(
        GateWayRequest req,
        string publicBaseUrl,
        CancellationToken requestAborted,
        CancellationToken applicationStopping)
    {
        var config = ConfigManager.Config;

        var isNewFormat = string.Equals(req.is_new_format, "1", StringComparison.Ordinal);
        Debug($"query_gateway begin: version={req.version} uid={req.uid} lang={req.language_type} platform={req.platform_type} channel={req.channel_id}/{req.sub_channel_id} is_new_format={isNewFormat}");

        ClientVersionCache.Update(req.version);

        var gateServer = new GateServer
        {
            RegionName = config.GameServer.GameServerId,
            Ip = config.GameServer.PublicAddress,
            Port = config.GameServer.Port,
        };

        var accessVerificationMessage = GetAccessVerificationMessage(req);
        if (!string.IsNullOrWhiteSpace(accessVerificationMessage))
            gateServer.LoginWhiteMsg = accessVerificationMessage;

        // 4.4: the old GateServer fields Unk1/Unk2/MdkResVersion/IfixVersion were removed, and msg was renamed to
        // LoginWhiteMsg. The 4.4 client needs these bool flags to get past the gateway; only UseTcp must stay off
        // (private servers speak KCP, and UseTcp=true selects TCP).
        gateServer.EnableDesignDataBundleVersionUpdate = true;
        gateServer.EnableVideoBundleVersionUpdate = true;
        gateServer.WatermarkEnable = true;
        gateServer.EnableUploadBattleLog = true;
        gateServer.FtcSwitch = true;
        gateServer.EnableSaveReplayFile = true;
        gateServer.AndroidMiddlePackageEnable = true;
        gateServer.CloseRedeemCode = true;
        gateServer.IosExam = true;
        gateServer.MtpSwitch = true;
        gateServer.EventTrackingOpen = true;
        gateServer.ForbidRecharge = true;
        gateServer.NetworkDiagnostic = true;
        gateServer.NNFLHCGDGJM = true;
        gateServer.FMLPNNMJDIC = true;
        // gateServer.UseTcp stays at its default: false = KCP

        // Divergent Universe awaits this BuildRef fetch before it sends RogueTournStartCsReq.
        // Host the empty community-build catalogue locally so starting a run has no CDN dependency.
        gateServer.RogueTournBuildRefStaticDataUrlPrefix =
            publicBaseUrl.TrimEnd('/') + GateServerRoutes.RogueTournBuildRefStaticPath;
        gateServer.RogueTournBuildRefApiReqColorHeaderKey = "x-rpc-rpglineup-tourn";
        gateServer.RogueTournBuildRefApiReqColorHeaderValue = "tourn";

        if (Crypto.PacketEncryptionEnabled)
            gateServer.ClientSecretKey = Convert.ToBase64String(Crypto.ClientSecretKey!.GetBytes());

        var baseUrl = req.version.StartsWith("CN", StringComparison.OrdinalIgnoreCase) ? BaseUrl.CN : BaseUrl.OS;

        if (config.HttpServer.SendHotfix)
        {
            await ApplyHotfixAsync(req, baseUrl, gateServer, requestAborted, applicationStopping);
        }
        else
        {
            SetEmptyHotfix(gateServer);
        }

        Logger.Debug("Client request: query_gateway");

        var bytes = gateServer.ToByteArray();
        var data = Convert.ToBase64String(bytes);

        Debug(
            $"query_gateway result: protoBytes={bytes.Length}, base64Length={data.Length}, retcode={gateServer.Retcode}, msg_len={gateServer.LoginWhiteMsg.Length}");
        Debug($"query_gateway gate: region={gateServer.RegionName} ip={gateServer.Ip} port={gateServer.Port} encryption={(gateServer.ClientSecretKey?.Length ?? 0) > 0}");
        Debug($"query_gateway hotfix: ab={gateServer.AssetBundleUrl} exRes={gateServer.ExResourceUrl} lua={gateServer.LuaUrl} ifix={gateServer.IfixUrl}");

        return data;
    }

    private static async Task ApplyHotfixAsync(
        GateWayRequest req,
        string baseUrl,
        GateServer gateServer,
        CancellationToken requestAborted,
        CancellationToken applicationStopping)
    {
        var fetchRemote = ConfigManager.Config.HttpServer.UseFetchRemoteHotfix;

        // Local-first (stale-while-revalidate): if local Hotfix.json already has usable URLs for this version,
        // serve them immediately so client logins never wait on official dispatch, and refresh at most once per
        // TTL in the background.
        if (TryGetLocalHotfix(req.version, out var localUrls) && RemoteHotfixFetcher.HasHotfixUrl(localUrls))
        {
            ApplyUrls(baseUrl, localUrls!, gateServer);
            if (fetchRemote)
                RemoteHotfixFetcher.Default.TriggerBackgroundRefreshIfNeeded(req, applicationStopping);
            return;
        }

        // Cold start: no usable local hotfix yet. Share a single upstream fetch bounded below client timeout.
        if (fetchRemote)
        {
            var remoteUrls = await RemoteHotfixFetcher.Default.FetchForColdStartAsync(
                req, requestAborted, applicationStopping);
            if (RemoteHotfixFetcher.HasHotfixUrl(remoteUrls))
            {
                ApplyUrls(baseUrl, remoteUrls!, gateServer);
                return;
            }
        }

        if (localUrls != null)
        {
            ApplyUrls(baseUrl, localUrls, gateServer);
        }
        else
        {
            Logger.Warn(I18NManager.Translate("Server.Log.LocalHotfixMissing", req.version));
        }
    }

    private static bool TryGetLocalHotfix(string version, out DownloadUrlConfig? urls)
    {
        if (!string.IsNullOrWhiteSpace(version) && ConfigManager.TryGetHotfixData(version, out urls))
            return true;

        var canonical = RemoteHotfixFetcher.CanonicalizeVersion(version);
        if (canonical != null && !string.Equals(canonical, version, StringComparison.Ordinal) &&
            ConfigManager.TryGetHotfixData(canonical, out urls))
        {
            return true;
        }

        urls = null;
        return false;
    }

    private static void ApplyUrls(string baseUrl, DownloadUrlConfig urls, GateServer gateServer)
    {
        gateServer.AssetBundleUrl = NormalizeHotfixUrl(baseUrl, urls.AssetBundleUrl);
        gateServer.AssetBundleUrlAndroid = NormalizeHotfixUrl(baseUrl, urls.ExAssetBundleUrl);
        gateServer.ExResourceUrl = NormalizeHotfixUrl(baseUrl, urls.ExResourceUrl);
        gateServer.LuaUrl = NormalizeHotfixUrl(baseUrl, urls.LuaUrl);
        gateServer.IfixUrl = NormalizeHotfixUrl(baseUrl, urls.IfixUrl);
    }

    private static string NormalizeHotfixUrl(string baseUrl, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        if (value.StartsWith("/", StringComparison.Ordinal)) return baseUrl.TrimEnd('/') + value;
        return baseUrl.TrimEnd('/') + "/" + value;
    }

    private static void SetEmptyHotfix(GateServer gateServer)
    {
        gateServer.AssetBundleUrl = string.Empty;
        gateServer.AssetBundleUrlAndroid = string.Empty;
        gateServer.ExResourceUrl = string.Empty;
        gateServer.LuaUrl = string.Empty;
        gateServer.IfixUrl = string.Empty;
    }

    private static string GetAccessVerificationMessage(GateWayRequest req)
    {
        var accountUid = string.IsNullOrWhiteSpace(req.account_uid) ? req.uid : req.account_uid;
        if (int.TryParse(accountUid, out var uid))
        {
            var account = AccountData.GetAccountByUid(uid);
            if (account != null && AccountBanHelper.TryGetActiveBan(account, [], out var banStatus, "query_gateway"))
                return banStatus.FormatLoginMessage();

            if (account != null && !account.CanLogin())
                return LegacyEmailBinding.DenialMessage(account);
        }

        return string.Empty;
    }
}
