using March7thHoney.Command;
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
using March7thHoney.Util;
using March7thHoney.WebServer.Handler;
using March7thHoney.WebServer.Http;
using March7thHoney.WebServer.Server;
using March7thHoney.WebServer.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace March7thHoney.WebServer.Controllers;

public static partial class ConsoleRoutes
{
    private static ConsoleGameData? _cachedGameData;
    private static int _cachedRelicCount = -1;
    private static readonly object GameDataCacheLock = new();

    private static void MapConsoleFeatureRoutes(IEndpointRouteBuilder app)
    {
        app.MapPost("/player/profile", (Delegate)GetPlayerProfile);
        app.MapPost("/player/gamedata", (Delegate)GetConsoleGameData);
        app.MapPost("/player/unstuck", (Delegate)SelfUnstuck);
        app.MapPost("/player/upgrade-avatar", (Delegate)UpgradeOwnedAvatar);
        app.MapPost("/player/craft-relic", (Delegate)CraftRelic);
        app.MapPost("/player/clean-inventory", (Delegate)CleanInventory);
        app.MapPost("/player/update-profile", (Delegate)UpdatePlayerProfile);
        app.MapPost("/player/password", (Delegate)ChangePlayerPassword);
        app.MapPost("/player/revoke-sessions", (Delegate)RevokeOtherSessions);
    }

    private static bool RejectCrossOriginBrowser(HttpContext ctx, out IResult error)
    {
        if (PlayerBrowserSession.Requested(ctx.Request) && !PlayerBrowserSession.Allowed(ctx.Request))
        {
            error = ConsoleJson(1, "Invalid browser origin.", null, 403);
            return true;
        }

        error = default!;
        return false;
    }

    private static async Task<IResult> GetPlayerProfile(HttpContext ctx)
    {
        ctx.Response.Headers.CacheControl = "no-store";
        if (RejectCrossOriginBrowser(ctx, out var originErr)) return originErr;
        var body = await ReadBodyAsync(ctx.Request);
        if (!TryAuthenticate(ctx, body, out var account, out _, out var authErr)) return authErr;

        var uid = account.Uid;
        var db = DatabaseHelper.Instance;
        var connection = Listener.GetActiveConnection(uid);
        var livePlayer = connection?.Player;
        var data = livePlayer?.Data ?? db?.GetInstance<PlayerData>(uid);
        var avatarData = livePlayer?.AvatarManager?.Data ?? db?.GetInstance<AvatarData>(uid);
        var inventory = livePlayer?.InventoryManager?.Data ?? db?.GetInstance<InventoryData>(uid);
        var lineupData = db?.GetInstance<LineupData>(uid);
        var missionData = db?.GetInstance<MissionData>(uid);
        var mailData = db?.GetInstance<MailData>(uid);
        var riskRow = AccountRiskHelper.TryGetRow(uid);

        var lineupIds = new List<int>();
        if (lineupData != null && lineupData.Lineups.TryGetValue(lineupData.GetCurLineupIndex(), out var curLineup))
        {
            lineupIds = (curLineup.BaseAvatars ?? [])
                .Select(a => a.BaseAvatarId)
                .Where(id => id > 0)
                .ToList();
        }
        var lineupSet = lineupIds.ToHashSet();

        var avatars = new List<ConsoleAvatarInfo>();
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
                ? avExcel.Name.Replace("{NICKNAME}", data?.Name ?? "")
                : "";
            var relicCount = pathInfo.Relic.Values.Count(uniqueId =>
                uniqueId > 0 && (inventory?.RelicItems.Any(r => r.UniqueId == uniqueId) ?? false));

            avatars.Add(new ConsoleAvatarInfo(
                baseId,
                pathId,
                avatarName,
                avatar.Level,
                avatar.Promotion,
                pathInfo.Rank,
                equipItem?.ItemId ?? 0,
                equipName,
                equipItem?.Level ?? 0,
                equipItem?.Rank ?? 0,
                relicCount,
                pathInfo.EnhanceInfos.GetValueOrDefault(pathInfo.EnhanceId)?.SkillTree.Count ?? 0,
                lineupSet.Contains(baseId)));
        }

        var mails = (mailData?.MailList ?? [])
            .OrderByDescending(m => m.SendTime)
            .Take(40)
            .Select(m => new ConsoleMailItem(
                m.MailID,
                m.Title ?? "",
                m.SenderName ?? "",
                m.SendTime,
                m.ExpireTime,
                m.IsRead,
                m.Attachment?.Items?.Count ?? 0))
            .ToList();

        var emailLinked = LegacyEmailBinding.HasVerifiedMailbox(account) || account.WebsiteBindingOwner != null;
        var deviceCount = AccountBanHelper.ParseIdentityKeys(account.KnownIdentityKeys)
            .Count(k => k.StartsWith("device:", StringComparison.Ordinal));
        var security = new ConsoleSecurityInfo(
            account.HasPassword(),
            account.IsEmailVerified,
            emailLinked,
            MaskEmail(account.Email),
            account.RegistrationIp ?? "",
            account.LastIp ?? "",
            account.CreatedAt,
            account.LastSeenAt,
            deviceCount,
            (account.KnownDeviceIds ?? []).Select(d => MaskDevice(d)).Distinct().Take(10).ToList(),
            (account.KnownIpAddresses ?? []).TakeLast(8).Reverse().ToList(),
            riskRow?.BatchRestricted == true && riskRow.ManualState != AccountRiskData.StateWhitelisted);

        var profile = new ConsoleProfileData(
            uid,
            account.Username ?? "",
            data?.Name ?? "",
            data?.Signature ?? "",
            account.GetRole(),
            livePlayer != null,
            data?.Level ?? 1,
            data?.Exp ?? 0,
            data?.WorldLevel ?? 0,
            data?.Scoin ?? 0,
            data?.Hcoin ?? 0,
            data?.Mcoin ?? 0,
            data?.Stamina ?? 0,
            Math.Round(data?.StaminaReserve ?? 0, 1),
            data?.FakeTimeDate ?? 0,
            data?.PlaneId ?? 0,
            data?.FloorId ?? 0,
            data?.EntryId ?? 0,
            livePlayer?.BattleInstance != null,
            (livePlayer?.RaidManager?.Data.CurRaidId ?? 0) != 0,
            missionData?.FinishedMainMissionIds.Count ?? 0,
            missionData?.RunningMainMissionIds.Count ?? 0,
            inventory?.MaterialItems.Count ?? 0,
            inventory?.EquipmentItems.Count ?? 0,
            inventory?.RelicItems.Count ?? 0,
            lineupIds,
            avatars,
            mails,
            security);

        return Results.Json(new ConsoleEnvelope<ConsoleProfileData>(0, "OK", profile));
    }

    internal static ConsoleGameData GetCachedConsoleGameData()
    {
        lock (GameDataCacheLock)
        {
            var currentCount = GameData.RelicConfigData.Count;
            if (_cachedGameData == null || _cachedRelicCount != currentCount)
            {
                _cachedGameData = BuildConsoleGameData();
                _cachedRelicCount = currentCount;
            }

            return _cachedGameData;
        }
    }

    private static async Task<IResult> GetConsoleGameData(HttpContext ctx)
    {
        if (RejectCrossOriginBrowser(ctx, out var originErr)) return originErr;
        var body = await ReadBodyAsync(ctx.Request);
        if (!TryAuthenticate(ctx, body, out _, out _, out var authErr)) return authErr;

        return Results.Json(new ConsoleEnvelope<ConsoleGameData>(0, "OK", GetCachedConsoleGameData()));
    }

    private static ConsoleGameData BuildConsoleGameData()
    {
        if (GameData.RelicConfigData.Count > 0 && GameData.RelicMainAffixData.Count > 0 &&
            GameData.RelicSubAffixData.Count > 0)
        {
            // Prefer 5-star relics; if a set only has 4-star pieces, take the highest rarity per (SetID, Type).
            var pieces = GameData.RelicConfigData.Values
                .Where(r => r.Type != RelicTypeEnum.Unknow && r.SetID > 0)
                .GroupBy(r => (r.SetID, r.Type))
                .Select(g => g.OrderByDescending(r => r.MaxLevel).ThenByDescending(r => (int)r.Rarity).ThenByDescending(r => r.ID).First())
                .OrderBy(r => r.SetID)
                .ThenBy(r => (int)r.Type)
                .Select(r => new ConsoleRelicPieceMeta(
                    r.ID,
                    r.SetID,
                    (int)r.Type,
                    GameData.ItemConfigData.TryGetValue(r.ID, out var item) ? (item.Name ?? "") : "",
                    r.MainAffixGroup,
                    r.SubAffixGroup,
                    r.MaxLevel > 0 ? r.MaxLevel : 15))
                .ToList();

            var usedMainGroups = pieces.Select(p => p.main_group).Distinct().ToHashSet();
            var mainGroups = new Dictionary<string, List<ConsoleAffixMeta>>();
            foreach (var groupId in usedMainGroups)
            {
                if (!GameData.RelicMainAffixData.TryGetValue(groupId, out var dict)) continue;
                mainGroups[groupId.ToString()] = dict.Values
                    .OrderBy(a => a.AffixID)
                    .Select(a => new ConsoleAffixMeta(a.AffixID, a.Property.ToString(), 0))
                    .ToList();
            }

            var usedSubGroups = pieces.Select(p => p.sub_group).Distinct().ToHashSet();
            var subGroups = new Dictionary<string, List<ConsoleAffixMeta>>();
            foreach (var groupId in usedSubGroups)
            {
                if (!GameData.RelicSubAffixData.TryGetValue(groupId, out var dict)) continue;
                subGroups[groupId.ToString()] = dict.Values
                    .OrderBy(a => a.AffixID)
                    .Select(a => new ConsoleAffixMeta(a.AffixID, a.Property.ToString(), a.StepNum))
                    .ToList();
            }

            var recommendations = new List<ConsoleAvatarBuildHint>();
            foreach (var (avatarId, rec) in GameData.AvatarRelicRecommendData)
            {
                var set4 = (int)rec.Set4IDList.FirstOrDefault();
                var set2 = (int)rec.Set2IDList.FirstOrDefault();
                if (set4 == 0 && set2 == 0) continue;

                var slotProps = new Dictionary<string, string>();
                foreach (var prop in rec.PropertyList)
                    slotProps[((int)prop.RelicType).ToString()] = prop.PropertyType.ToString();

                var subType = GameData.UpgradeAvatarSubTypeData.GetValueOrDefault(avatarId)?.SubType
                              ?? UpgradeAvatarSubRelicTypeEnum.Base;
                var subProps = GameData.UpgradeAvatarSubRelicData.GetValueOrDefault(subType, [])
                    .GetValueOrDefault(RarityEnum.CombatPowerRelicRarity5, [])
                    .GetValueOrDefault(15u, [])
                    .Values
                    .SelectMany(x => x.SubAffixes.Select(s => s.AffixProperty.ToString()))
                    .Distinct()
                    .Take(4)
                    .ToList();

                recommendations.Add(new ConsoleAvatarBuildHint((int)avatarId, set4, set2, slotProps, subProps));
            }

            return new ConsoleGameData(true, pieces, mainGroups, subGroups, recommendations);
        }

        // Standard HSR 5-star affix tables when Resource.bin is absent (e.g. isolated test mode).
        var fallbackMains = new Dictionary<string, List<ConsoleAffixMeta>>
        {
            ["51"] = [new(1, nameof(AvatarPropertyTypeEnum.HPDelta), 0)],
            ["52"] = [new(1, nameof(AvatarPropertyTypeEnum.AttackDelta), 0)],
            ["53"] =
            [
                new(1, nameof(AvatarPropertyTypeEnum.HPAddedRatio), 0),
                new(2, nameof(AvatarPropertyTypeEnum.AttackAddedRatio), 0),
                new(3, nameof(AvatarPropertyTypeEnum.DefenceAddedRatio), 0),
                new(4, nameof(AvatarPropertyTypeEnum.CriticalChanceBase), 0),
                new(5, nameof(AvatarPropertyTypeEnum.CriticalDamageBase), 0),
                new(6, nameof(AvatarPropertyTypeEnum.HealRatioBase), 0),
                new(7, nameof(AvatarPropertyTypeEnum.StatusProbabilityBase), 0)
            ],
            ["54"] =
            [
                new(1, nameof(AvatarPropertyTypeEnum.HPAddedRatio), 0),
                new(2, nameof(AvatarPropertyTypeEnum.AttackAddedRatio), 0),
                new(3, nameof(AvatarPropertyTypeEnum.DefenceAddedRatio), 0),
                new(4, nameof(AvatarPropertyTypeEnum.SpeedDelta), 0)
            ],
            ["55"] =
            [
                new(1, nameof(AvatarPropertyTypeEnum.HPAddedRatio), 0),
                new(2, nameof(AvatarPropertyTypeEnum.AttackAddedRatio), 0),
                new(3, nameof(AvatarPropertyTypeEnum.DefenceAddedRatio), 0),
                new(4, nameof(AvatarPropertyTypeEnum.PhysicalAddedRatio), 0),
                new(5, nameof(AvatarPropertyTypeEnum.FireAddedRatio), 0),
                new(6, nameof(AvatarPropertyTypeEnum.IceAddedRatio), 0),
                new(7, nameof(AvatarPropertyTypeEnum.ThunderAddedRatio), 0),
                new(8, nameof(AvatarPropertyTypeEnum.WindAddedRatio), 0),
                new(9, nameof(AvatarPropertyTypeEnum.QuantumAddedRatio), 0),
                new(10, nameof(AvatarPropertyTypeEnum.ImaginaryAddedRatio), 0)
            ],
            ["56"] =
            [
                new(1, nameof(AvatarPropertyTypeEnum.BreakDamageAddedRatioBase), 0),
                new(2, nameof(AvatarPropertyTypeEnum.SPRatioBase), 0),
                new(3, nameof(AvatarPropertyTypeEnum.HPAddedRatio), 0),
                new(4, nameof(AvatarPropertyTypeEnum.AttackAddedRatio), 0),
                new(5, nameof(AvatarPropertyTypeEnum.DefenceAddedRatio), 0)
            ]
        };

        var fallbackSubs = new Dictionary<string, List<ConsoleAffixMeta>>
        {
            ["5"] =
            [
                new(1, nameof(AvatarPropertyTypeEnum.HPDelta), 2),
                new(2, nameof(AvatarPropertyTypeEnum.AttackDelta), 2),
                new(3, nameof(AvatarPropertyTypeEnum.DefenceDelta), 2),
                new(4, nameof(AvatarPropertyTypeEnum.HPAddedRatio), 2),
                new(5, nameof(AvatarPropertyTypeEnum.AttackAddedRatio), 2),
                new(6, nameof(AvatarPropertyTypeEnum.DefenceAddedRatio), 2),
                new(7, nameof(AvatarPropertyTypeEnum.SpeedDelta), 2),
                new(8, nameof(AvatarPropertyTypeEnum.CriticalChanceBase), 2),
                new(9, nameof(AvatarPropertyTypeEnum.CriticalDamageBase), 2),
                new(10, nameof(AvatarPropertyTypeEnum.StatusProbabilityBase), 2),
                new(11, nameof(AvatarPropertyTypeEnum.StatusResistanceBase), 2),
                new(12, nameof(AvatarPropertyTypeEnum.BreakDamageAddedRatioBase), 2)
            ]
        };

        return new ConsoleGameData(false, [], fallbackMains, fallbackSubs, []);
    }

    private static async Task<IResult> SelfUnstuck(HttpContext ctx)
    {
        ctx.Response.Headers.CacheControl = "no-store";
        if (RejectCrossOriginBrowser(ctx, out var originErr)) return originErr;
        var body = await ReadBodyAsync(ctx.Request);
        if (!TryAuthenticate(ctx, body, out var account, out _, out var authErr)) return authErr;

        var db = DatabaseHelper.Instance;
        if (db == null) return ConsoleJson(1, "Database is not initialized.", null, 500);

        var connection = Listener.GetActiveConnection(account.Uid);
        if (connection != null)
        {
            ConnectionDisconnectHelper.KickByGm(connection);
            await Task.Delay(80);
        }

        var playerData = db.GetInstance<PlayerData>(account.Uid);
        if (playerData == null)
            return ConsoleJson(1, "No character save data found yet. Enter the game once first.", null, 400);

        playerData.Pos = new Position(99, 62, -4800);
        playerData.Rot = new Position();
        playerData.PlaneId = 20001;
        playerData.FloorId = 20001001;
        playerData.EntryId = 2000101;
        DatabaseHelper.MarkDirty(account.Uid);
        DatabaseHelper.SaveDatabaseType(playerData);

        var raidData = db.GetInstance<RaidData>(account.Uid);
        if (raidData is { CurRaidId: not 0 })
        {
            raidData.CurRaidId = 0;
            raidData.CurRaidWorldLevel = 0;
            DatabaseHelper.MarkDirty(account.Uid);
            DatabaseHelper.SaveDatabaseType(raidData);
        }

        return ConsoleJson(0, "OK", "Character moved to Herta Space Station (Master Control Zone). You may sign in to the game now.");
    }

    private static async Task<IResult> UpgradeOwnedAvatar(HttpContext ctx)
    {
        ctx.Response.Headers.CacheControl = "no-store";
        if (RejectCrossOriginBrowser(ctx, out var originErr)) return originErr;
        var body = await ReadBodyAsync(ctx.Request);
        if (!TryAuthenticate(ctx, body, out var account, out _, out var authErr)) return authErr;

        if (!account.HasPermission(CommandPermissions.Avatar))
            return ConsoleJson(1, "Your role does not grant avatar management permission.", null, 403);

        if (!int.TryParse(Text(body, "avatar_id"), out var avatarId) || avatarId <= 0)
            return ConsoleJson(1, "Invalid avatar ID.", null, 400);

        var mode = Text(body, "mode").Trim().ToLowerInvariant();
        if (mode is not ("level" or "rank" or "talent" or "max"))
            mode = "max";

        var connection = Listener.GetActiveConnection(account.Uid);
        if (connection?.Player != null)
        {
            var session = MuipManager.CreateLocalSession("console", isAdmin: false, account);
            var outputs = new List<string>();
            if (mode is "level" or "max")
            {
                var r = await MuipManager.RunCommandAsync(session, $"/avatar level {avatarId} 80", account.Uid);
                if (r.Code != 0) return ConsoleJson(1, r.Message, null, 400);
                if (!string.IsNullOrWhiteSpace(r.Output)) outputs.Add(r.Output.Trim());
            }

            if (mode is "rank" or "max")
            {
                var r = await MuipManager.RunCommandAsync(session, $"/avatar rank {avatarId} 6", account.Uid);
                if (r.Code != 0) return ConsoleJson(1, r.Message, null, 400);
                if (!string.IsNullOrWhiteSpace(r.Output)) outputs.Add(r.Output.Trim());
            }

            if (mode is "talent" or "max")
            {
                var r = await MuipManager.RunCommandAsync(session, $"/avatar talent {avatarId} 10", account.Uid);
                if (r.Code != 0) return ConsoleJson(1, r.Message, null, 400);
                if (!string.IsNullOrWhiteSpace(r.Output)) outputs.Add(r.Output.Trim());
            }

            return ConsoleJson(0, "OK", string.Join(" | ", outputs));
        }

        // Offline upgrade path on already-owned characters.
        var db = DatabaseHelper.Instance;
        var avatarData = db?.GetInstance<AvatarData>(account.Uid);
        var owned = avatarData?.FindByAnyId(avatarId);
        if (avatarData == null || owned == null)
            return ConsoleJson(1, "Character not owned yet. Log in to unlock new characters, or upgrade an owned one.", null, 400);

        var pathInfo = owned.GetPathInfo(avatarId) ?? owned.GetCurPathInfo();
        if (mode is "level" or "max")
        {
            owned.Level = 80;
            owned.Promotion = GameData.PlayerLevelConfigData.Count > 0 ? GameData.GetMinPromotionForLevel(80) : 6;
        }

        if (mode is "rank" or "max")
        {
            pathInfo.Rank = 6;
        }

        if ((mode is "talent" or "max") && GameData.AvatarConfigData.TryGetValue(pathInfo.PathId, out var excel))
        {
            foreach (var talent in excel.SkillTree.GetValueOrDefault(pathInfo.EnhanceId, []))
                pathInfo.GetSkillTree()[talent.PointID] = Math.Min(10, talent.MaxLevel);
        }

        DatabaseHelper.MarkDirty(account.Uid);
        DatabaseHelper.SaveDatabaseType(avatarData);
        return ConsoleJson(0, "OK", $"Updated owned character {avatarId} ({mode}) while offline.");
    }

    private static async Task<IResult> CraftRelic(HttpContext ctx)
    {
        ctx.Response.Headers.CacheControl = "no-store";
        if (RejectCrossOriginBrowser(ctx, out var originErr)) return originErr;
        var body = await ReadBodyAsync(ctx.Request);
        if (!TryAuthenticate(ctx, body, out var account, out _, out var authErr)) return authErr;

        if (!account.HasPermission(CommandPermissions.Relic))
            return ConsoleJson(1, "Your role does not grant relic permission.", null, 403);

        if (!int.TryParse(Text(body, "relic_id"), out var relicId) || relicId <= 0)
            return ConsoleJson(1, "Select a valid relic piece.", null, 400);

        var level = int.TryParse(Text(body, "level"), out var parsedLv) ? Math.Clamp(parsedLv, 0, 15) : 15;
        var count = int.TryParse(Text(body, "count"), out var parsedCnt) ? Math.Clamp(parsedCnt, 1, 20) : 1;
        var mainAffix = int.TryParse(Text(body, "main_affix"), out var parsedMain) ? Math.Max(0, parsedMain) : 0;

        var subsRaw = Text(body, "subs");
        var subPairs = new List<(int Id, int Count)>();
        if (!string.IsNullOrWhiteSpace(subsRaw))
        {
            foreach (var token in subsRaw.Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var parts = token.Split(':');
                if (parts.Length != 2 || !int.TryParse(parts[0], out var subId) ||
                    !int.TryParse(parts[1], out var subCnt) || subId <= 0 || subCnt is < 1 or > 6)
                    return ConsoleJson(1, $"Invalid sub-stat token: {token}", null, 400);
                if (subPairs.Any(p => p.Id == subId))
                    return ConsoleJson(1, "Duplicate sub-stats are not allowed on one relic.", null, 400);
                subPairs.Add((subId, subCnt));
            }
        }

        if (subPairs.Count > 4)
            return ConsoleJson(1, "A relic may have at most 4 sub-stats.", null, 400);

        var cmdArgs = new List<string> { relicId.ToString() };
        if (mainAffix > 0) cmdArgs.Add(mainAffix.ToString());
        cmdArgs.AddRange(subPairs.Select(s => $"{s.Id}:{s.Count}"));
        cmdArgs.Add($"l{level}");
        if (count > 1) cmdArgs.Add($"x{count}");

        var connection = Listener.GetActiveConnection(account.Uid);
        if (connection?.Player != null)
        {
            var command = "/relic " + string.Join(" ", cmdArgs);
            var session = MuipManager.CreateLocalSession("console", isAdmin: false, account);
            var res = await MuipManager.RunCommandAsync(session, command, account.Uid);
            if (res.Code != 0) return ConsoleJson(1, res.Message, null, 400);
            return ConsoleJson(0, "OK", res.Output.TrimEnd());
        }

        // Offline crafting when server resource tables are available.
        if (!AccountRiskHelper.TryAuthorizeAndRecordCommand(account.Uid, "relic", cmdArgs, out var riskMsg))
            return ConsoleJson(1, riskMsg, null, 403);

        if (!GameData.RelicConfigData.TryGetValue(relicId, out var relicConf) ||
            !GameData.RelicMainAffixData.TryGetValue(relicConf.MainAffixGroup, out var mainGroup) ||
            !GameData.RelicSubAffixData.TryGetValue(relicConf.SubAffixGroup, out var subGroup))
        {
            return ConsoleJson(1, "You are offline and server relic tables are not loaded. Log in to the game first.", null, 400);
        }

        if (mainAffix > 0 && !mainGroup.ContainsKey(mainAffix))
            return ConsoleJson(1, "Selected main stat does not match this relic slot.", null, 400);
        if (subPairs.Any(s => !subGroup.ContainsKey(s.Id)))
            return ConsoleJson(1, "Selected sub-stat is invalid for this relic.", null, 400);

        var db = DatabaseHelper.Instance;
        if (db == null) return ConsoleJson(1, "Database is not initialized.", null, 500);
        var inventory = db.GetInstanceOrCreateNew<InventoryData>(account.Uid);
        if (inventory.RelicItems.Count + count > GameConstants.INVENTORY_MAX_RELIC)
            return ConsoleJson(1, "Relic inventory is full.", null, 400);

        for (var i = 0; i < count; i++)
        {
            var item = new ItemData
            {
                UniqueId = ++inventory.NextUniqueId,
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
            inventory.RelicItems.Add(item);
        }

        DatabaseHelper.MarkDirty(account.Uid);
        DatabaseHelper.SaveDatabaseType(inventory);
        return ConsoleJson(0, "OK", $"Crafted {count}x relic #{relicId} (+{level}) into your inventory.");
    }

    private static async Task<IResult> CleanInventory(HttpContext ctx)
    {
        ctx.Response.Headers.CacheControl = "no-store";
        if (RejectCrossOriginBrowser(ctx, out var originErr)) return originErr;
        var body = await ReadBodyAsync(ctx.Request);
        if (!TryAuthenticate(ctx, body, out var account, out _, out var authErr)) return authErr;

        if (!account.HasPermission(CommandPermissions.Relic) &&
            !account.HasPermission(CommandPermissions.Give) &&
            !account.HasPermission(CommandPermissions.Clear) &&
            !account.HasPermission(CommandPermissions.Remove))
            return ConsoleJson(1, "Your role does not grant inventory cleanup permission.", null, 403);

        var kind = Text(body, "kind").Trim().ToLowerInvariant();
        if (kind is not ("relic" or "equipment"))
            return ConsoleJson(1, "Kind must be relic or equipment.", null, 400);

        var discardedOnly = string.Equals(Text(body, "discarded_only"), "true", StringComparison.OrdinalIgnoreCase);
        var maxLevel = int.TryParse(Text(body, "max_level"), out var parsedMax) ? Math.Clamp(parsedMax, 0, 80) : 80;

        var connection = Listener.GetActiveConnection(account.Uid);
        if (connection?.Player?.InventoryManager is { } invManager)
        {
            var sourceList = kind == "relic" ? invManager.Data.RelicItems : invManager.Data.EquipmentItems;
            var targets = sourceList
                .Where(item => item.EquipAvatar == 0 && !item.Locked && item.Level <= maxLevel &&
                               (!discardedOnly || item.Discarded))
                .Select(item => (item.ItemId, item.Count, item.UniqueId))
                .ToList();

            if (targets.Count > 0)
                await invManager.RemoveItems(targets);

            return ConsoleJson(0, "OK", $"Removed {targets.Count} unlocked unequipped {kind}(s).");
        }

        var db = DatabaseHelper.Instance;
        var offlineInv = db?.GetInstance<InventoryData>(account.Uid);
        if (offlineInv == null)
            return ConsoleJson(0, "OK", "Removed 0 items.");

        var list = kind == "relic" ? offlineInv.RelicItems : offlineInv.EquipmentItems;
        var removed = list.RemoveAll(item =>
            item.EquipAvatar == 0 && !item.Locked && item.Level <= maxLevel &&
            (!discardedOnly || item.Discarded));

        if (removed > 0)
        {
            DatabaseHelper.MarkDirty(account.Uid);
            DatabaseHelper.SaveDatabaseType(offlineInv);
        }

        return ConsoleJson(0, "OK", $"Removed {removed} unlocked unequipped {kind}(s).");
    }

    private static async Task<IResult> UpdatePlayerProfile(HttpContext ctx)
    {
        ctx.Response.Headers.CacheControl = "no-store";
        if (RejectCrossOriginBrowser(ctx, out var originErr)) return originErr;
        var body = await ReadBodyAsync(ctx.Request);
        if (!TryAuthenticate(ctx, body, out var account, out _, out var authErr)) return authErr;

        var db = DatabaseHelper.Instance;
        if (db == null) return ConsoleJson(1, "Database is not initialized.", null, 500);

        var livePlayer = Listener.GetActiveConnection(account.Uid)?.Player;
        var data = livePlayer?.Data ?? db.GetInstance<PlayerData>(account.Uid);
        if (data == null)
            return ConsoleJson(1, "Enter the game once before editing your profile.", null, 400);

        var nickname = Text(body, "nickname").Trim();
        var signature = body is System.Text.Json.Nodes.JsonObject obj && obj.TryGetPropertyValue("signature", out var sigNode)
            ? (sigNode?.ToString() ?? "").Trim()
            : (data.Signature ?? "");

        if (nickname.Length is < 1 or > 24 || nickname.Any(char.IsControl))
            return ConsoleJson(1, "Nickname must be 1–24 characters without control characters.", null, 400);
        if (signature.Length > 60 || signature.Any(char.IsControl))
            return ConsoleJson(1, "Signature must be at most 60 characters without control characters.", null, 400);

        data.Name = nickname;
        data.Signature = signature;
        DatabaseHelper.MarkDirty(account.Uid);
        DatabaseHelper.SaveDatabaseType(data);

        if (livePlayer != null)
            await livePlayer.SendPacket(new PacketPlayerSyncScNotify(livePlayer.ToProto()));

        return ConsoleJson(0, "OK", "Profile updated.");
    }

    private static async Task<IResult> ChangePlayerPassword(HttpContext ctx)
    {
        ctx.Response.Headers.CacheControl = "no-store";
        if (RejectCrossOriginBrowser(ctx, out var originErr)) return originErr;
        var body = await ReadBodyAsync(ctx.Request);
        if (!TryAuthenticate(ctx, body, out var account, out _, out var authErr)) return authErr;

        var currentPassword = Text(body, "current_password");
        var newPassword = Text(body, "new_password");
        if (currentPassword.Length is 0 or > 1024 || newPassword.Length is 0 or > 1024)
            return ConsoleJson(1, "Enter both your current password and a new password.", null, 400);

        if (!WebCredentialVerifier.TryVerify(ctx, account, currentPassword, "player_password_change", out var failure))
            return failure.Response ?? ConsoleJson(1, failure.Message, null, failure.StatusCode);

        try
        {
            AccountHelper.ValidatePassword(newPassword);
        }
        catch (Exception ex)
        {
            return ConsoleJson(1, ex.Message, null, 400);
        }

        AccountHelper.SetPassword(account, newPassword);
        account.ClearPasswordResetToken(false);
        account.ClearLoginTokens();
        AccountRiskHelper.RecordPasswordChange(account);
        PlayerConsoleSessionManager.RevokeForUid(account.Uid);

        var freshSession = PlayerConsoleSessionManager.Create(account);
        var browser = PlayerBrowserSession.Requested(ctx.Request);
        if (browser && PlayerBrowserSession.Allowed(ctx.Request))
        {
            PlayerBrowserSession.Set(ctx, freshSession.Token, freshSession.ExpiresAt);
            return Results.Json(new ConsoleEnvelope<ConsolePasswordChangeData>(0, "OK",
                new ConsolePasswordChangeData(null, freshSession.ExpiresAt.ToUnixTimeSeconds())));
        }

        return Results.Json(new ConsoleEnvelope<ConsolePasswordChangeData>(0, "OK",
            new ConsolePasswordChangeData(freshSession.Token, freshSession.ExpiresAt.ToUnixTimeSeconds())));
    }

    private static async Task<IResult> RevokeOtherSessions(HttpContext ctx)
    {
        ctx.Response.Headers.CacheControl = "no-store";
        if (RejectCrossOriginBrowser(ctx, out var originErr)) return originErr;
        var body = await ReadBodyAsync(ctx.Request);
        if (!TryAuthenticate(ctx, body, out var account, out _, out var authErr)) return authErr;

        var currentToken = ResolveToken(ctx, body);
        var revokedConsole = PlayerConsoleSessionManager.RevokeOthersForUid(account.Uid, currentToken);
        account.ClearLoginTokens();

        var kickGame = string.Equals(Text(body, "kick_game"), "true", StringComparison.OrdinalIgnoreCase);
        if (kickGame && Listener.GetActiveConnection(account.Uid) is { } activeConn)
            ConnectionDisconnectHelper.KickByGm(activeConn);

        return ConsoleJson(0, "OK", $"Cleared game tokens and signed out {revokedConsole} other console session(s).");
    }

    private static string MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return "";
        var trimmed = email.Trim();
        if (trimmed.EndsWith(".invalid", StringComparison.OrdinalIgnoreCase) ||
            trimmed.EndsWith(".local", StringComparison.OrdinalIgnoreCase))
            return "";
        var at = trimmed.IndexOf('@');
        if (at <= 1) return trimmed;
        var local = trimmed[..at];
        var shown = local.Length <= 2 ? local[..1] : local[..2];
        return $"{shown}***{trimmed[at..]}";
    }

    private static string MaskDevice(string raw)
    {
        var trimmed = (raw ?? "").Trim();
        if (trimmed.Length <= 12) return trimmed;
        return $"{trimmed[..6]}…{trimmed[^4..]}";
    }
}
