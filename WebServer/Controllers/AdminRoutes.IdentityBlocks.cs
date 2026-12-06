using March7thHoney.Database;
using March7thHoney.Database.Account;
using March7thHoney.GameServer.Server;
using March7thHoney.Kcp;
using Microsoft.AspNetCore.Http;
using static March7thHoney.WebServer.Http.WebResults;

namespace March7thHoney.WebServer.Controllers;

public static partial class AdminRoutes
{
    private static IResult GetIdentityBlocks()
    {
        return Success(new IdentityBlocksData(IdentityBlockHelper.GetSnapshot().Select(ToIdentityBlock).ToList()));
    }

    private static async Task<IResult> BlockIdentity(AdminIdentityBlockRequest? request)
    {
        if (request == null || request.kind is not ("ip" or "device" or "cidr"))
            return Error("Kind must be ip, cidr or device");
        if (string.IsNullOrWhiteSpace(request.value) == string.IsNullOrWhiteSpace(request.identity_key))
            return Error("Supply either a value or an identity key");
        if (!TryResolveBanExpireAt(request, out var expireAt, out var error)) return Error(error);
        try
        {
            var isKey = !string.IsNullOrWhiteSpace(request.identity_key);
            var regOnly = request.registration_only == true && request.kind is "ip" or "cidr";
            var block = IdentityBlockHelper.Block(request.kind, isKey ? request.identity_key! : request.value!, request.reason,
                expireAt, isKey, registrationOnly: regOnly);
            var affected = new HashSet<int>();
            if (!regOnly)
            {
                var connections = Listener.GetConnections().ToList();
                var cidrNet = request.kind == "cidr" && System.Net.IPNetwork.TryParse(block.Value, out var parsedNet)
                    ? parsedNet
                    : (System.Net.IPNetwork?)null;

                foreach (var a in GetAllAccounts())
                {
                    if (AccountRiskHelper.IsAccountWhitelisted(a.Uid)) continue;
                    if (AccountBanHelper.ParseIdentityKeys(a.KnownIdentityKeys).Contains(block.IdentityKey))
                        affected.Add(a.Uid);
                    else if (cidrNet is { } net && a.LastIp != null &&
                             System.Net.IPAddress.TryParse(a.LastIp, out var lastIp) && net.Contains(lastIp))
                        affected.Add(a.Uid);
                }

                foreach (var connection in connections)
                {
                    if (connection.Player != null && AccountRiskHelper.IsAccountWhitelisted(connection.Player.Uid))
                        continue;
                    var remoteIp = connection.RemoteEndPoint.Address;
                    if (remoteIp.IsIPv4MappedToIPv6) remoteIp = remoteIp.MapToIPv4();
                    var ipMatched = AccountBanHelper.CreateIpIdentityKey(remoteIp.ToString()) == block.IdentityKey ||
                                    (cidrNet is { } net && net.Contains(remoteIp));
                    if (ipMatched && connection.Player != null)
                        affected.Add(connection.Player.Uid);
                }

                foreach (var uid in affected) AccountData.GetAccountByUid(uid)?.ClearLoginTokens();
                await Task.WhenAll(connections.Where(c =>
                {
                    if (c.Player != null && AccountRiskHelper.IsAccountWhitelisted(c.Player.Uid)) return false;
                    if (c.Player != null && affected.Contains(c.Player.Uid)) return true;
                    var remoteIp = c.RemoteEndPoint.Address;
                    if (remoteIp.IsIPv4MappedToIPv6) remoteIp = remoteIp.MapToIPv4();
                    return AccountBanHelper.CreateIpIdentityKey(remoteIp.ToString()) == block.IdentityKey ||
                           (cidrNet is { } net && net.Contains(remoteIp));
                }).Select(c => ConnectionDisconnectHelper.KickBannedAsync(c, block.GetStatus())));
            }

            AccountRiskHelper.RecordAdminAudit(0, block.Value, 0, "identity_block",
                $"添加 {block.Kind} 限制 ({block.Value}){(regOnly ? " [仅拦截注册]" : "")}：{block.Reason}");
            return Success(new IdentityBlockWrap(ToIdentityBlock(block), affected.Count));
        }
        catch (ArgumentException ex) { return Error(ex.Message); }
    }

    private static IResult UnblockIdentity(int id)
    {
        if (!IdentityBlockHelper.Remove(id)) return Error("Block not found", statusCode: 404);
        AccountRiskHelper.RecordAdminAudit(0, $"rule#{id}", 0, "identity_unblock", $"解除网络/设备限制 #{id}");
        return Success(new EmptyData());
    }

    private static IdentityBlockSummary ToIdentityBlock(IdentityBlockData block) => new(
        block.Uid, block.Kind, block.Value, block.IdentityKey, block.Reason, block.CreatedAt, block.ExpireAt,
        block.GetStatus().IsActive, block.RegistrationOnly, block.Source, block.RuleId);

    public class AdminIdentityBlockRequest : AdminBanAccountRequest
    {
        public string? kind { get; set; }
        public string? value { get; set; }
        public string? identity_key { get; set; }
        public bool? registration_only { get; set; }
    }
}
