using March7thHoney.Data;
using March7thHoney.Data.Custom;
using March7thHoney.Data.Excel;
using March7thHoney.Database;
using March7thHoney.Database.Avatar;
using March7thHoney.Database.Inventory;
using March7thHoney.GameServer.Server.Packet.Send.PlayerSync;
using March7thHoney.Util;

namespace March7thHoney.GameServer.Game.Avatar;

public partial class AvatarManager
{
    /// <summary>
    ///     Equips the relics of Config/Custom/RelicBuild.json on the given paths. The relics worn before stay in the
    ///     inventory. A piece that is already worn or lies unused in the inventory is not created again, so repeating
    ///     the build does not fill the inventory.
    /// </summary>
    /// <returns>
    ///     The paths fully equipped, those left incomplete because of a full inventory or missing game data, and those
    ///     not owned or without a recommendation.
    /// </returns>
    public async ValueTask<(int Built, List<int> Incomplete, List<int> Unknown)> BuildRelics(
        IReadOnlyCollection<(FormalAvatarInfo Avatar, int PathId)> targets)
    {
        var inventory = Player.InventoryManager!;
        var changedAvatars = new HashSet<FormalAvatarInfo>();
        var changedItems = new HashSet<ItemData>();
        var incomplete = new List<int>();
        var unknown = new List<int>();
        var built = 0;

        foreach (var (avatar, pathId) in targets)
        {
            if (!avatar.PathInfos.TryGetValue(pathId, out var path) ||
                !GameData.RelicBuildConfig.Avatars.TryGetValue(pathId, out var pieces))
            {
                unknown.Add(pathId);
                continue;
            }

            var complete = true;
            foreach (var piece in pieces)
            {
                if (!GameData.RelicConfigData.TryGetValue(piece.RelicId, out var config) ||
                    !GameData.ItemConfigData.ContainsKey(piece.RelicId) ||
                    !GameData.RelicSubAffixData.TryGetValue(config.SubAffixGroup, out var subAffixGroup))
                {
                    complete = false;
                    continue;
                }

                var slot = (int)config.Type;
                var worn = inventory.Data.RelicItems.Find(x => x.UniqueId == path.Relic.GetValueOrDefault(slot));
                if (worn != null && IsBuildPiece(worn, piece, config, subAffixGroup)) continue;

                var relic = inventory.Data.RelicItems.Find(x =>
                    x.EquipAvatar == 0 && IsBuildPiece(x, piece, config, subAffixGroup));
                if (relic == null)
                {
                    if (inventory.Data.RelicItems.Count >= GameConstants.INVENTORY_MAX_RELIC)
                    {
                        complete = false;
                        continue;
                    }

                    relic = await inventory.PutItem(piece.RelicId, 1, level: config.MaxLevel,
                        mainAffix: piece.MainAffixId, subAffixes: ToSubAffixes(piece, subAffixGroup),
                        uniqueId: ++inventory.Data.NextUniqueId);
                }

                if (worn != null)
                {
                    worn.EquipAvatar = 0;
                    changedItems.Add(worn);
                }

                relic.EquipAvatar = avatar.BaseAvatarId;
                path.Relic[slot] = relic.UniqueId;
                changedItems.Add(relic);
                changedAvatars.Add(avatar);
            }

            if (complete) built++;
            else incomplete.Add(pathId);
        }

        if (changedItems.Count > 0)
        {
            DatabaseHelper.MarkDirty(Player.Uid);
            // The relics go first: the avatars refer to them by unique id.
            await Player.SendPacket(new PacketPlayerSyncScNotify(changedItems.ToList()));
            await Player.SendPacket(new PacketPlayerSyncScNotify(changedAvatars.ToList()));
        }

        return (built, incomplete, unknown);
    }

    private static List<ItemSubAffix> ToSubAffixes(RelicBuildPiece piece,
        Dictionary<int, RelicSubAffixConfigExcel> group)
    {
        return piece.SubAffixes.Where(x => group.ContainsKey(x.Key)).Select(x => new ItemSubAffix
        {
            Id = x.Key,
            Count = x.Value,
            Step = x.Value * group[x.Key].StepNum
        }).ToList();
    }

    private static bool IsBuildPiece(ItemData item, RelicBuildPiece piece, RelicConfigExcel config,
        Dictionary<int, RelicSubAffixConfigExcel> group)
    {
        return item.ItemId == piece.RelicId && item.Level == config.MaxLevel && item.MainAffix == piece.MainAffixId &&
               item.SubAffixes.Count == piece.SubAffixes.Count && item.SubAffixes.All(x =>
                   piece.SubAffixes.TryGetValue(x.Id, out var count) && x.Count == count &&
                   group.TryGetValue(x.Id, out var excel) && x.Step == count * excel.StepNum);
    }
}
