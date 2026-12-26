using System.Text.RegularExpressions;
using March7thHoney.Data;
using March7thHoney.Database.Account;
using March7thHoney.Enums.Item;
using March7thHoney.GameServer.Server;
using March7thHoney.WebServer.Http;
using March7thHoney.WebServer.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static March7thHoney.WebServer.Http.WebResults;

namespace March7thHoney.WebServer.Controllers;

public static partial class AdminRoutes
{
    private static readonly Regex PlaceholderTokenRegex = new(@"^(<[^>]+>|\[[^\]]+\])$", RegexOptions.Compiled);

    private static readonly (string Id, string Title)[] HandbookSectionOrder =
    [
        ("Avatar", "角色"),
        ("LightCone", "光锥"),
        ("Relic", "遗器"),
        ("Item", "物品与材料"),
        ("MainMission", "主线任务"),
        ("SubMission", "子任务"),
        ("StageId", "战斗关卡"),
        ("SceneEntrance", "地图入口"),
        ("RogueBuff", "模拟宇宙祝福"),
        ("RogueMiracle", "模拟宇宙奇物"),
        ("CurrencyWarRole", "货币战争角色"),
        ("CurrencyWarTrait", "货币战争羁绊"),
        ("CurrencyWarEquipment", "货币战争装备"),
        ("CurrencyWarConsumable", "货币战争消耗品"),
        ("CurrencyWarOrb", "货币战争宝珠"),
        ("CurrencyWarPortal", "货币战争传送门"),
        ("CurrencyWarAugment", "货币战争强化"),
        ("CurrencyWarPetPal", "货币战争伙伴")
    ];

    private static readonly string[] CanonicalHandbookFileSections =
    [
        "Command", "Avatar", "Item", "StageId", "MainMission", "SubMission", "RogueBuff",
        "RogueMiracle", "CurrencyWarRole", "CurrencyWarTrait", "CurrencyWarEquipment",
        "CurrencyWarConsumable", "CurrencyWarOrb", "CurrencyWarPortal", "CurrencyWarAugment",
        "CurrencyWarPetPal", "CurrencyWarDivision", "CurrencyWarRoute", "RogueDiceSurface", "RogueDialogue"
    ];

    private static void MapCommandRoutes(IEndpointRouteBuilder api)
    {
        api.MapPost("/commands", ExecuteCommand);
        api.MapPost("/commands/batch", ExecuteBatchCommands);
        api.MapGet("/commands/catalog", GetCommandCatalog);
        api.MapGet("/handbook/catalog", GetAdminHandbookCatalog);
        api.MapGet("/gamedata", () => Success(ConsoleRoutes.GetCachedConsoleGameData()));
    }

    private static async Task<IResult> ExecuteCommand(AdminExecuteCommandRequest? request)
    {
        request ??= new AdminExecuteCommandRequest();
        var command = (request.command ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(command))
            return Error("Command cannot be empty");
        if (command.Length > WebConstants.MaxCommandLength)
            return Error("Command is too long");

        var targetUid = request.target_uid.GetValueOrDefault();
        try
        {
            // An administrator session with no implicit player: the target is only what the request names.
            var result = await MuipManager.RunCommandAsync(
                MuipManager.CreateLocalSession("admin-page", isAdmin: true), command, targetUid);
            if (result.Code != 0)
                return Error(result.Message);

            return Success(new ExecCommandData(result.Output.TrimEnd(), targetUid));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    private static async Task<IResult> ExecuteBatchCommands(AdminBatchCommandRequest? request)
    {
        request ??= new AdminBatchCommandRequest();
        var lines = (request.commands ?? [])
            .SelectMany(line => (line ?? "").Split(['\n', ';', '；'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(line => line.Length > 0)
            .ToList();

        if (lines.Count is < 1 or > 12)
            return Error("Provide between 1 and 12 commands");
        if (lines.Any(line => line.Length > WebConstants.MaxCommandLength || line.Any(char.IsControl)))
            return Error("Invalid command line");

        List<int> targets;
        if (request.all_online == true)
        {
            targets = Listener.GetConnections()
                .Where(c => c.Player != null)
                .Select(c => c.Player!.Uid)
                .Distinct()
                .Order()
                .ToList();
            if (targets.Count == 0)
                return Error("No players are currently online");
        }
        else
        {
            targets = (request.target_uids ?? []).Where(u => u > 0).Distinct().Take(200).ToList();
            if (targets.Count == 0)
                targets = [0];
        }

        var results = new List<BatchCommandItemResult>();
        foreach (var uid in targets)
        {
            var conn = uid > 0 ? Listener.GetActiveConnection(uid) : null;
            if (uid > 0 && conn?.Player == null)
            {
                results.Add(new BatchCommandItemResult(uid, "", false, $"UID {uid} 当前不在线"));
                continue;
            }

            var nickname = conn?.Player?.Data?.Name ?? (uid == 0 ? "Console" : "");
            var outputs = new List<string>();
            var ok = true;

            foreach (var rawCmd in lines)
            {
                var cmd = rawCmd.StartsWith('/') || rawCmd.StartsWith('@') ? rawCmd : "/" + rawCmd;
                var exec = await MuipManager.RunCommandAsync(
                    MuipManager.CreateLocalSession("admin-batch", isAdmin: true), cmd, uid);
                if (exec.Code != 0)
                {
                    ok = false;
                    outputs.Add($"[{cmd}] {exec.Message}");
                    break;
                }

                var text = exec.Output.TrimEnd();
                outputs.Add(lines.Count > 1 ? $"> {cmd}\n{text}" : text);
            }

            results.Add(new BatchCommandItemResult(uid, nickname, ok, string.Join("\n", outputs)));
        }

        var succeeded = results.Count(r => r.ok);
        AccountRiskHelper.RecordAdminAudit(
            targets.Count == 1 ? targets[0] : 0,
            request.all_online == true ? "all_online" : $"batch({targets.Count})",
            0,
            "gm_batch_command",
            $"执行 GM 指令宏（{lines.Count} 条 · 成功 {succeeded}/{results.Count}）：{string.Join("; ", lines.Take(3))}");

        return Success(new BatchCommandExecData(results.Count, succeeded, results.Count - succeeded, results));
    }

    private static IResult GetCommandCatalog()
    {
        var entries = MuipManager.CommandCatalogProvider?.Invoke() ?? [];
        var commands = entries
            .Select(entry => new CommandCatalogItem(
                entry.Name,
                entry.Description,
                entry.Usage,
                entry.Permission,
                entry.Aliases.ToList(),
                entry.Subcommands.ToList(),
                ClassifyCommandCategory(entry.Name),
                ParseCommandSignatures(entry.Name, entry.Usage)))
            .OrderBy(entry => entry.name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return Success(new CommandCatalogData(commands, commands.Count));
    }

    private static string ClassifyCommandCategory(string name) => name.ToLowerInvariant() switch
    {
        "give" or "giveall" or "relic" or "build" or "remove" or "clear" or "json" => "物品与遗器配装",
        "avatar" or "hero" or "lineup" or "setlevel" => "角色与队伍养成",
        "mission" or "scene" or "unstuck" or "unlockall" or "daily" => "任务剧情与大世界",
        "spawn" or "raid" or "calyx" or "peak" or "du" or "grid" or "debug" or "windy" => "战斗与玩法调试",
        _ => "账号与全服运维"
    };

    private static List<CommandSignatureDto> ParseCommandSignatures(string cmdName, string usage)
    {
        var result = new List<CommandSignatureDto>();
        if (string.IsNullOrWhiteSpace(usage)) return result;

        foreach (var rawLine in usage.Split('\n'))
        {
            var trimmed = rawLine.Trim();
            var slashIdx = trimmed.IndexOf('/' + cmdName, StringComparison.OrdinalIgnoreCase);
            if (slashIdx < 0) continue;

            var sigText = trimmed[slashIdx..].Trim();
            var tokens = TokenizeSignature(sigText);
            if (tokens.Count == 0) continue;

            var prefixParts = new List<string>();
            var slots = new List<CommandParamSlotDto>();
            var inParams = false;

            for (var i = 0; i < tokens.Count; i++)
            {
                var tok = tokens[i];
                if (!inParams && !PlaceholderTokenRegex.IsMatch(tok) && !tok.StartsWith("--", StringComparison.Ordinal))
                {
                    prefixParts.Add(tok);
                    continue;
                }

                inParams = true;
                if (PlaceholderTokenRegex.IsMatch(tok))
                {
                    var optional = tok.StartsWith('[');
                    var inner = tok[1..^1].Trim();
                    var rest = inner.EndsWith("...", StringComparison.Ordinal);
                    if (rest) inner = inner[..^3].Trim();
                    var choices = ExtractChoices(inner);
                    var hbSection = InferHandbookSection(cmdName, prefixParts, inner);
                    slots.Add(new CommandParamSlotDto(inner, optional, rest, hbSection, choices));
                }
            }

            var prefix = string.Join(" ", prefixParts);
            if (prefix.Length > 0 && result.All(r => r.raw_usage != sigText))
                result.Add(new CommandSignatureDto(prefix, sigText, slots));
        }

        if (result.Count == 0)
            result.Add(new CommandSignatureDto("/" + cmdName, "/" + cmdName, []));

        return result;
    }

    private static List<string> TokenizeSignature(string text)
    {
        var list = new List<string>();
        var i = 0;
        while (i < text.Length)
        {
            while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
            if (i >= text.Length) break;
            if (text[i] is '<' or '[')
            {
                var close = text[i] == '<' ? '>' : ']';
                var end = text.IndexOf(close, i + 1);
                if (end > i)
                {
                    list.Add(text[i..(end + 1)]);
                    i = end + 1;
                    continue;
                }
            }

            var start = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i])) i++;
            list.Add(text[start..i]);
        }
        return list;
    }

    private static List<string> ExtractChoices(string inner)
    {
        if (!inner.Contains('|')) return [];
        var parts = inner.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.All(p => p.Length <= 20 && p.All(c => char.IsLetterOrDigit(c) || c is '-' or '_'))
            ? parts.ToList()
            : [];
    }

    private static string InferHandbookSection(string cmdName, List<string> prefixParts, string paramLabel)
    {
        var cmd = cmdName.ToLowerInvariant();
        var sub = prefixParts.Count > 1 ? prefixParts[1].ToLowerInvariant() : "";
        var p = paramLabel.ToLowerInvariant();

        if (cmd == "grid")
        {
            return sub switch
            {
                "role" => "CurrencyWarRole",
                "equip" => "CurrencyWarEquipment",
                "orb" => "CurrencyWarOrb",
                "consumable" => "CurrencyWarConsumable",
                "augment" or "hex" => "CurrencyWarAugment",
                "portal" => "CurrencyWarPortal",
                "trait" => "CurrencyWarTrait",
                _ => ""
            };
        }

        if (cmd == "relic" && (p.Contains("遗器") || p.Contains("relic") || p.Contains("id"))) return "Relic";
        if (cmd == "give" && (p.Contains("物品") || p.Contains("item") || p.Contains("id"))) return "Item";
        if (cmd == "avatar" || p.Contains("角色id") || p.Contains("avatarid") || p.Contains("avatar_id")) return "Avatar";
        if (cmd == "mission")
        {
            if (sub is "finish") return "SubMission";
            if (p.Contains("mission") || p.Contains("任务")) return "MainMission";
        }
        if (cmd == "scene" && sub == "change") return "SceneEntrance";
        if (p.Contains("stage") || p.Contains("关卡")) return "StageId";
        if (p.Contains("光锥") || p.Contains("lightcone") || p.Contains("equipment")) return "LightCone";
        if (p.Contains("物品") || p.Contains("道具") || p.Contains("item")) return "Item";
        return "";
    }

    private static IResult GetAdminHandbookCatalog(string? section, string? q, string? lang, int? limit)
    {
        var parsedFile = ParseHandbookFileSections(lang, out var resolvedLang);
        var targetSection = string.IsNullOrWhiteSpace(section) ? "Item" : section.Trim();
        var cap = Math.Clamp(limit ?? 120, 1, 500);
        var query = (q ?? "").Trim();

        var sectionEntries = BuildHandbookSectionEntries(targetSection, parsedFile);
        var metas = HandbookSectionOrder
            .Select(s => new AdminHandbookSectionMeta(s.Id, s.Title, CountHandbookSection(s.Id, parsedFile)))
            .ToList();

        IEnumerable<AdminHandbookEntryDto> filtered = sectionEntries;
        if (query.Length > 0)
        {
            filtered = sectionEntries
                .Where(e => e.id.ToString().Contains(query, StringComparison.Ordinal) ||
                            e.name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                            e.detail.Contains(query, StringComparison.OrdinalIgnoreCase))
                .OrderBy(e => e.id.ToString() == query ? 0 :
                    string.Equals(e.name, query, StringComparison.OrdinalIgnoreCase) ? 1 :
                    e.id.ToString().StartsWith(query, StringComparison.Ordinal) ||
                    e.name.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 2 : 3)
                .ThenBy(e => e.id);
        }

        var list = filtered.ToList();
        return Success(new AdminHandbookCatalogData(
            targetSection,
            string.IsNullOrEmpty(resolvedLang) ? "RAM" : resolvedLang,
            list.Count,
            metas,
            list.Take(cap).ToList()));
    }

    private static Dictionary<string, Dictionary<int, string>> ParseHandbookFileSections(string? requestedLang,
        out string resolvedLang)
    {
        var map = new Dictionary<string, Dictionary<int, string>>(StringComparer.OrdinalIgnoreCase);
        var raw = HandbookRoutes.TryReadRawHandbook(requestedLang, out resolvedLang);
        if (string.IsNullOrEmpty(raw)) return map;

        string? current = null;
        var headingIdx = -1;
        foreach (var line in raw.Split('\n'))
        {
            var trimmed = line.TrimEnd('\r');
            if (trimmed.StartsWith('#'))
            {
                var heading = trimmed[1..].Trim();
                if (heading.Length == 0) continue;
                headingIdx++;
                if (headingIdx == 0 && Regex.IsMatch(heading, @"\d{4}"))
                {
                    headingIdx--;
                    continue;
                }
                current = headingIdx < CanonicalHandbookFileSections.Length
                    ? CanonicalHandbookFileSections[headingIdx]
                    : heading;
                if (!map.ContainsKey(current))
                    map[current] = [];
                continue;
            }

            if (current == null) continue;
            var colon = trimmed.IndexOf(':');
            if (colon <= 0) continue;
            if (!int.TryParse(trimmed[..colon].Trim(), out var id)) continue;
            var text = trimmed[(colon + 1)..].Trim();
            map[current].TryAdd(id, text);
        }

        return map;
    }

    private static int CountHandbookSection(string section, Dictionary<string, Dictionary<int, string>> fileMap) =>
        section switch
        {
            "Avatar" => Math.Max(GameData.AvatarConfigData.Count, fileMap.GetValueOrDefault("Avatar")?.Count ?? 0),
            "LightCone" => GameData.EquipmentConfigData.Count > 0
                ? GameData.EquipmentConfigData.Count
                : (fileMap.GetValueOrDefault("Item")?.Keys.Count(id => id is >= 20000 and <= 29999) ?? 0),
            "Relic" => GameData.RelicConfigData.Count > 0
                ? GameData.RelicConfigData.Count
                : (fileMap.GetValueOrDefault("Item")?.Keys.Count(id => id is >= 30000 and <= 69999) ?? 0),
            "Item" => Math.Max(GameData.ItemConfigData.Count, fileMap.GetValueOrDefault("Item")?.Count ?? 0),
            "MainMission" => Math.Max(GameData.MainMissionData.Count, fileMap.GetValueOrDefault("MainMission")?.Count ?? 0),
            "SubMission" => Math.Max(GameData.SubMissionData.Count, fileMap.GetValueOrDefault("SubMission")?.Count ?? 0),
            "StageId" => Math.Max(GameData.StageConfigData.Count, fileMap.GetValueOrDefault("StageId")?.Count ?? 0),
            "SceneEntrance" => GameData.MapEntranceData.Count,
            "RogueBuff" => Math.Max(GameData.RogueMazeBuffData.Count, fileMap.GetValueOrDefault("RogueBuff")?.Count ?? 0),
            "RogueMiracle" => Math.Max(GameData.RogueMiracleData.Count, fileMap.GetValueOrDefault("RogueMiracle")?.Count ?? 0),
            _ => fileMap.TryGetValue(section, out var d) ? d.Count : BuildHandbookSectionEntries(section, fileMap).Count
        };

    internal static string ResolveHandbookName(string section, int id,
        Dictionary<string, Dictionary<int, string>>? fileMap = null)
    {
        if (fileMap != null && fileMap.TryGetValue(section, out var secDict) && secDict.TryGetValue(id, out var hit) &&
            !string.IsNullOrWhiteSpace(hit) && !hit.StartsWith('['))
            return hit;

        return section switch
        {
            "Avatar" when GameData.AvatarConfigData.TryGetValue(id, out var av) && !string.IsNullOrWhiteSpace(av.Name) => av.Name,
            "Item" or "LightCone" or "Relic" when GameData.ItemConfigData.TryGetValue(id, out var it) && !string.IsNullOrWhiteSpace(it.Name) => it.Name,
            "RogueBuff" when GameData.RogueMazeBuffData.TryGetValue(id, out var bf) && !string.IsNullOrWhiteSpace(bf.Name) => bf.Name,
            "RogueMiracle" when GameData.RogueMiracleData.TryGetValue(id, out var mr) && !string.IsNullOrWhiteSpace(mr.Name) => mr.Name,
            _ => ""
        };
    }

    private static List<AdminHandbookEntryDto> BuildHandbookSectionEntries(string section,
        Dictionary<string, Dictionary<int, string>> fileMap)
    {
        var items = fileMap.GetValueOrDefault("Item");
        switch (section)
        {
            case "Avatar":
            {
                var ids = GameData.AvatarConfigData.Keys
                    .Union(fileMap.GetValueOrDefault("Avatar")?.Keys ?? Enumerable.Empty<int>())
                    .Order();
                return ids.Select(id =>
                {
                    GameData.AvatarConfigData.TryGetValue(id, out var av);
                    var name = ResolveHandbookName("Avatar", id, fileMap);
                    if (string.IsNullOrEmpty(name)) name = $"Avatar #{id}";
                    var detail = av != null ? $"{av.Rarity} · {av.DamageType} · {av.AvatarBaseType}" : "";
                    return new AdminHandbookEntryDto(id, name, detail);
                }).ToList();
            }
            case "LightCone":
            {
                var ids = GameData.EquipmentConfigData.Count > 0
                    ? GameData.EquipmentConfigData.Keys.Order()
                    : (items?.Keys.Where(id => id is >= 20000 and <= 29999).Order() ?? Enumerable.Empty<int>());
                return ids.Select(id =>
                {
                    GameData.EquipmentConfigData.TryGetValue(id, out var eq);
                    var name = ResolveHandbookName("Item", id, fileMap);
                    if (string.IsNullOrEmpty(name)) name = $"LightCone #{id}";
                    var detail = eq != null ? $"{eq.Rarity} · 最高叠影 {eq.MaxRank}" : "光锥";
                    return new AdminHandbookEntryDto(id, name, detail);
                }).ToList();
            }
            case "Relic":
            {
                var ids = GameData.RelicConfigData.Count > 0
                    ? GameData.RelicConfigData.Keys.Order()
                    : (items?.Keys.Where(id => id is >= 30000 and <= 69999).Order() ?? Enumerable.Empty<int>());
                return ids.Select(id =>
                {
                    GameData.RelicConfigData.TryGetValue(id, out var rl);
                    var name = ResolveHandbookName("Item", id, fileMap);
                    if (string.IsNullOrEmpty(name)) name = $"Relic #{id}";
                    var detail = rl != null ? $"Set {rl.SetID} · {rl.Type} · Max+{rl.MaxLevel}" : "遗器";
                    return new AdminHandbookEntryDto(id, name, detail);
                }).ToList();
            }
            case "Item":
            {
                var ids = GameData.ItemConfigData.Keys
                    .Union(items?.Keys ?? Enumerable.Empty<int>())
                    .Order();
                return ids.Select(id =>
                {
                    GameData.ItemConfigData.TryGetValue(id, out var it);
                    var name = ResolveHandbookName("Item", id, fileMap);
                    if (string.IsNullOrEmpty(name)) name = $"Item #{id}";
                    var detail = it != null ? $"{it.ItemMainType} / {it.ItemSubType}" : "";
                    return new AdminHandbookEntryDto(id, name, detail);
                }).ToList();
            }
            case "SceneEntrance":
            {
                return GameData.MapEntranceData.Values
                    .OrderBy(e => e.PlaneID)
                    .ThenBy(e => e.FloorID)
                    .ThenBy(e => e.ID)
                    .Select(e => new AdminHandbookEntryDto(
                        e.ID,
                        $"入口 {e.ID}",
                        $"Plane {e.PlaneID} · Floor {e.FloorID} · Anchor {e.StartAnchorID}"))
                    .ToList();
            }
            case "MainMission":
            {
                var dict = fileMap.GetValueOrDefault("MainMission");
                var ids = GameData.MainMissionData.Keys.Union(dict?.Keys ?? Enumerable.Empty<int>()).Order();
                return ids.Select(id =>
                {
                    var name = dict != null && dict.TryGetValue(id, out var text) ? text : $"主线任务 #{id}";
                    GameData.MainMissionData.TryGetValue(id, out var mm);
                    var detail = mm != null ? $"{mm.Type} · 子任务 {mm.SubMissionIds.Count}" : "";
                    return new AdminHandbookEntryDto(id, name, detail);
                }).ToList();
            }
            case "SubMission":
            {
                var dict = fileMap.GetValueOrDefault("SubMission");
                var ids = GameData.SubMissionData.Keys.Union(dict?.Keys ?? Enumerable.Empty<int>()).Order();
                return ids.Select(id =>
                {
                    var name = dict != null && dict.TryGetValue(id, out var text) ? text : $"子任务 #{id}";
                    return new AdminHandbookEntryDto(id, name, "");
                }).ToList();
            }
            case "StageId":
            {
                var dict = fileMap.GetValueOrDefault("StageId");
                var ids = GameData.StageConfigData.Keys.Union(dict?.Keys ?? Enumerable.Empty<int>()).Order();
                return ids.Select(id =>
                {
                    var name = dict != null && dict.TryGetValue(id, out var text) ? text : $"Stage #{id}";
                    GameData.StageConfigData.TryGetValue(id, out var st);
                    var detail = st != null ? $"Lv.{st.Level} · {st.MonsterList.Count} 波怪物" : "";
                    return new AdminHandbookEntryDto(id, name, detail);
                }).ToList();
            }
            default:
            {
                if (fileMap.TryGetValue(section, out var secDict) && secDict.Count > 0)
                {
                    return secDict.OrderBy(kv => kv.Key)
                        .Select(kv => new AdminHandbookEntryDto(kv.Key, kv.Value, ""))
                        .ToList();
                }

                return section switch
                {
                    "CurrencyWarRole" => GameData.GridFightRoleBasicInfoData.Values
                        .OrderBy(r => r.SeasonID).ThenBy(r => r.Rarity).ThenBy(r => r.ID)
                        .Select(r => new AdminHandbookEntryDto((int)r.ID,
                            ResolveHandbookName("Avatar", (int)r.AvatarID, fileMap) is { Length: > 0 } n ? n : $"Role #{r.ID}",
                            $"S{r.SeasonID} · Cost {r.Rarity}"))
                        .ToList(),
                    "CurrencyWarEquipment" => GameData.GridFightEquipmentData.Values
                        .OrderBy(e => e.ID)
                        .Select(e => new AdminHandbookEntryDto((int)e.ID, $"装备 #{e.ID}", e.EquipCategory.ToString()))
                        .ToList(),
                    "CurrencyWarConsumable" => GameData.GridFightConsumablesData.Values
                        .OrderBy(c => c.ID)
                        .Select(c => new AdminHandbookEntryDto((int)c.ID, $"消耗品 #{c.ID}", ""))
                        .ToList(),
                    "CurrencyWarOrb" => GameData.GridFightOrbData.Values
                        .OrderBy(o => o.OrbID)
                        .Select(o => new AdminHandbookEntryDto((int)o.OrbID, $"宝珠 #{o.OrbID}", o.Type.ToString()))
                        .ToList(),
                    "CurrencyWarAugment" => GameData.GridFightAugmentData.Values
                        .OrderBy(a => a.ID)
                        .Select(a => new AdminHandbookEntryDto((int)a.ID, $"强化 #{a.ID}", a.Quality.ToString()))
                        .ToList(),
                    _ => []
                };
            }
        }
    }

    public class AdminExecuteCommandRequest
    {
        public string? command { get; set; }
        public int? target_uid { get; set; }
    }

    public class AdminBatchCommandRequest
    {
        public List<string>? commands { get; set; }
        public List<int>? target_uids { get; set; }
        public bool? all_online { get; set; }
    }
}
