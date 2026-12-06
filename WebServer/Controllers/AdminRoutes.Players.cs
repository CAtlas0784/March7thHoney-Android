using March7thHoney.Data;
using March7thHoney.Database;
using March7thHoney.Database.Account;
using March7thHoney.Database.Avatar;
using March7thHoney.Database.Inventory;
using March7thHoney.Database.Lineup;
using March7thHoney.Database.Mail;
using March7thHoney.Database.Player;
using March7thHoney.Database.Quests;
using March7thHoney.Database.Scene;
using March7thHoney.Enums.Avatar;
using March7thHoney.Enums.Item;
using March7thHoney.GameServer.Server;
using March7thHoney.GameServer.Server.Packet.Send.PlayerSync;
using March7thHoney.Kcp;
using March7thHoney.Util;
using March7thHoney.WebServer.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static March7thHoney.WebServer.Http.WebResults;

namespace March7thHoney.WebServer.Controllers;

public static partial class AdminRoutes
{
    private static void MapPlayerRoutes(IEndpointRouteBuilder api)
    {
        api.MapGet("/sessions", GetSessions);
        api.MapPost("/sessions/kick-all", KickAllSessions);
        api.MapPost("/sessions/{uid:int}/kick", KickSession);
        api.MapGet("/players/{uid:int}", GetPlayerDetail);
        api.MapPost("/players/{uid:int}/gm", ExecutePlayerGmAction);
    }

    private static IResult GetSessions()
    {
        var sessions = Listener.GetConnections()
            .Select(ToSessionInfo)
            .OrderByDescending(session => session.has_player)
            .ThenBy(session => session.uid)
            .ToList();

        return Success(new SessionsData(sessions, sessions.Count, sessions.Count(session => session.has_player)));
    }

    private static IResult KickAllSessions()
    {
        var kicked = 0;
        foreach (var connection in Listener.GetConnections())
        {
            if (connection.Player == null) continue;
            ConnectionDisconnectHelper.KickByGm(connection);
            kicked++;
        }

        return Success(new KickAllData(kicked));
    }

    private static IResult KickSession(int uid)
    {
        var connection = Listener.GetActiveConnection(uid);
        if (connection == null)
            return Error("Player is not online", statusCode: StatusCodes.Status404NotFound);

        ConnectionDisconnectHelper.KickByGm(connection);
        return Success(new KickAllData(1));
    }

    private static IResult GetPlayerDetail(int uid)
    {
        var database = DatabaseHelper.Instance;
        if (database == null)
            return Error("Database is not initialized");

        var connection = Listener.GetActiveConnection(uid);
        var player = connection?.Player;
        var data = player?.Data ?? database.GetInstance<PlayerData>(uid);
        if (data == null)
            return Success(EmptyPlayerDetail(uid));

        var avatarData = player?.AvatarManager?.Data ?? database.GetInstance<AvatarData>(uid);
        var missionData = player?.MissionManager?.Data ?? database.GetInstance<MissionData>(uid);
        var mailData = database.GetInstance<MailData>(uid);
        var inventory = player?.InventoryManager?.Data ?? database.GetInstance<InventoryData>(uid);
        var lineupIds = GetCurrentLineup(uid);
        var lineupSet = lineupIds.ToHashSet();
        var riskRow = AccountRiskHelper.TryGetRow(uid);

        var avatars = new List<AvatarBrief>();
        foreach (var avatar in (avatarData?.FormalAvatars ?? []).OrderByDescending(a => a.Level).ThenBy(a => a.BaseAvatarId))
        {
            var baseId = avatar.BaseAvatarId != 0 ? avatar.BaseAvatarId : avatar.AvatarId;
            var pathId = avatar.AvatarId != 0 ? avatar.AvatarId : baseId;
            var pathInfo = avatar.GetPathInfo(pathId) ?? avatar.GetCurPathInfo();
            var equipItem = pathInfo.EquipId != 0
                ? inventory?.EquipmentItems.FirstOrDefault(e => e.UniqueId == pathInfo.EquipId)
                : null;
            var equipName = equipItem != null && GameData.ItemConfigData.TryGetValue(equipItem.ItemId, out var eqExcel)
                ? (eqExcel.Name ?? "")
                : "";
            var avatarName = GameData.AvatarConfigData.TryGetValue(pathId, out var avExcel) && !string.IsNullOrWhiteSpace(avExcel.Name)
                ? avExcel.Name.Replace("{NICKNAME}", data.Name ?? "")
                : "";
            var relicCount = pathInfo.Relic.Values.Count(uniqueId =>
                uniqueId > 0 && (inventory?.RelicItems.Any(r => r.UniqueId == uniqueId) ?? false));
            var talentCount = pathInfo.EnhanceInfos.GetValueOrDefault(pathInfo.EnhanceId)?.SkillTree.Count ?? 0;

            avatars.Add(new AvatarBrief(
                baseId,
                avatar.Level,
                avatar.Promotion,
                pathInfo.Rank,
                pathId,
                avatarName,
                talentCount,
                equipItem?.ItemId ?? 0,
                equipName,
                equipItem?.Level ?? 0,
                equipItem?.Rank ?? 0,
                relicCount,
                lineupSet.Contains(baseId)));
        }

        var equipmentItems = (inventory?.EquipmentItems ?? [])
            .OrderByDescending(e => e.EquipAvatar > 0)
            .ThenByDescending(e => e.Level)
            .ThenBy(e => e.ItemId)
            .Take(200)
            .Select(e => new PlayerEquipmentBrief(
                e.UniqueId,
                e.ItemId,
                GameData.ItemConfigData.TryGetValue(e.ItemId, out var it) ? (it.Name ?? "") : "",
                e.Level,
                e.Promotion,
                e.Rank,
                e.EquipAvatar,
                e.Locked))
            .ToList();

        var relicItems = (inventory?.RelicItems ?? [])
            .OrderByDescending(r => r.EquipAvatar > 0)
            .ThenByDescending(r => r.Level)
            .ThenBy(r => r.ItemId)
            .Take(200)
            .Select(r =>
            {
                GameData.RelicConfigData.TryGetValue(r.ItemId, out var rc);
                var mainGroup = rc != null ? GameData.RelicMainAffixData.GetValueOrDefault(rc.MainAffixGroup) : null;
                var subGroup = rc != null ? GameData.RelicSubAffixData.GetValueOrDefault(rc.SubAffixGroup) : null;
                var mainProp = mainGroup != null && mainGroup.TryGetValue(r.MainAffix, out var ma)
                    ? ma.Property.ToString()
                    : "";
                var slot = rc != null ? (int)rc.Type : (r.ItemId is >= 30000 and <= 69999 ? r.ItemId % 10 : 0);
                var subs = (r.SubAffixes ?? []).Select(s => new PlayerRelicSubBrief(
                    s.Id,
                    subGroup != null && subGroup.TryGetValue(s.Id, out var sa) ? sa.Property.ToString() : $"#{s.Id}",
                    s.Count,
                    s.Step)).ToList();
                return new PlayerRelicBrief(
                    r.UniqueId,
                    r.ItemId,
                    GameData.ItemConfigData.TryGetValue(r.ItemId, out var it) ? (it.Name ?? "") : "",
                    rc?.SetID ?? 0,
                    slot,
                    r.Level,
                    r.MainAffix,
                    mainProp,
                    subs,
                    r.EquipAvatar,
                    r.Locked,
                    r.Discarded);
            })
            .ToList();

        var materialItems = (inventory?.MaterialItems ?? [])
            .Where(m => m.Count > 0)
            .OrderByDescending(m => m.Count)
            .ThenBy(m => m.ItemId)
            .Take(250)
            .Select(m => new PlayerMaterialBrief(
                m.ItemId,
                GameData.ItemConfigData.TryGetValue(m.ItemId, out var it) ? (it.Name ?? "") : "",
                m.Count))
            .ToList();

        var runningMainIds = missionData?.RunningMainMissionIds.Take(30).ToList() ?? [];
        var runningSubIds = player?.MissionManager != null
            ? player.MissionManager.GetRunningSubMissionIdList().Take(40).ToList()
            : [];

        return Success(new PlayerDetailData(
            uid,
            true,
            player != null,
            data.Name ?? "",
            data.Signature ?? "",
            data.Level,
            data.Exp,
            data.WorldLevel,
            data.Scoin,
            data.Hcoin,
            data.Mcoin,
            data.Stamina,
            Math.Round(data.StaminaReserve, 1),
            data.HeadIcon,
            data.PlaneId,
            data.FloorId,
            data.EntryId,
            data.LastActiveTime,
            data.MonthCardExpireTime,
            data.FakeTimeDate,
            avatars.Count,
            avatars,
            lineupIds,
            missionData?.FinishedMainMissionIds.Count ?? 0,
            missionData?.RunningMainMissionIds.Count ?? 0,
            mailData?.MailList.Count ?? 0,
            inventory?.MaterialItems.Count ?? 0,
            inventory?.EquipmentItems.Count ?? 0,
            inventory?.RelicItems.Count ?? 0,
            player?.BattleInstance != null,
            (player?.RaidManager?.Data.CurRaidId ?? 0) != 0,
            player?.Language ?? "",
            equipmentItems,
            relicItems,
            materialItems,
            runningMainIds,
            runningSubIds,
            ConsoleRoutes.TrySnapshotGridFightRun(uid),
            riskRow?.Tags ?? "",
            riskRow?.ManualNote ?? ""));
    }

    private static async Task<IResult> ExecutePlayerGmAction(int uid, AdminPlayerGmRequest? request)
    {
        request ??= new AdminPlayerGmRequest();
        var database = DatabaseHelper.Instance;
        if (database == null)
            return Error("Database is not initialized");

        var account = AccountData.GetAccountByUid(uid);
        if (account == null)
            return Error("Account not found", statusCode: StatusCodes.Status404NotFound);

        var action = (request.action ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(action))
            return Error("Action is required");

        var connection = Listener.GetActiveConnection(uid);
        var livePlayer = connection?.Player;
        var isOnline = livePlayer != null;
        var channel = isOnline ? "online" : "offline_save";
        string message;

        try
        {
            switch (action)
            {
                case "set_values":
                    message = await ApplyPlayerValuesAsync(uid, livePlayer, database, request);
                    break;
                case "grant_item":
                    message = await GrantItemDualAsync(uid, livePlayer, database, request);
                    break;
                case "unlock_avatar":
                    message = await UnlockAvatarDualAsync(uid, livePlayer, database, request);
                    break;
                case "upgrade_avatar":
                    message = await UpgradeAvatarDualAsync(uid, livePlayer, database, request);
                    break;
                case "upgrade_equipment":
                    message = await UpgradeEquipmentDualAsync(uid, livePlayer, database, request);
                    break;
                case "craft_relic":
                    message = await CraftRelicDualAsync(uid, livePlayer, database, request);
                    break;
                case "build_avatar_relics":
                    message = await BuildAvatarRecommendedRelicsDualAsync(uid, livePlayer, database, request);
                    break;
                case "clean_inventory":
                    message = await CleanInventoryDualAsync(uid, livePlayer, database, request);
                    break;
                case "unstuck":
                    message = await UnstuckDualAsync(uid, connection, database);
                    break;
                case "run_command":
                {
                    if (!isOnline)
                        return Error("该操作依赖实时在线会话，请等待玩家上线后执行，或使用上方的离线存档直改工具。");
                    var lines = (request.command ?? "")
                        .Split(['\n', ';', '；'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .ToList();
                    if (lines.Count is < 1 or > 12)
                        return Error("Provide between 1 and 12 command lines");
                    var outputs = new List<string>();
                    foreach (var raw in lines)
                    {
                        var cmd = raw.StartsWith('/') || raw.StartsWith('@') ? raw : "/" + raw;
                        var res = await MuipManager.RunCommandAsync(
                            MuipManager.CreateLocalSession("admin-gm", isAdmin: true), cmd, uid);
                        if (res.Code != 0)
                            return Error(res.Message);
                        if (!string.IsNullOrWhiteSpace(res.Output))
                            outputs.Add(res.Output.TrimEnd());
                    }
                    message = outputs.Count > 0 ? string.Join("\n", outputs) : "指令已执行完成。";
                    break;
                }
                default:
                    return Error($"Unknown GM action: {action}");
            }
        }
        catch (ArgumentException ex)
        {
            return Error(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return Error(ex.Message);
        }

        AccountRiskHelper.RecordAdminAudit(uid, account.Username ?? "", 0, $"gm_{action}",
            $"[{channel}] {message}");
        return Success(new PlayerGmActionData(uid, action, isOnline, channel, message));
    }

    private static async Task<string> ApplyPlayerValuesAsync(int uid, GameServer.Game.Player.PlayerInstance? livePlayer,
        DatabaseHelper db, AdminPlayerGmRequest req)
    {
        var pd = livePlayer?.Data ?? db.GetInstance<PlayerData>(uid);
        if (pd == null)
            throw new InvalidOperationException("该账号尚未进入游戏生成角色存档，请至少先登录一次。");

        var changes = new List<string>();
        var levelChanged = false;

        if (req.level.HasValue)
        {
            var lv = Math.Clamp(req.level.Value, 1, 70);
            pd.Level = lv;
            if (GameData.PlayerLevelConfigData.Count > 0)
                pd.Exp = GameData.GetPlayerExpRequired(lv);
            levelChanged = true;
            changes.Add($"开拓等级={lv}");
        }

        if (req.world_level.HasValue)
        {
            pd.WorldLevel = Math.Clamp(req.world_level.Value, 0, 6);
            changes.Add($"均衡等级={pd.WorldLevel}");
        }

        if (req.hcoin.HasValue)
        {
            pd.Hcoin = Math.Max(0, req.hcoin.Value);
            changes.Add($"星琼={pd.Hcoin}");
        }

        if (req.mcoin.HasValue)
        {
            pd.Mcoin = Math.Max(0, req.mcoin.Value);
            changes.Add($"古老梦华={pd.Mcoin}");
        }

        if (req.scoin.HasValue)
        {
            pd.Scoin = Math.Max(0, req.scoin.Value);
            changes.Add($"信用点={pd.Scoin}");
        }

        if (req.stamina.HasValue)
        {
            pd.Stamina = Math.Clamp(req.stamina.Value, 0, 2400);
            changes.Add($"开拓力={pd.Stamina}");
        }

        if (req.stamina_reserve.HasValue)
        {
            pd.StaminaReserve = Math.Clamp(req.stamina_reserve.Value, 0, 2400);
            changes.Add($"后备开拓力={pd.StaminaReserve:0}");
        }

        if (req.month_card_days.HasValue)
        {
            var days = Math.Clamp(req.month_card_days.Value, 0, 180);
            pd.MonthCardExpireTime = days == 0 ? 0 : Extensions.GetUnixSec() + days * 86400L;
            changes.Add(days == 0 ? "清除月卡" : $"月卡剩余={days}天");
        }

        if (req.fake_time_date.HasValue)
        {
            pd.FakeTimeDate = Math.Max(0, req.fake_time_date.Value);
            changes.Add($"固定日期={pd.FakeTimeDate}");
        }

        if (changes.Count == 0)
            throw new ArgumentException("请至少修改一项玩家数值。");

        if (livePlayer != null)
        {
            if (levelChanged) livePlayer.OnLevelChange();
            await livePlayer.SendPacket(new PacketPlayerSyncScNotify(livePlayer.ToProto()));
            if (levelChanged) await livePlayer.OnLevelUp();
        }

        DatabaseHelper.MarkDirty(uid);
        DatabaseHelper.SaveDatabaseType(pd);
        return "已更新玩家数值：" + string.Join("、", changes);
    }

    private static async Task<string> GrantItemDualAsync(int uid, GameServer.Game.Player.PlayerInstance? livePlayer,
        DatabaseHelper db, AdminPlayerGmRequest req)
    {
        var itemId = req.item_id ?? 0;
        if (itemId <= 0)
            throw new ArgumentException("请选择有效的物品或光锥 ID。");

        var count = Math.Clamp(req.count ?? 1, 1, 9_999_999);
        var level = Math.Clamp(req.level ?? 1, 1, 80);
        var rank = Math.Clamp(req.rank ?? 1, 1, 5);

        if (livePlayer != null)
        {
            var cmd = $"/give {itemId} x{count} l{level} r{rank}";
            var res = await MuipManager.RunCommandAsync(
                MuipManager.CreateLocalSession("admin-gm", isAdmin: true), cmd, uid);
            if (res.Code != 0) throw new InvalidOperationException(res.Message);
            return string.IsNullOrWhiteSpace(res.Output) ? $"已在线发放 #{itemId} ×{count}" : res.Output.TrimEnd();
        }

        // Offline currency or inventory write
        if (itemId is 1 or 2 or 3 or 11)
        {
            var pd = db.GetInstance<PlayerData>(uid)
                     ?? throw new InvalidOperationException("该账号尚未创建角色存档。");
            switch (itemId)
            {
                case 1: pd.Hcoin = (int)Math.Min(int.MaxValue, (long)pd.Hcoin + count); break;
                case 2: pd.Scoin = (int)Math.Min(int.MaxValue, (long)pd.Scoin + count); break;
                case 3: pd.Mcoin = (int)Math.Min(int.MaxValue, (long)pd.Mcoin + count); break;
                case 11: pd.Stamina = Math.Clamp(pd.Stamina + count, 0, 2400); break;
            }
            DatabaseHelper.MarkDirty(uid);
            DatabaseHelper.SaveDatabaseType(pd);
            return $"已离线写入货币 #{itemId} +{count}";
        }

        var inv = db.GetInstanceOrCreateNew<InventoryData>(uid);
        var isEquip = GameData.EquipmentConfigData.ContainsKey(itemId) || itemId is >= 20000 and <= 29999;
        if (isEquip)
        {
            var grantCnt = Math.Min(count, 50);
            var promo = GameData.PlayerLevelConfigData.Count > 0 ? GameData.GetMinPromotionForLevel(level) : (level > 70 ? 6 : 0);
            for (var i = 0; i < grantCnt; i++)
            {
                inv.EquipmentItems.Add(new ItemData
                {
                    UniqueId = ++inv.NextUniqueId,
                    ItemId = itemId,
                    Count = 1,
                    Level = level,
                    Promotion = promo,
                    Rank = rank
                });
            }
            DatabaseHelper.MarkDirty(uid);
            DatabaseHelper.SaveDatabaseType(inv);
            return $"已离线发放光锥 #{itemId} (Lv.{level} 叠影{rank}) ×{grantCnt}";
        }

        var existing = inv.MaterialItems.FirstOrDefault(m => m.ItemId == itemId);
        if (existing != null)
            existing.Count = (int)Math.Min(int.MaxValue, (long)existing.Count + count);
        else
            inv.MaterialItems.Add(new ItemData { ItemId = itemId, Count = count, Level = 1, Rank = 1 });

        DatabaseHelper.MarkDirty(uid);
        DatabaseHelper.SaveDatabaseType(inv);
        return $"已离线发放材料/物品 #{itemId} ×{count}";
    }

    private static async Task<string> UnlockAvatarDualAsync(int uid, GameServer.Game.Player.PlayerInstance? livePlayer,
        DatabaseHelper db, AdminPlayerGmRequest req)
    {
        var avatarId = req.avatar_id ?? 0;
        if (avatarId <= 0)
            throw new ArgumentException("请选择有效的角色 ID。");
        var autoMax = req.auto_max == true;

        if (livePlayer != null)
        {
            var r1 = await MuipManager.RunCommandAsync(
                MuipManager.CreateLocalSession("admin-gm", isAdmin: true), $"/avatar get {avatarId}", uid);
            if (r1.Code != 0) throw new InvalidOperationException(r1.Message);
            if (autoMax)
            {
                await MuipManager.RunCommandAsync(MuipManager.CreateLocalSession("admin-gm", isAdmin: true), $"/avatar level {avatarId} 80", uid);
                await MuipManager.RunCommandAsync(MuipManager.CreateLocalSession("admin-gm", isAdmin: true), $"/avatar rank {avatarId} 6", uid);
                await MuipManager.RunCommandAsync(MuipManager.CreateLocalSession("admin-gm", isAdmin: true), $"/avatar talent {avatarId} 10", uid);
            }
            return autoMax ? $"已在线解锁并满配角色 #{avatarId}" : (r1.Output.TrimEnd().Length > 0 ? r1.Output.TrimEnd() : $"已在线解锁角色 #{avatarId}");
        }

        var avatarData = db.GetInstanceOrCreateNew<AvatarData>(uid);
        var baseId = GameData.MultiplePathAvatarConfigData.TryGetValue(avatarId, out var multi)
            ? multi.BaseAvatarID
            : avatarId;
        var formal = avatarData.FindByAnyId(baseId);
        if (formal == null)
        {
            formal = new FormalAvatarInfo(baseId, avatarId, addSkills: GameData.AvatarConfigData.Count > 0)
            {
                Level = autoMax ? 80 : 1,
                Promotion = autoMax ? (GameData.PlayerLevelConfigData.Count > 0 ? GameData.GetMinPromotionForLevel(80) : 6) : 0,
                Timestamp = Extensions.GetUnixSec()
            };
            avatarData.FormalAvatars.Add(formal);
        }

        var pathInfo = formal.GetPathInfo(avatarId) ?? formal.GetCurPathInfo();
        if (autoMax)
        {
            formal.Level = 80;
            formal.Promotion = GameData.PlayerLevelConfigData.Count > 0 ? GameData.GetMinPromotionForLevel(80) : 6;
            pathInfo.Rank = 6;
            if (GameData.AvatarConfigData.TryGetValue(pathInfo.PathId, out var excel))
            {
                foreach (var talent in excel.SkillTree.GetValueOrDefault(pathInfo.EnhanceId, []))
                    pathInfo.GetSkillTree()[talent.PointID] = Math.Min(10, talent.MaxLevel);
            }
        }

        DatabaseHelper.MarkDirty(uid);
        DatabaseHelper.SaveDatabaseType(avatarData);
        return autoMax ? $"已离线解锁并拉满角色 #{avatarId}" : $"已离线解锁角色 #{avatarId}";
    }

    private static async Task<string> UpgradeAvatarDualAsync(int uid, GameServer.Game.Player.PlayerInstance? livePlayer,
        DatabaseHelper db, AdminPlayerGmRequest req)
    {
        var avatarId = req.avatar_id ?? 0;
        if (avatarId == 0)
            throw new ArgumentException("请指定角色 ID（-1 代表全部已拥有角色）。");
        var mode = (req.mode ?? "max").Trim().ToLowerInvariant();
        var targetLv = Math.Clamp(req.level ?? 80, 1, 80);
        var targetRank = Math.Clamp(req.rank ?? 6, 0, 6);
        var targetTalent = Math.Clamp(req.talent ?? 10, 0, 10);

        if (livePlayer != null)
        {
            var session = MuipManager.CreateLocalSession("admin-gm", isAdmin: true);
            var outputs = new List<string>();
            if (mode is "level" or "max")
            {
                var r = await MuipManager.RunCommandAsync(session, $"/avatar level {avatarId} {targetLv}", uid);
                if (r.Code != 0) throw new InvalidOperationException(r.Message);
                if (!string.IsNullOrWhiteSpace(r.Output)) outputs.Add(r.Output.Trim());
            }
            if (mode is "rank" or "max")
            {
                var r = await MuipManager.RunCommandAsync(session, $"/avatar rank {avatarId} {targetRank}", uid);
                if (r.Code != 0) throw new InvalidOperationException(r.Message);
                if (!string.IsNullOrWhiteSpace(r.Output)) outputs.Add(r.Output.Trim());
            }
            if (mode is "talent" or "max")
            {
                var r = await MuipManager.RunCommandAsync(session, $"/avatar talent {avatarId} {targetTalent}", uid);
                if (r.Code != 0) throw new InvalidOperationException(r.Message);
                if (!string.IsNullOrWhiteSpace(r.Output)) outputs.Add(r.Output.Trim());
            }
            return string.Join(" | ", outputs);
        }

        var avatarData = db.GetInstance<AvatarData>(uid);
        if (avatarData == null || avatarData.FormalAvatars.Count == 0)
            throw new InvalidOperationException("该账号尚未拥有任何角色存档。");

        var targets = avatarId == -1
            ? avatarData.FormalAvatars
            : (avatarData.FindByAnyId(avatarId) is { } single ? [single] : []);
        if (targets.Count == 0)
            throw new InvalidOperationException($"角色 #{avatarId} 尚未拥有，请先解锁角色。");

        foreach (var av in targets)
        {
            if (mode is "level" or "max")
            {
                av.Level = targetLv;
                av.Promotion = GameData.PlayerLevelConfigData.Count > 0 ? GameData.GetMinPromotionForLevel(targetLv) : (targetLv > 70 ? 6 : 0);
            }
            var paths = avatarId == -1
                ? av.PathInfos.Values.ToList()
                : [av.GetPathInfo(avatarId) ?? av.GetCurPathInfo()];
            foreach (var p in paths)
            {
                if (mode is "rank" or "max")
                    p.Rank = targetRank;
                if ((mode is "talent" or "max") && GameData.AvatarConfigData.TryGetValue(p.PathId, out var excel))
                {
                    foreach (var talent in excel.SkillTree.GetValueOrDefault(p.EnhanceId, []))
                        p.GetSkillTree()[talent.PointID] = Math.Min(targetTalent, talent.MaxLevel);
                }
            }
        }

        DatabaseHelper.MarkDirty(uid);
        DatabaseHelper.SaveDatabaseType(avatarData);
        return avatarId == -1
            ? $"已离线更新全部 {targets.Count} 名角色的养成进度 ({mode})"
            : $"已离线更新角色 #{avatarId} 的养成进度 ({mode})";
    }

    private static async Task<string> UpgradeEquipmentDualAsync(int uid, GameServer.Game.Player.PlayerInstance? livePlayer,
        DatabaseHelper db, AdminPlayerGmRequest req)
    {
        var inv = livePlayer?.InventoryManager?.Data ?? db.GetInstance<InventoryData>(uid);
        if (inv == null || inv.EquipmentItems.Count == 0)
            throw new InvalidOperationException("背包中没有光锥。");

        var uniqueId = req.unique_id ?? -1;
        var targetLv = Math.Clamp(req.level ?? 80, 1, 80);
        var targetRank = Math.Clamp(req.rank ?? 5, 1, 5);
        var promo = GameData.PlayerLevelConfigData.Count > 0 ? GameData.GetMinPromotionForLevel(targetLv) : 6;

        var items = uniqueId == -1
            ? inv.EquipmentItems.Where(e => e.EquipAvatar > 0).ToList()
            : inv.EquipmentItems.Where(e => e.UniqueId == uniqueId).ToList();
        if (items.Count == 0)
            throw new InvalidOperationException(uniqueId == -1 ? "当前没有已装备的光锥。" : $"找不到光锥实例 #{uniqueId}。");

        foreach (var eq in items)
        {
            eq.Level = targetLv;
            eq.Promotion = promo;
            eq.Rank = targetRank;
        }

        if (livePlayer != null)
            await livePlayer.SendPacket(new PacketPlayerSyncScNotify(items));

        DatabaseHelper.MarkDirty(uid);
        DatabaseHelper.SaveDatabaseType(inv);
        return $"已将 {items.Count} 把光锥调整至 Lv.{targetLv} · 叠影 {targetRank}";
    }

    private static async Task<string> CraftRelicDualAsync(int uid, GameServer.Game.Player.PlayerInstance? livePlayer,
        DatabaseHelper db, AdminPlayerGmRequest req)
    {
        var relicId = req.item_id ?? 0;
        if (relicId <= 0)
            throw new ArgumentException("请选择有效的遗器部件。");
        var level = Math.Clamp(req.level ?? 15, 0, 15);
        var count = Math.Clamp(req.count ?? 1, 1, 20);
        var mainAffix = Math.Max(0, req.main_affix ?? 0);

        var subPairs = new List<(int Id, int Count)>();
        if (!string.IsNullOrWhiteSpace(req.subs))
        {
            foreach (var token in req.subs.Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var parts = token.Split(':');
                if (parts.Length != 2 || !int.TryParse(parts[0], out var sId) || !int.TryParse(parts[1], out var sCnt) ||
                    sId <= 0 || sCnt is < 1 or > 6)
                    throw new ArgumentException($"副词条格式无效：{token}");
                if (subPairs.Any(p => p.Id == sId))
                    throw new ArgumentException("单件遗器的副词条不能重复。");
                subPairs.Add((sId, sCnt));
            }
        }
        if (subPairs.Count > 4)
            throw new ArgumentException("单件遗器最多 4 条副词条。");

        if (livePlayer != null)
        {
            var args = new List<string> { relicId.ToString() };
            if (mainAffix > 0) args.Add(mainAffix.ToString());
            args.AddRange(subPairs.Select(s => $"{s.Id}:{s.Count}"));
            args.Add($"l{level}");
            if (count > 1) args.Add($"x{count}");
            var res = await MuipManager.RunCommandAsync(
                MuipManager.CreateLocalSession("admin-gm", isAdmin: true),
                "/relic " + string.Join(" ", args), uid);
            if (res.Code != 0) throw new InvalidOperationException(res.Message);
            return res.Output.TrimEnd();
        }

        if (!GameData.RelicConfigData.TryGetValue(relicId, out var relicConf) ||
            !GameData.RelicMainAffixData.TryGetValue(relicConf.MainAffixGroup, out var mainGroup) ||
            !GameData.RelicSubAffixData.TryGetValue(relicConf.SubAffixGroup, out var subGroup))
        {
            throw new InvalidOperationException("当前未加载遗器配置表，离线定制需要服务端已加载 Resource.bin。");
        }
        if (mainAffix > 0 && !mainGroup.ContainsKey(mainAffix))
            throw new ArgumentException("主词条与该遗器部位不匹配。");
        if (subPairs.Any(s => !subGroup.ContainsKey(s.Id)))
            throw new ArgumentException("存在无效的副词条编号。");

        var inv = db.GetInstanceOrCreateNew<InventoryData>(uid);
        for (var i = 0; i < count; i++)
        {
            var item = new ItemData
            {
                UniqueId = ++inv.NextUniqueId,
                ItemId = relicId,
                Level = level,
                Count = 1,
                MainAffix = mainAffix
            };
            if (item.MainAffix == 0) item.AddRandomRelicMainAffix();
            item.AddRelicSubAffix(subPairs);
            var initSubCnt = Random.Shared.Next(3, 5);
            item.AddRandomRelicSubAffix(initSubCnt - subPairs.Count);
            if (initSubCnt == 3 && level / 3 > 0) item.AddRandomRelicSubAffix();
            var remainUpCnt = level / 3 - (4 - initSubCnt) - subPairs.Sum(x => x.Count);
            item.IncreaseRandomRelicSubAffix(remainUpCnt);
            inv.RelicItems.Add(item);
        }

        DatabaseHelper.MarkDirty(uid);
        DatabaseHelper.SaveDatabaseType(inv);
        return $"已离线铸造并发放遗器 #{relicId} (+{level}) ×{count}";
    }

    private static async Task<string> BuildAvatarRecommendedRelicsDualAsync(int uid,
        GameServer.Game.Player.PlayerInstance? livePlayer, DatabaseHelper db, AdminPlayerGmRequest req)
    {
        var avatarId = req.avatar_id ?? 0;
        if (avatarId <= 0)
            throw new ArgumentException("请指定目标角色 ID。");

        var gd = ConsoleRoutes.GetCachedConsoleGameData();
        if (!gd.has_resource_tables || gd.relics.Count == 0)
            throw new InvalidOperationException("当前未加载遗器资源表，无法自动生成毕业套装。");

        var hint = gd.recommendations.FirstOrDefault(r => r.avatar_id == avatarId)
                   ?? gd.recommendations.FirstOrDefault();
        if (hint == null)
            throw new InvalidOperationException("未找到该角色的遗器推荐配置。");

        var avatarData = livePlayer?.AvatarManager?.Data ?? db.GetInstance<AvatarData>(uid);
        var owned = avatarData?.FindByAnyId(avatarId);
        if (owned == null)
            throw new InvalidOperationException("角色尚未拥有，请先解锁该角色再装配毕业遗器。");

        var inv = livePlayer?.InventoryManager?.Data ?? db.GetInstanceOrCreateNew<InventoryData>(uid);
        var pathInfo = owned.GetPathInfo(avatarId) ?? owned.GetCurPathInfo();
        var equipNow = req.auto_equip != false;
        var craftedItems = new List<ItemData>();

        for (var slot = 1; slot <= 6; slot++)
        {
            var targetSet = slot <= 4 ? hint.set4_id : hint.set2_id;
            var piece = gd.relics.FirstOrDefault(p => p.set_id == targetSet && p.slot == slot)
                        ?? gd.relics.FirstOrDefault(p => p.slot == slot);
            if (piece == null) continue;

            var mains = gd.main_groups.GetValueOrDefault(piece.main_group.ToString(), []);
            var subsMeta = gd.sub_groups.GetValueOrDefault(piece.sub_group.ToString(), []);
            var desiredMainProp = hint.slot_props.GetValueOrDefault(slot.ToString(), "");
            var mainId = mains.FirstOrDefault(m => m.prop == desiredMainProp)?.id
                         ?? mains.FirstOrDefault()?.id ?? 1;
            var actualMainProp = mains.FirstOrDefault(m => m.id == mainId)?.prop ?? "";

            var chosenSubs = new List<(int Id, int Count)>();
            var rollPlan = new[] { 3, 3, 2, 1 };
            foreach (var subProp in hint.sub_props)
            {
                if (subProp == actualMainProp || chosenSubs.Count >= 4) continue;
                var match = subsMeta.FirstOrDefault(s => s.prop == subProp);
                if (match != null && chosenSubs.All(c => c.Id != match.id))
                    chosenSubs.Add((match.id, rollPlan[chosenSubs.Count]));
            }
            foreach (var fallbackProp in new[] { "CriticalChanceBase", "CriticalDamageBase", "SpeedDelta", "AttackAddedRatio", "HPAddedRatio", "StatusResistanceBase" })
            {
                if (chosenSubs.Count >= 4) break;
                if (fallbackProp == actualMainProp) continue;
                var match = subsMeta.FirstOrDefault(s => s.prop == fallbackProp);
                if (match != null && chosenSubs.All(c => c.Id != match.id))
                    chosenSubs.Add((match.id, rollPlan[chosenSubs.Count]));
            }

            if (livePlayer != null && !equipNow)
            {
                var subTokens = string.Join(" ", chosenSubs.Select(s => $"{s.Id}:{s.Count}"));
                await MuipManager.RunCommandAsync(
                    MuipManager.CreateLocalSession("admin-gm", isAdmin: true),
                    $"/relic {piece.relic_id} {mainId} {subTokens} l15", uid);
                continue;
            }

            var item = new ItemData
            {
                UniqueId = ++inv.NextUniqueId,
                ItemId = piece.relic_id,
                Level = 15,
                Count = 1,
                MainAffix = mainId,
                Locked = true
            };
            item.AddRelicSubAffix(chosenSubs);
            if (equipNow)
            {
                if (pathInfo.Relic.TryGetValue(slot, out var oldUid) && oldUid > 0)
                {
                    var oldItem = inv.RelicItems.FirstOrDefault(r => r.UniqueId == oldUid);
                    if (oldItem != null) oldItem.EquipAvatar = 0;
                }
                item.EquipAvatar = owned.BaseAvatarId;
                pathInfo.Relic[slot] = item.UniqueId;
            }
            inv.RelicItems.Add(item);
            craftedItems.Add(item);
        }

        if (livePlayer != null && craftedItems.Count > 0)
        {
            await livePlayer.SendPacket(new PacketPlayerSyncScNotify(craftedItems));
            await livePlayer.SendPacket(new PacketPlayerSyncScNotify(owned));
        }

        DatabaseHelper.MarkDirty(uid);
        DatabaseHelper.SaveDatabaseType(inv);
        if (avatarData != null) DatabaseHelper.SaveDatabaseType(avatarData);
        return $"已为角色 #{avatarId} 生成{(equipNow ? "并穿戴" : "")} 6 件 +15 推荐毕业遗器。";
    }

    private static async Task<string> CleanInventoryDualAsync(int uid,
        GameServer.Game.Player.PlayerInstance? livePlayer, DatabaseHelper db, AdminPlayerGmRequest req)
    {
        var kind = (req.mode ?? "relic").Trim().ToLowerInvariant();
        if (kind is not ("relic" or "equipment"))
            throw new ArgumentException("Kind must be relic or equipment");
        var maxLv = Math.Clamp(req.level ?? 80, 0, 80);
        var discardedOnly = req.discarded_only == true;

        if (livePlayer?.InventoryManager is { } invManager)
        {
            var src = kind == "relic" ? invManager.Data.RelicItems : invManager.Data.EquipmentItems;
            var targets = src
                .Where(i => i.EquipAvatar == 0 && !i.Locked && i.Level <= maxLv && (!discardedOnly || i.Discarded))
                .Select(i => (i.ItemId, i.Count, i.UniqueId))
                .ToList();
            if (targets.Count > 0)
                await invManager.RemoveItems(targets);
            return $"已在线清理 {targets.Count} 件未装备且未锁定的{(kind == "relic" ? "遗器" : "光锥")}。";
        }

        var inv = db.GetInstance<InventoryData>(uid);
        if (inv == null) return "背包为空，清理 0 件。";
        var list = kind == "relic" ? inv.RelicItems : inv.EquipmentItems;
        var removed = list.RemoveAll(i => i.EquipAvatar == 0 && !i.Locked && i.Level <= maxLv && (!discardedOnly || i.Discarded));
        if (removed > 0)
        {
            DatabaseHelper.MarkDirty(uid);
            DatabaseHelper.SaveDatabaseType(inv);
        }
        return $"已离线清理 {removed} 件未装备且未锁定的{(kind == "relic" ? "遗器" : "光锥")}。";
    }

    private static async Task<string> UnstuckDualAsync(int uid, Connection? connection, DatabaseHelper db)
    {
        if (connection != null)
        {
            ConnectionDisconnectHelper.KickByGm(connection);
            await Task.Delay(80);
        }

        var pd = db.GetInstance<PlayerData>(uid)
                 ?? throw new InvalidOperationException("该账号尚未生成角色存档。");

        pd.Pos = new Position(99, 62, -4800);
        pd.Rot = new Position();
        pd.PlaneId = 20001;
        pd.FloorId = 20001001;
        pd.EntryId = 2000101;
        DatabaseHelper.MarkDirty(uid);
        DatabaseHelper.SaveDatabaseType(pd);

        var raid = db.GetInstance<RaidData>(uid);
        if (raid is { CurRaidId: not 0 })
        {
            raid.CurRaidId = 0;
            raid.CurRaidWorldLevel = 0;
            DatabaseHelper.MarkDirty(uid);
            DatabaseHelper.SaveDatabaseType(raid);
        }

        return "已清除异常副本状态并将角色坐标安全重置至空间站「黑塔」主控舱段。";
    }

    private static PlayerDetailData EmptyPlayerDetail(int uid)
    {
        return new PlayerDetailData(uid, false, false, "", "", 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            [], [], 0, 0, 0, 0, 0, 0, false, false, "");
    }

    private static SessionInfo ToSessionInfo(Connection connection)
    {
        var player = connection.Player;
        var data = player?.Data;
        return new SessionInfo(
            player?.Uid ?? 0,
            data?.Name ?? "",
            data?.Level ?? 0,
            data?.WorldLevel ?? 0,
            connection.RemoteEndPoint.ToString(),
            connection.State.ToString(),
            connection.ConversationId ?? 0,
            data?.PlaneId ?? 0,
            data?.FloorId ?? 0,
            data?.EntryId ?? 0,
            player?.BattleInstance != null,
            (player?.RaidManager?.Data.CurRaidId ?? 0) != 0,
            player?.Language ?? "",
            player != null ? GetCurrentLineup(player.Uid) : [],
            data?.LastActiveTime ?? 0,
            player != null);
    }

    private static List<int> GetCurrentLineup(int uid)
    {
        var lineupData = DatabaseHelper.Instance?.GetInstance<LineupData>(uid);
        if (lineupData == null) return [];

        return lineupData.Lineups.TryGetValue(lineupData.GetCurLineupIndex(), out var lineup)
            ? (lineup.BaseAvatars ?? []).Select(avatar => avatar.BaseAvatarId).Where(id => id > 0).ToList()
            : [];
    }

    public class AdminPlayerGmRequest
    {
        public string? action { get; set; }
        public string? mode { get; set; }
        public string? command { get; set; }
        public int? avatar_id { get; set; }
        public int? item_id { get; set; }
        public int? unique_id { get; set; }
        public int? count { get; set; }
        public int? level { get; set; }
        public int? world_level { get; set; }
        public int? rank { get; set; }
        public int? talent { get; set; }
        public int? main_affix { get; set; }
        public string? subs { get; set; }
        public int? hcoin { get; set; }
        public int? mcoin { get; set; }
        public int? scoin { get; set; }
        public int? stamina { get; set; }
        public double? stamina_reserve { get; set; }
        public int? month_card_days { get; set; }
        public int? fake_time_date { get; set; }
        public bool? auto_max { get; set; }
        public bool? auto_equip { get; set; }
        public bool? discarded_only { get; set; }
    }
}
