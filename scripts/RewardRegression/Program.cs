using System.Reflection;
using March7thHoney.Data;
using March7thHoney.Data.Config;
using March7thHoney.Data.Excel;
using March7thHoney.Database;
using March7thHoney.Database.Generated;
using March7thHoney.Database.Inventory;
using March7thHoney.Database.Player;
using March7thHoney.Database.Quests;
using MissionInfo = March7thHoney.Data.Config.MissionInfo;
using March7thHoney.Enums.Item;
using March7thHoney.Enums.Mission;
using March7thHoney.GameServer.Game.Inventory;
using March7thHoney.GameServer.Game.Mission;
using March7thHoney.GameServer.Game.Mission.FinishType;
using March7thHoney.GameServer.Game.Player;
using March7thHoney.GameServer.Game.Raid;
using March7thHoney.Internationalization;
using March7thHoney.Util;
using Microsoft.Data.Sqlite;

// Reward idempotency regression (resource-free). A normal completion pays a sub's SubRewardID when the sub ends and the
// main pays the same id again through SubRewardList; the payout record (MissionData.PaidSubRewardIds) makes the second
// credit disappear without losing any reward. The DatabaseHelper flush hold keeps the record and the items together on
// disk: no flush, SaveUidData or partial writer may persist one without the other, and a failed write rolls back both.
var repository = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var scratch = Path.Combine(Path.GetTempPath(), "m7h-reward-regression-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(scratch);
Environment.CurrentDirectory = scratch;
var config = ConfigManager.Config;
config.Path.ConfigPath = scratch;
config.Path.LanguagePath = Path.Combine(repository, "Config/Languages");
config.Path.ResourcePath = Path.Combine(scratch, "no-raw-resource-json");
config.Path.DatabasePath = scratch;
config.Path.LogPath = Path.Combine(scratch, "Logs");
config.Database.DatabaseType = "sqlite";
config.Database.DatabaseName = "regression.db";
config.ServerOption.Language = "EN";
config.ServerOption.WelcomeMail.Enabled = false;
I18NManager.LoadLanguage();
new DatabaseHelper().Initialize(startSaveThread: false);
var dbPath = Path.Combine(scratch, "regression.db");

var failures = new List<string>();
var checks = 0;
void Check(string name, bool pass, string detail = "")
{
    checks++;
    Console.WriteLine($"{(pass ? "PASS" : "FAIL")} {name}{(pass || detail == "" ? "" : "  [" + detail + "]")}");
    if (!pass) failures.Add(name);
}

const int Hcoin = 1, ItemA = 900001, ItemB = 900002, ItemC = 900003, ItemD = 900004, ItemF = 900006;
const int EquipE1 = 900011, EquipE2 = 900012;
void Item(int id, ItemMainTypeEnum type) => GameData.ItemConfigData[id] = new ItemConfigExcel
{ ID = id, ItemMainType = type, PileLimit = type == ItemMainTypeEnum.Virtual ? 0 : 99999 };
Item(Hcoin, ItemMainTypeEnum.Virtual);
foreach (var id in new[] { ItemA, ItemB, ItemC, ItemD, ItemF }) Item(id, ItemMainTypeEnum.Material);
Item(EquipE1, ItemMainTypeEnum.Equipment);
Item(EquipE2, ItemMainTypeEnum.Equipment);
// 1: sub 1 reward (A x5 + 100 Jade) | 2: sub 2 reward (B x3) | 3: main RewardID (C x7) | 4: orphan (D x2)
// 5: sub 1 reward with two equipment and a stack (full-inventory cases)
GameData.RewardDataData[1] = new RewardDataExcel { RewardID = 1, ItemID_1 = ItemA, Count_1 = 5, Hcoin = 100 };
GameData.RewardDataData[2] = new RewardDataExcel { RewardID = 2, ItemID_1 = ItemB, Count_1 = 3 };
GameData.RewardDataData[3] = new RewardDataExcel { RewardID = 3, ItemID_1 = ItemC, Count_1 = 7 };
GameData.RewardDataData[4] = new RewardDataExcel { RewardID = 4, ItemID_1 = ItemD, Count_1 = 2 };
// 7: sub 1 reward with two stacks (A x5 + F x2): a payout interrupted after the first stack is visible
GameData.RewardDataData[7] = new RewardDataExcel { RewardID = 7, ItemID_1 = ItemA, Count_1 = 5, ItemID_2 = ItemF, Count_2 = 2 };
GameData.RewardDataData[5] = new RewardDataExcel
{ RewardID = 5, ItemID_1 = EquipE1, Count_1 = 1, ItemID_2 = EquipE2, Count_2 = 1, ItemID_3 = ItemF, Count_3 = 2 };

// One GetItem hook for the whole run: counts credited items and lets a case run code in the middle of a payout.
var getItemEvents = new List<int>();
Action? midPayout = null;
MissionManager.FinishTypeHandlers[MissionFinishTypeEnum.GetItem] = new HookHandler(getItemEvents, () => midPayout?.Invoke());

var slot = 0;
Scenario Make(int[]? subRewardList = null, int sub1Reward = 1, bool hookSub = false, bool accept = true)
{
    slot++;
    var uid = 72100 + slot;
    var s = new Scenario { Uid = uid, MainId = 990000 + slot * 10, Sub1 = 990001 + slot * 10, Sub2 = 990002 + slot * 10, Hook = 990003 + slot * 10 };
    var info = new MissionInfo { MainMissionID = s.MainId };
    var s1 = new SubMissionInfo { ID = s.Sub1, MainMissionID = s.MainId, SubRewardID = sub1Reward };
    var s2 = new SubMissionInfo { ID = s.Sub2, MainMissionID = s.MainId, SubRewardID = 2 };
    info.SubMissionList.Add(s1);
    info.SubMissionList.Add(s2);
    var subs = new List<SubMissionInfo> { s1, s2 };
    if (hookSub)
    {
        // Running, but outside the main's own sub list: closing the main must not finish it mid-payout.
        var h = new SubMissionInfo { ID = s.Hook, MainMissionID = s.MainId, FinishType = MissionFinishTypeEnum.GetItem, ParamInt1 = -1 };
        GameData.SubMissionInfoData[s.Hook] = new SubMissionData(s.Hook) { MainMissionId = s.MainId, SubMissionInfo = h, MainMissionInfo = info };
    }

    info.FinishSubMissionList = [s.Sub1, s.Sub2];
    var main = new MainMissionExcel { MainMissionID = s.MainId, RewardID = 3, SubRewardList = subRewardList?.ToList() ?? [1, 2] };
    typeof(MainMissionExcel).GetProperty(nameof(MainMissionExcel.MissionInfo))!.SetValue(main, info);
    main.SubMissionIds = subs.Select(x => x.ID).ToList();
    GameData.MainMissionData[s.MainId] = main;
    foreach (var sub in subs)
        GameData.SubMissionInfoData[sub.ID] = new SubMissionData(sub.ID) { MainMissionId = s.MainId, SubMissionInfo = sub, MainMissionInfo = info };
    s.Main = main;
    Attach(s);
    s.Mission.Data.SetMainMissionStatus(s.MainId, MissionPhaseEnum.Accept);
    if (accept)
    {
        s.Mission.Data.SetSubMissionStatus(s.Sub1, MissionPhaseEnum.Accept);
        s.Mission.Data.SetSubMissionStatus(s.Sub2, MissionPhaseEnum.Accept);
        if (hookSub) s.Mission.Data.SetSubMissionStatus(s.Hook, MissionPhaseEnum.Accept);
    }

    return s;
}

// Builds the player and the managers on whatever rows the cache holds (fresh rows, or rows loaded after a restart).
void Attach(Scenario s, PlayerData? loaded = null)
{
    var player = loaded == null ? new PlayerInstance(s.Uid) { Uid = s.Uid } : new PlayerInstance(loaded) { Uid = s.Uid };
    var inventory = new InventoryManager(player);
    typeof(PlayerInstance).GetProperty(nameof(PlayerInstance.InventoryManager))!.SetValue(player, inventory);
    var mission = new MissionManager(player);
    mission.Data.EnableMissionOverride = true;
    typeof(PlayerInstance).GetProperty(nameof(PlayerInstance.MissionManager))!.SetValue(player, mission);
    typeof(PlayerInstance).GetProperty(nameof(PlayerInstance.RaidManager))!.SetValue(player, new RaidManager(player));
    typeof(PlayerInstance).GetProperty(nameof(PlayerInstance.QuestManager))!.SetValue(player,
        new March7thHoney.GameServer.Game.Quest.QuestManager(player));
    s.Player = player;
    s.Inventory = inventory;
    s.Mission = mission;
}

long Owned(Scenario s, int id) => s.Inventory.Data.MaterialItems.Where(x => x.ItemId == id).Sum(x => (long)x.Count);
string State(Scenario s) =>
    $"A={Owned(s, ItemA)} B={Owned(s, ItemB)} C={Owned(s, ItemC)} D={Owned(s, ItemD)} jade={s.Player.Data.Hcoin}";
bool Is(Scenario s, long a, long b, long c, long jade, long d = 0) =>
    Owned(s, ItemA) == a && Owned(s, ItemB) == b && Owned(s, ItemC) == c && s.Player.Data.Hcoin == jade && Owned(s, ItemD) == d;

// What is on disk for one UID: the payout record and the credited stacks, read through a separate connection.
(HashSet<int> Marks, long A, long B, long F)? OnDisk(int uid)
{
    using var db = new SqliteConnection($"Data Source={dbPath}");
    db.Open();
    var mission = EntityStores.Map[typeof(MissionData)].LoadAll(db).OfType<MissionData>().SingleOrDefault(x => x.Uid == uid);
    var inventory = EntityStores.Map[typeof(InventoryData)].LoadAll(db).OfType<InventoryData>().SingleOrDefault(x => x.Uid == uid);
    if (mission == null || inventory == null) return null;
    long Sum(int id) => inventory.MaterialItems.Where(x => x.ItemId == id).Sum(x => (long)x.Count);
    return ((mission.PaidSubRewardIds ?? []).ToHashSet(), Sum(ItemA), Sum(ItemB), Sum(ItemF));
}

// The invariant of the whole design: a sub is recorded on disk if and only if its items are on disk.
// With twoStacks, sub 1 pays A and F together: one of them without the other is a half-written payout.
bool Consistent(Scenario s, bool twoStacks = false)
{
    var disk = OnDisk(s.Uid);
    if (disk == null) return true;
    var sub1Items = twoStacks ? disk.Value.A > 0 && disk.Value.F > 0 : disk.Value.A > 0;
    var halfWritten = twoStacks && (disk.Value.A > 0) != (disk.Value.F > 0);
    return !halfWritten && disk.Value.Marks.Contains(s.Sub1) == sub1Items && disk.Value.Marks.Contains(s.Sub2) == (disk.Value.B > 0);
}

// Process death: memory is dropped and the UID's rows are read back from the database.
void Restart(Scenario s)
{
    DatabaseHelper.UidInstanceMap.TryRemove(s.Uid, out _);
    var rows = new List<BaseDatabaseDataHelper>();
    using (var db = new SqliteConnection($"Data Source={dbPath}"))
    {
        db.Open();
        foreach (var store in EntityStores.Map.Values)
            rows.AddRange(store.LoadAll(db).Where(x => x.Uid == s.Uid));
    }

    DatabaseHelper.UidInstanceMap[s.Uid] = rows;
    Attach(s, rows.OfType<PlayerData>().Single());
}

void Flush(Scenario s)
{
    DatabaseHelper.MarkDirty(s.Uid);
    DatabaseHelper.Instance!.SaveDatabase();
}

void SqlOnDb(string sql)
{
    using var db = new SqliteConnection($"Data Source={dbPath}");
    db.Open();
    using var cmd = db.CreateCommand();
    cmd.CommandText = sql;
    cmd.ExecuteNonQuery();
}

string TableOf<T>() => EntityStores.Map[typeof(T)].Table;
string Show(List<ItemData> list) => string.Join(",", list.Select(x => $"{x.ItemId}x{x.Count}"));

// ---- T1-T12: payout behaviour ------------------------------------------------------------------------------------
{
    var s = Make();
    await s.Mission.FinishSubMission(s.Sub1);
    await s.Mission.FinishSubMission(s.Sub2);
    Check("T1 normal completion pays each sub reward once (A5 B3 C7 Jade100)", Is(s, 5, 3, 7, 100), State(s));
    Check("T1 the payout record holds both subs and the main is finished",
        s.Mission.Data.IsSubRewardPaid(s.Sub1) && s.Mission.Data.IsSubRewardPaid(s.Sub2) &&
        s.Mission.GetMainMissionStatus(s.MainId) == MissionPhaseEnum.Finish);
}
{
    var s = Make();
    await s.Mission.FinishMainMission(s.MainId);
    Check("T2 FinishMainMission directly still pays every entry once (A5 B3 C7 Jade100)", Is(s, 5, 3, 7, 100), State(s));
    await s.Mission.FinishMainMission(s.MainId);
    Check("T2 a repeated main completion pays nothing", Is(s, 5, 3, 7, 100), State(s));
}
{
    var s = Make();
    await s.Mission.FinishSubMission(s.Sub1);
    await s.Mission.FinishMainMission(s.MainId);
    Check("T3 mixed: the normal sub is not paid again, the forced sub is paid by the main (A5 B3)", Is(s, 5, 3, 7, 100), State(s));
}
{
    var s = Make();
    s.Mission.Data.SetSubMissionStatus(s.Sub2, MissionPhaseEnum.None);
    await s.Mission.FinishSubMission(s.Sub1);
    await s.Mission.FinishMainMission(s.MainId);
    Check("T4 a sub that was never accepted is still paid by the main (B3)", Is(s, 5, 3, 7, 100), State(s));
}
{
    var s = Make([1, 2, 4]);
    await s.Mission.FinishSubMission(s.Sub1);
    await s.Mission.FinishSubMission(s.Sub2);
    Check("T5 an orphan SubRewardList entry is still paid, once (D2)", Is(s, 5, 3, 7, 100, 2), State(s));
}
{
    var s = Make();
    s.Mission.Data.SetSubMissionStatus(s.Sub2, MissionPhaseEnum.Accept);
    // Both subs end normally while the main's gate also lists a third sub, which is then cancelled: the main is
    // closed afterwards by CloseSatisfiedMainMission, with every SubRewardID already paid.
    s.Main.MissionInfo.FinishSubMissionList = [s.Sub1, s.Sub2, 990999];
    GameData.SubMissionInfoData[990999] = new SubMissionData(990999) { MainMissionId = s.MainId, SubMissionInfo = new SubMissionInfo { ID = 990999 }, MainMissionInfo = s.Main.MissionInfo };
    s.Mission.Data.SetSubMissionStatus(990999, MissionPhaseEnum.Accept);
    await s.Mission.FinishSubMission(s.Sub1);
    await s.Mission.FinishSubMission(s.Sub2);
    Check("T6 before the close: both subs paid, main still open", Is(s, 5, 3, 0, 0) && s.Mission.GetMainMissionStatus(s.MainId) == MissionPhaseEnum.Accept, State(s));
    s.Mission.Data.SetSubMissionStatus(990999, MissionPhaseEnum.Cancel);
    var close = typeof(MissionManager).GetMethod("CloseSatisfiedMainMission", BindingFlags.NonPublic | BindingFlags.Instance)!;
    await (ValueTask<bool>)close.Invoke(s.Mission, [s.MainId, s.Main])!;
    Check("T6 CloseSatisfiedMainMission pays the main only (A5 B3 C7 Jade100)", Is(s, 5, 3, 7, 100), State(s));
}
{
    var s = Make();
    await s.Mission.FinishSubMission(s.Sub1);
    Check("T7 before the main: the sub paid its items but never Jade", Is(s, 5, 0, 0, 0), State(s));
    await s.Mission.FinishMainMission(s.MainId);
    Check("T7 the Jade of the entry is paid by the main exactly once while its items are skipped", Is(s, 5, 3, 7, 100), State(s));
}
{
    var s = Make();
    s.Mission.Data.ReplayedRogueTutorialRewardIds.Add(s.MainId);
    await s.Mission.FinishSubMission(s.Sub1);
    await s.Mission.FinishSubMission(s.Sub2);
    Check("T8 a replayed tutorial pays nothing and records nothing", Is(s, 0, 0, 0, 0) && s.Mission.Data.PaidSubRewardIds.Count == 0, State(s));
}
{
    // T9/T10: what the two notifies list. Baseline (unfixed e2755e2c) output for the same sequence is the expected text.
    var s = Make();
    await s.Mission.FinishSubMission(s.Sub1);
    var mainList = await s.Mission.PayMissionReward(s.MainId);
    var sub2List = await s.Mission.PaySubMissionReward(s.Sub2);
    Console.WriteLine($"INFO main notify = {Show(mainList)} | sub2 notify = {Show(sub2List)}");
    Check("T9 MissionRewardScNotify lists the same items as before the fix", Show(mainList) == ExpectedMainNotify, Show(mainList));
    Check("T10 SubMissionRewardScNotify of the last sub is unchanged", Show(sub2List) == ExpectedSubNotify, Show(sub2List));
    Check("T9/T10 and the inventory holds each item once", Is(s, 5, 3, 7, 100), State(s));
}
{
    var s = Make(hookSub: true);
    getItemEvents.Clear();
    await s.Mission.FinishSubMission(s.Sub1);
    await s.Mission.FinishSubMission(s.Sub2);
    Check("T11 GetItem is counted once per credited item (A, B, C), not per duplicate",
        getItemEvents.Count(x => x == ItemA) == 1 && getItemEvents.Count(x => x == ItemB) == 1 &&
        getItemEvents.Count(x => x == ItemC) == 1, string.Join(",", getItemEvents));
}
{
    // T12 unlockall: it marks subs Finish without paying. Nothing was credited, so no record exists and the main pays them.
    var s = Make();
    foreach (var id in new[] { s.Sub1, s.Sub2 }) s.Mission.Data.SetSubMissionStatus(id, MissionPhaseEnum.Finish);
    await s.Mission.FinishMainMission(s.MainId);
    Check("T12 unlockall: subs left Finish without a payout are paid by the main (A5 B3 C7)", Is(s, 5, 3, 7, 100), State(s));
    var done = Make();
    foreach (var id in new[] { done.Sub1, done.Sub2 }) done.Mission.Data.SetSubMissionStatus(id, MissionPhaseEnum.Finish);
    done.Mission.Data.SetMainMissionStatus(done.MainId, MissionPhaseEnum.Finish);
    await done.Mission.FinishMainMission(done.MainId);
    Check("T12 unlockall on a main it also finished pays nothing, as before", Is(done, 0, 0, 0, 0), State(done));
}

// ---- repeated runs -----------------------------------------------------------------------------------------------
{
    var s = Make();
    await s.Mission.FinishSubMission(s.Sub1);
    await s.Mission.FinishSubMission(s.Sub2);
    await s.Mission.ReAcceptMainMission(s.MainId, sendPacket: false);
    Check("Reaccept clears the payout record of the finished run", s.Mission.Data.PaidSubRewardIds.Count == 0);
    s.Mission.Data.SetMainMissionStatus(s.MainId, MissionPhaseEnum.Accept);
    s.Mission.Data.SetSubMissionStatus(s.Sub1, MissionPhaseEnum.Accept);
    s.Mission.Data.SetSubMissionStatus(s.Sub2, MissionPhaseEnum.Accept);
    await s.Mission.FinishSubMission(s.Sub1);
    await s.Mission.FinishSubMission(s.Sub2);
    Check("The re-accepted run pays once more, once (A10 B6 C14 Jade200)", Is(s, 10, 6, 14, 200), State(s));
    await s.Mission.RemoveMainMission(s.MainId, sendPacket: false);
    Check("RemoveMainMission clears the payout record", s.Mission.Data.PaidSubRewardIds.Count == 0);
}

// ---- full inventory and partial grants ---------------------------------------------------------------------------
{
    var s = Make(sub1Reward: 5);
    GameData.RewardDataData[6] = new RewardDataExcel { RewardID = 6, ItemID_1 = ItemA, Count_1 = 1 };
    s.Main.SubRewardList = [5, 2];
    var equipment = s.Inventory.Data.EquipmentItems;
    while (equipment.Count < GameConstants.INVENTORY_MAX_EQUIPMENT - 1)
        equipment.Add(new ItemData { ItemId = 1, Count = 1, UniqueId = equipment.Count + 1 });
    await s.Mission.FinishSubMission(s.Sub1);
    Check("Full inventory: nothing of the entry is credited (no partial grant)",
        equipment.Count == GameConstants.INVENTORY_MAX_EQUIPMENT - 1 && Owned(s, ItemF) == 0);
    Check("Full inventory: the sub is not recorded as paid", !s.Mission.Data.IsSubRewardPaid(s.Sub1));
    await s.Mission.FinishSubMission(s.Sub2);
    Check("Full inventory: the main does not pay a partial grant either", equipment.Count == GameConstants.INVENTORY_MAX_EQUIPMENT - 1 && Owned(s, ItemF) == 0 && !s.Mission.Data.IsSubRewardPaid(s.Sub1));
    equipment.RemoveRange(0, 10);
    await s.Mission.PayMissionReward(s.MainId);
    var equipmentAfter = s.Inventory.Data.EquipmentItems.Count(x => x.ItemId is EquipE1 or EquipE2);
    Check("Full inventory: once there is room the entry pays in full",
        Owned(s, ItemF) == 2 && equipmentAfter == 2 && s.Mission.Data.IsSubRewardPaid(s.Sub1),
        $"F={Owned(s, ItemF)} equipment={equipmentAfter}");
    await s.Mission.PayMissionReward(s.MainId);
    await s.Mission.PaySubMissionReward(s.Sub1);
    Check("Full inventory: a repeat adds nothing",
        Owned(s, ItemF) == 2 && s.Inventory.Data.EquipmentItems.Count(x => x.ItemId is EquipE1 or EquipE2) == 2);
}

// ---- concurrency -------------------------------------------------------------------------------------------------
{
    var s = Make();
    var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(async () => await s.Mission.PaySubMissionReward(s.Sub1))));
    Check("Concurrent: eight simultaneous payouts of one sub credit it once", Owned(s, ItemA) == 5, State(s));
    Check("Concurrent: every one of them still lists the items", results.All(r => r.Any(x => x.ItemId == ItemA)));
}
{
    // A second payout that starts while the first one is half done, on the same logical flow.
    var s = Make([7, 2], sub1Reward: 7, hookSub: true);
    var inner = false;
    midPayout = () =>
    {
        if (inner) return;
        inner = true;
        s.Mission.PayMissionReward(s.MainId).AsTask().GetAwaiter().GetResult();
    };
    await s.Mission.PaySubMissionReward(s.Sub1);
    midPayout = null;
    Check("Concurrent: a main payout started mid-way through the sub payout does not credit the sub's entry again",
        Owned(s, ItemA) == 5 && Owned(s, ItemF) == 2 && Owned(s, ItemC) == 7, State(s) + $" F={Owned(s, ItemF)}");
}
{
    var s = Make(hookSub: true);
    var inner = false;
    midPayout = () =>
    {
        if (inner) return;
        inner = true;
        s.Mission.PaySubMissionReward(s.Sub1).AsTask().GetAwaiter().GetResult();
    };
    await s.Mission.PayMissionReward(s.MainId);
    midPayout = null;
    Check("Concurrent: a sub payout started mid-way through the main payout credits its entry once",
        Is(s, 5, 3, 7, 100), State(s));
}

// ---- persistence: flush hold, one transaction, crash points, reload -----------------------------------------------
{
    // A flush forced while the payout is half done (inside the GetItem of the first credited item).
    var s = Make([7, 2], sub1Reward: 7, hookSub: true);
    Flush(s);
    var snapshots = new List<string>();
    var violations = 0;
    var midCalls = 0;
    midPayout = () =>
    {
        midCalls++;
        DatabaseHelper.MarkDirty(s.Uid);
        Task.Run(() => DatabaseHelper.Instance!.SaveDatabase()).Wait();
        var disk = OnDisk(s.Uid)!.Value;
        snapshots.Add($"marks={disk.Marks.Count} A={disk.A} F={disk.F} B={disk.B}");
        if (!Consistent(s, twoStacks: true)) violations++;
    };
    await s.Mission.FinishSubMission(s.Sub1);
    await s.Mission.FinishSubMission(s.Sub2);
    midPayout = null;
    Check("Flush during a payout: the hook ran in the middle of the payouts", midCalls >= 3, $"calls={midCalls}");
    Check("Flush during a payout: no persisted state has the items without the record or the record without the items",
        violations == 0, string.Join(" | ", snapshots));
    Check("Flush during a payout: the held UID was deferred, not written (disk still empty in the middle)",
        snapshots.Count > 0 && snapshots[0] == "marks=0 A=0 F=0 B=0", snapshots.FirstOrDefault() ?? "");
    Flush(s);
    var disk = OnDisk(s.Uid)!.Value;
    Check("Flush during a payout: after the hold the next flush writes items and record together",
        disk.Marks.SetEquals([s.Sub1, s.Sub2]) && disk.A == 5 && disk.F == 2 && disk.B == 3 && Consistent(s, twoStacks: true));
}
{
    // Logout/reset/GM saves (SaveUidData) and a partial writer, both started in the middle of a payout.
    var s = Make(hookSub: true);
    Flush(s);
    Task? saving = null, atomic = null;
    var atomicRan = false;
    var midDisk = "";
    var atomicRanMid = true;
    midPayout = () =>
    {
        if (saving != null) return;
        saving = Task.Run(() => DatabaseHelper.Instance!.SaveUidData(s.Uid));
        atomic = Task.Run(() => DatabaseHelper.UpdateInstancesAtomically(s.Uid, () => atomicRan = true, () => { }, s.Inventory.Data, s.Mission.Data));
        Thread.Sleep(300);
        var disk = OnDisk(s.Uid)!.Value;
        midDisk = $"marks={disk.Marks.Count} A={disk.A} B={disk.B}";
        atomicRanMid = atomicRan;
    };
    await s.Mission.FinishSubMission(s.Sub1);
    midPayout = null;
    Check("Logout/GM save during a payout: it waits and writes nothing while the UID is held", midDisk == "marks=0 A=0 B=0" && !atomicRanMid, midDisk);
    var finished = Task.WhenAll(saving!, atomic!).Wait(TimeSpan.FromSeconds(5));
    Check("Logout/GM save during a payout: both complete right after the hold (no deadlock)", finished && atomicRan);
    var disk = OnDisk(s.Uid)!.Value;
    Check("Logout/GM save during a payout: the save then holds the items and the record together",
        disk.Marks.SetEquals([s.Sub1]) && disk.A == 5 && Consistent(s));
}
{
    // Crash before the transaction: nothing was flushed, so a restart finds neither items nor record, and the main pays.
    var s = Make();
    Flush(s);
    await s.Mission.FinishSubMission(s.Sub1);
    Restart(s);
    s.Mission.Data.SetMainMissionStatus(s.MainId, MissionPhaseEnum.Accept);
    Check("Crash before the commit: the restart finds neither items nor record", Owned(s, ItemA) == 0 && !s.Mission.Data.IsSubRewardPaid(s.Sub1));
    await s.Mission.FinishMainMission(s.MainId);
    Check("Crash before the commit: the lost payout is recovered once by the main (A5 B3 C7)", Is(s, 5, 3, 7, 100), State(s));
}
foreach (var failing in new[] { typeof(MissionData), typeof(InventoryData) })
{
    // Crash during the transaction: the second row's write fails after the first one was written; both roll back.
    var s = Make();
    Flush(s);
    await s.Mission.FinishSubMission(s.Sub1);
    var table = EntityStores.Map[failing].Table;
    SqlOnDb($"CREATE TRIGGER crash_{table} BEFORE UPDATE ON {table} BEGIN SELECT RAISE(ABORT, 'simulated crash'); END;");
    Flush(s);
    var disk = OnDisk(s.Uid)!.Value;
    Check($"Crash during the transaction ({table} write fails): neither the items nor the record reached the disk",
        disk.A == 0 && disk.Marks.Count == 0);
    SqlOnDb($"DROP TRIGGER crash_{table};");
    Flush(s);
    disk = OnDisk(s.Uid)!.Value;
    Check($"Crash during the transaction ({table}): the retry persists both", disk.A == 5 && disk.Marks.SetEquals([s.Sub1]));

    var t = Make();
    Flush(t);
    await t.Mission.FinishSubMission(t.Sub1);
    SqlOnDb($"CREATE TRIGGER crash_{table} BEFORE UPDATE ON {table} BEGIN SELECT RAISE(ABORT, 'simulated crash'); END;");
    DatabaseHelper.Instance!.SaveUidData(t.Uid);
    disk = OnDisk(t.Uid)!.Value;
    Check($"SaveUidData is one transaction ({table} write fails): nothing of the payout reached the disk",
        disk.A == 0 && disk.Marks.Count == 0);
    SqlOnDb($"DROP TRIGGER crash_{table};");
    DatabaseHelper.Instance.SaveUidData(t.Uid);
    disk = OnDisk(t.Uid)!.Value;
    Check($"SaveUidData ({table}): the retry persists both", disk.A == 5 && disk.Marks.SetEquals([t.Sub1]));
}
{
    // Crash after the commit: items and record are both on disk, so the restart cannot pay the entry again.
    var s = Make();
    await s.Mission.FinishSubMission(s.Sub1);
    Flush(s);
    Restart(s);
    Check("Reload: the payout record survives a restart", s.Mission.Data.IsSubRewardPaid(s.Sub1) && Owned(s, ItemA) == 5);
    s.Mission.Data.SetMainMissionStatus(s.MainId, MissionPhaseEnum.Accept);
    s.Mission.Data.SetSubMissionStatus(s.Sub2, MissionPhaseEnum.Accept);
    await s.Mission.FinishSubMission(s.Sub2);
    Check("Crash after the commit: the finished main pays the rest and never the paid sub again (A5 B3 C7)", Is(s, 5, 3, 7, 100), State(s));
}
{
    // Stress: a thread flushes and checks the disk continuously while complete runs are paid.
    var violations = 0;
    var flushes = 0;
    using var stop = new CancellationTokenSource();
    var current = new Scenario[1];
    var flusher = Task.Run(() =>
    {
        while (!stop.IsCancellationRequested)
        {
            var s = current[0];
            if (s == null) continue;
            DatabaseHelper.MarkDirty(s.Uid);
            DatabaseHelper.Instance!.SaveDatabase();
            flushes++;
            if (!Consistent(s)) violations++;
        }
    });
    for (var i = 0; i < 40; i++)
    {
        var s = Make();
        current[0] = s;
        await s.Mission.FinishSubMission(s.Sub1);
        await s.Mission.FinishSubMission(s.Sub2);
    }

    stop.Cancel();
    await flusher;
    Check("Stress: 40 runs under continuous flushing never persisted a torn payout", violations == 0 && flushes > 0, $"violations={violations} flushes={flushes}");
}

// ---- saves written before the record existed -----------------------------------------------------------------------
{
    var s = Make();
    Flush(s);
    SqlOnDb($"ALTER TABLE {TableOf<MissionData>()} DROP COLUMN PaidSubRewardIds;");
    using (var db = new SqliteConnection($"Data Source={dbPath}"))
    {
        db.Open();
        EntityStores.Map[typeof(MissionData)].EnsureTable(db);
        var rows = EntityStores.Map[typeof(MissionData)].LoadAll(db).OfType<MissionData>().Where(x => x.Uid == s.Uid).ToList();
        Check("Old save: the missing column is added back and the row loads with an empty record",
            rows.Count == 1 && (rows[0].PaidSubRewardIds ?? []).Count == 0);
    }

    Restart(s);
    s.Mission.Data.PaidSubRewardIds = null!;
    s.Mission.Data.SetMainMissionStatus(s.MainId, MissionPhaseEnum.Accept);
    s.Mission.Data.SetSubMissionStatus(s.Sub1, MissionPhaseEnum.Accept);
    s.Mission.Data.SetSubMissionStatus(s.Sub2, MissionPhaseEnum.Accept);
    await s.Mission.FinishSubMission(s.Sub1);
    await s.Mission.FinishSubMission(s.Sub2);
    Check("Old save: a null record behaves as empty and the run pays once (A5 B3 C7)", Is(s, 5, 3, 7, 100), State(s));
}
{
    // A mission in flight at the upgrade: its first sub was paid by the old build (items in the inventory, no record).
    // No backfill from Finish, so the main pays that entry once more: a documented one-off, never a loss.
    var s = Make();
    await s.Inventory.AddItem(ItemA, 5, false);
    s.Mission.Data.SetSubMissionStatus(s.Sub1, MissionPhaseEnum.Finish);
    await s.Mission.FinishSubMission(s.Sub2);
    Check("Old save in flight: the one-off duplicate is the only difference, nothing is lost (A10 B3 C7 Jade100)", Is(s, 10, 3, 7, 100), State(s));
}

Console.WriteLine($"Reward regression checks: {checks}, failures: {failures.Count}");
try { Directory.Delete(scratch, true); } catch (IOException) { }
return failures.Count == 0 ? 0 : 1;

partial class Program
{
    // Filled from the unfixed code: the items MissionRewardScNotify / SubMissionRewardScNotify listed for the same steps.
    public const string ExpectedMainNotify = "900003x7,1x100,900001x5,900002x3";
    public const string ExpectedSubNotify = "900002x3";
}

sealed class Scenario
{
    public int Uid, MainId, Sub1, Sub2, Hook;
    public MainMissionExcel Main = null!;
    public PlayerInstance Player = null!;
    public InventoryManager Inventory = null!;
    public MissionManager Mission = null!;
}

sealed class HookHandler(List<int> events, Action mid) : MissionFinishTypeHandler
{
    public override ValueTask HandleMissionFinishType(PlayerInstance player, SubMissionInfo info, object? arg)
    {
        // The manager also calls this with a null argument after every sub finish; only an AddItem carries the item.
        if (arg is not March7thHoney.Proto.Item item) return ValueTask.CompletedTask;
        events.Add((int)item.ItemId);
        mid();
        return ValueTask.CompletedTask;
    }

    public override ValueTask HandleQuestFinishType(PlayerInstance player, QuestDataExcel quest, FinishWayExcel excel, object? arg) =>
        ValueTask.CompletedTask;
}
