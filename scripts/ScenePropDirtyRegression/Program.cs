using March7thHoney.Data;
using March7thHoney.Data.Config;
using March7thHoney.Data.Config.Scene;
using March7thHoney.Data.Excel;
using March7thHoney.Database;
using March7thHoney.Database.Generated;
using March7thHoney.Database.Scene;
using March7thHoney.Enums.Item;
using March7thHoney.Enums.Mission;
using March7thHoney.Enums.Quest;
using March7thHoney.Enums.Scene;
using March7thHoney.GameServer.Game.Battle;
using March7thHoney.GameServer.Game.Inventory;
using March7thHoney.GameServer.Game.Mission;
using March7thHoney.GameServer.Game.Player;
using March7thHoney.GameServer.Game.Quest;
using March7thHoney.GameServer.Game.Raid;
using March7thHoney.GameServer.Game.Scene;
using March7thHoney.GameServer.Game.Scene.Entity;
using March7thHoney.GameServer.Server;
using March7thHoney.Internationalization;
using BattleEndStatus = March7thHoney.Proto.BattleEndStatus;
using LineupInfo = March7thHoney.Database.Lineup.LineupInfo;
using QuestStatus = March7thHoney.Proto.QuestStatus;
using March7thHoney.Util;
using Microsoft.Data.Sqlite;

// Scene prop persistence regression: SetScenePropData writes SceneData.ScenePropData, so a prop state that
// actually changes must flag the owner for the periodic flush. Resource-free: isolated config, temporary SQLite.
var repository = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var scratch = Path.Combine(Path.GetTempPath(), "m7h-scenepropdirty-regression-" + Guid.NewGuid().ToString("N"));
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

var failures = new List<string>();
var checks = 0;
void Check(string name, bool pass)
{
    checks++;
    Console.WriteLine($"{(pass ? "PASS" : "FAIL")} {name}");
    if (!pass) failures.Add(name);
}

const int Uid = 72002;
const int FloorId = 9981;
var player = new PlayerInstance(Uid) { Uid = Uid };

// Without scene data the call is a no-op and must neither throw nor flag the player.
DatabaseHelper.ClearDirty(Uid);
var baseline = DatabaseHelper.DirtyCount;
player.SetScenePropData(FloorId, 51, 300005, PropStateEnum.Open);
Check("no scene data: nothing is written and the player stays clean", DatabaseHelper.DirtyCount == baseline);

var sceneData = DatabaseHelper.Instance!.GetInstanceOrCreateNew<SceneData>(Uid);
typeof(PlayerInstance).GetProperty(nameof(PlayerInstance.SceneData))!.SetValue(player, sceneData);

DatabaseHelper.ClearDirty(Uid);
baseline = DatabaseHelper.DirtyCount;
player.SetScenePropData(FloorId, 51, 300005, PropStateEnum.Open);
Check("a prop state seen for the first time is recorded",
    sceneData.ScenePropData[FloorId][51].Single(x => x.PropId == 300005).State == PropStateEnum.Open);
Check("a new prop state flags the player for the next flush", DatabaseHelper.DirtyCount == baseline + 1);

DatabaseHelper.ClearDirty(Uid);
player.SetScenePropData(FloorId, 51, 300005, PropStateEnum.Open);
Check("repeating the same state does not flag the player again", DatabaseHelper.DirtyCount == baseline);

player.SetScenePropData(FloorId, 51, 300005, PropStateEnum.Closed);
Check("a changed state is recorded", sceneData.ScenePropData[FloorId][51].Single(x => x.PropId == 300005).State == PropStateEnum.Closed);
Check("a changed state flags the player", DatabaseHelper.DirtyCount == baseline + 1);

DatabaseHelper.ClearDirty(Uid);
player.SetScenePropData(FloorId, 52, 300006, PropStateEnum.Open);
Check("a second prop in another group is new and flags the player", DatabaseHelper.DirtyCount == baseline + 1);

// The scene entity path (EntityProp.SetState -> SetScenePropData) honours the group's save type.
var plane = new MazePlaneExcel { PlaneID = 998, StartFloorID = FloorId };
var scene = new SceneInstance(player, plane, FloorId, 1);
typeof(PlayerInstance).GetProperty(nameof(PlayerInstance.SceneInstance))!.SetValue(player, scene);
EntityProp MakeProp(int groupId, int propId, SaveTypeEnum saveType) =>
    new(scene, new MazePropExcel { ID = propId }, new GroupInfo { Id = groupId, SaveType = saveType },
        new PropInfo { ID = propId, PropID = propId })
    { GroupId = groupId, InstId = propId, State = PropStateEnum.Closed };

DatabaseHelper.ClearDirty(Uid);
await MakeProp(53, 300007, SaveTypeEnum.Permanent).SetState(PropStateEnum.Open);
Check("EntityProp.SetState in a saved group flags the player", DatabaseHelper.DirtyCount == baseline + 1);

DatabaseHelper.ClearDirty(Uid);
await MakeProp(54, 300008, SaveTypeEnum.Reset).SetState(PropStateEnum.Open);
Check("EntityProp.SetState in a Reset group is client-only and leaves the player clean",
    DatabaseHelper.DirtyCount == baseline && !sceneData.ScenePropData[FloorId].ContainsKey(54));

// A monster without a MonsterDrop row still participates in the field and in kill objectives. For example,
// floor 44201001 group 19 uses NPCs 2022011 and 2022061 without any matching row in the 4.8.51 tables.
void AttachManager(string property, object value)
{
    var target = typeof(PlayerInstance).GetProperty(property) ?? throw new MissingMemberException(property);
    target.SetValue(player, value);
}

var inventory = new InventoryManager(player);
var missions = new MissionManager(player);
missions.Data.EnableMissionOverride = true;
AttachManager(nameof(PlayerInstance.InventoryManager), inventory);
AttachManager(nameof(PlayerInstance.MissionManager), missions);
var quests = new QuestManager(player);
AttachManager(nameof(PlayerInstance.QuestManager), quests);
AttachManager(nameof(PlayerInstance.RaidManager), new RaidManager(player));
ServerUtils.InitializeHandlers();
config.ServerOption.EnableQuest = true;
var floorInfo = new FloorInfo { FloorID = FloorId };
scene.FloorInfo = floorInfo;
var guardGroup = new GroupInfo
{
    Id = 56, SaveType = SaveTypeEnum.Permanent, LevelGraph = "Maze_Group_OpenTreasure_WhenMonsterDie.json"
};
floorInfo.Groups[guardGroup.Id] = guardGroup;
const int MainId = 990100, KillId = 990101, OtherId = 990102;
var main = new MainMissionExcel { MainMissionID = MainId };
SubMissionInfo KillObjective(int id, int groupId) => new()
{
    ID = id, MainMissionID = MainId, LevelFloorID = FloorId, FinishType = MissionFinishTypeEnum.KillMonster,
    ParamInt1 = groupId, ParamInt2 = 200001, Progress = 1
};
main.SetMissionInfo(new MissionInfo
{
    MainMissionID = MainId, FinishSubMissionList = [KillId, OtherId],
    SubMissionList = [KillObjective(KillId, guardGroup.Id), KillObjective(OtherId, 99)]
});
GameData.MainMissionData[MainId] = main;
missions.Data.SetMainMissionStatus(MainId, MissionPhaseEnum.Accept);
missions.Data.SetSubMissionStatus(KillId, MissionPhaseEnum.Accept);
missions.Data.SetSubMissionStatus(OtherId, MissionPhaseEnum.Accept);

EntityMonster Monster(GroupInfo group, int monsterId, int instId = 200001) =>
    new(scene, new Position(), new Position(), group.Id, instId, new NPCMonsterDataExcel { ID = monsterId },
        new MonsterInfo { ID = instId, NPCMonsterID = monsterId });
EntityProp Chest(GroupInfo group, int id, PropStateEnum state) =>
    new(scene, new MazePropExcel { ID = 60302, PropType = PropTypeEnum.PROP_TREASURE_CHEST }, group,
        new PropInfo { ID = id, ChestID = 900090, State = state }) { State = state };

const int ListId = 990103, GroupsId = 990104, BattleId = 990105;
void AddObjective(int id, MissionFinishTypeEnum type, int param, int[] targets, int goal)
{
    var sub = new SubMissionInfo
    {
        ID = id, MainMissionID = MainId, LevelFloorID = FloorId, FinishType = type, ParamInt1 = param,
        ParamIntList = [.. targets], Progress = goal
    };
    main.MissionInfo.SubMissionList.Add(sub);
    main.SubMissionIds.Add(id);
    GameData.SubMissionInfoData[id] = new SubMissionData(id)
        { MainMissionId = MainId, MainMissionInfo = main.MissionInfo, SubMissionInfo = sub };
    missions.Data.SetSubMissionStatus(id, MissionPhaseEnum.Accept);
}
AddObjective(ListId, MissionFinishTypeEnum.KillMonsterList, guardGroup.Id, [200001, 200002], 2);
AddObjective(GroupsId, MissionFinishTypeEnum.KillMonsterGroupList, 0, [guardGroup.Id, 57], 2);
AddObjective(BattleId, MissionFinishTypeEnum.KillMonsterInBattle, 305001, [800204001], 1);

void Quest(int id, MissionFinishTypeEnum type, int param, int[] targets, int goal, int floor = 0, int second = 0)
{
    GameData.QuestDataData[id] = new QuestDataExcel
        { QuestID = id, FinishWayID = id, UnlockType = QuestUnlockTypeEnum.AutoUnlock };
    GameData.FinishWayData[id] = new FinishWayExcel
    {
        ID = id, FinishType = type, ParamInt1 = param, ParamInt2 = second, ParamIntList = [.. targets],
        ParamType = targets.Length == 0 ? QuestParaTypeEnum.Equal : QuestParaTypeEnum.ListContain,
        Progress = goal, MazeFloorID = floor
    };
}
scene.GameModeType = GameModeTypeEnum.Maze;
Quest(901, MissionFinishTypeEnum.KillMonsterWithGameMode, 2, [], 2, second: 2022011);
Quest(902, MissionFinishTypeEnum.KillMonsterInGameModeList, 2022011, [2, 8], 1);
Quest(903, MissionFinishTypeEnum.KillMonsterWithGameMode, 8, [], 1, second: 2022011);
Quest(904, MissionFinishTypeEnum.PropStateChangeWithSpecificPropId, 19, [103025], 2, FloorId);
Quest(905, MissionFinishTypeEnum.PropStateChangeWithSpecificPropId, 19, [103025], 2, FloorId + 1);
Quest(906, MissionFinishTypeEnum.PropStateChangeWithSpecificPropId, 13, [105067], 1);

var locked = Chest(guardGroup, 300001, PropStateEnum.ChestLocked);
await scene.AddEntity(locked);
var copy = Monster(guardGroup, 2022011);
copy.IsGmSpawned = true;
await scene.AddEntity(copy);
await copy.Kill();
Check("a GM copy is removed without unlocking the chest, marking the kill or completing the objective",
    !scene.Entities.ContainsKey(copy.EntityId) && locked.State == PropStateEnum.ChestLocked &&
    sceneData.DefeatedMonsters.Count == 0 && missions.GetSubMissionStatus(KillId) == MissionPhaseEnum.Accept);

var guard = Monster(guardGroup, 2022011);
await scene.AddEntity(guard);
var noLoot = await guard.Kill();
Check("a drop-less defeat removes the monster and opens its guarded treasure",
    noLoot.Count == 0 && !guard.IsAlive && !scene.Entities.ContainsKey(guard.EntityId) &&
    locked.State == PropStateEnum.ChestClosed && scene.MonsterStaysDefeated(guardGroup, guard.Info));
Check("the matching kill objective finishes without consuming the same instance number in another group",
    missions.GetSubMissionStatus(KillId) == MissionPhaseEnum.Finish &&
    missions.GetSubMissionStatus(OtherId) == MissionPhaseEnum.Accept);

await guard.Kill();
Check("one matching kill increments list and group objectives once despite a GM copy and a replay",
    missions.GetMissionProgress(ListId) == 1 && missions.GetMissionProgress(GroupsId) == 1);
Check("kill quests match the NPC id and the exact or listed game mode",
    quests.GetQuestProgress(901) == 1 && quests.GetQuestStatus(902) == QuestStatus.QuestFinish &&
    quests.GetQuestProgress(903) == 0);

const int Material = 900001;
GameData.ItemConfigData[Material] = new ItemConfigExcel
    { ID = Material, ItemMainType = ItemMainTypeEnum.Material, PileLimit = 9999 };
var ordinary = new GroupInfo { Id = 57 };
floorInfo.Groups[ordinary.Id] = ordinary;
var enemy = Monster(ordinary, 900011);
var drop = new MonsterDropExcel
{
    MonsterTemplateID = enemy.MonsterData.ID, WorldLevel = player.Data.WorldLevel,
    DropItemList = [new MonsterDropItem { ItemID = Material, MinCount = 1, MaxCount = 1 }]
};
GameData.MonsterDropData[drop.GetId()] = drop;
await scene.AddEntity(enemy);
var firstDrop = await enemy.Kill();
var firstCount = inventory.GetRemovableCount(Material);
var replay = await enemy.Kill();
Check("replaying a defeated entity cannot pay the drop a second time",
    firstDrop.Count == 1 && firstCount > 0 && replay.Count == 0 && inventory.GetRemovableCount(Material) == firstCount);
var farm = Monster(ordinary, 900011, 200002);
await scene.AddEntity(farm);
await farm.Kill(removeFromScene: false);
await farm.Kill(removeFromScene: false);
Check("a repeatable farm source survives and rewards subsequent battles without a defeat record",
    farm.IsAlive && scene.Entities.ContainsKey(farm.EntityId) && !scene.MonsterStaysDefeated(ordinary, farm.Info) &&
    inventory.GetRemovableCount(Material) == 3 * firstCount);

Check("a different group with the same instance id advances only the group-list objective",
    missions.GetMissionProgress(ListId) == 1 && missions.GetSubMissionStatus(GroupsId) == MissionPhaseEnum.Finish);
var secondTarget = Monster(guardGroup, 2022011, 200002);
await scene.AddEntity(secondTarget);
await secondTarget.Kill();
Check("listed objectives finish at their thresholds and mode quests track only their NPC",
    missions.GetSubMissionStatus(ListId) == MissionPhaseEnum.Finish && quests.GetQuestStatus(901) == QuestStatus.QuestFinish);

var stage = new StageConfigExcel { StageID = 3050010, MonsterList = [new StageMonsterList { Monster0 = 800204001 }] };
GameData.PlaneEventData[3050010] = new PlaneEventExcel { EventID = 305001, StageID = stage.StageID };
var battle = new BattleInstance(player, new LineupInfo(), new List<StageConfigExcel> { stage })
    { BattleEndStatus = BattleEndStatus.BattleEndLose };
await missions.HandleFinishType(MissionFinishTypeEnum.KillMonsterInBattle, battle);
battle.BattleEndStatus = BattleEndStatus.BattleEndWin;
stage.MonsterList[0].Monster0 = 800204002;
await missions.HandleFinishType(MissionFinishTypeEnum.KillMonsterInBattle, battle);
Check("losing or defeating a different battle monster cannot satisfy the authored target",
    missions.GetSubMissionStatus(BattleId) == MissionPhaseEnum.Accept);
stage.MonsterList[0].Monster0 = 800204001;
const int StageObjective = 990106;
AddObjective(StageObjective, MissionFinishTypeEnum.StageWin, 305001, [], 1);
battle.ActivityLineupOverride = [];
await missions.OnBattleFinish(battle, new March7thHoney.Proto.PVEBattleResultCsReq
    { EndStatus = BattleEndStatus.BattleEndWin, StageId = (uint)stage.StageID });
Check("a battle with an activity-owned lineup cannot finish a story stage or its kill objective",
    missions.GetSubMissionStatus(StageObjective) == MissionPhaseEnum.Accept &&
    missions.GetSubMissionStatus(BattleId) == MissionPhaseEnum.Accept);
battle.ActivityLineupOverride = null;
await missions.HandleFinishType(MissionFinishTypeEnum.KillMonsterInBattle, battle);
Check("a win against the event's configured battle monster satisfies the objective",
    missions.GetSubMissionStatus(BattleId) == MissionPhaseEnum.Finish);

// Floor 20311001 group 433 has a jigsaw board and a hidden chest. Replaying the board and a graph reveal
// after the reward has been taken must leave the saved ChestUsed state and the item count alone.
const int ChestItem = 900002;
GameData.ItemConfigData[ChestItem] = new ItemConfigExcel
    { ID = ChestItem, ItemMainType = ItemMainTypeEnum.Mission, PileLimit = 99 };
GameData.PlaneEventData[900090 * 10] = new PlaneEventExcel { EventID = 900090, Reward = 900091 };
GameData.RewardDataData[900091] = new RewardDataExcel { RewardID = 900091, ItemID_1 = ChestItem, Count_1 = 1 };
void Interact(int id, PropStateEnum source, PropStateEnum target) =>
    GameData.InteractConfigData[id] = new InteractConfigExcel { InteractID = id, SrcState = source, TargetState = target };
Interact(1100, PropStateEnum.Open, PropStateEnum.Closed);
Interact(1010, PropStateEnum.Closed, PropStateEnum.Open);
Interact(112131, PropStateEnum.ChestClosed, PropStateEnum.ChestUsed);
Interact(120120, PropStateEnum.Hidden, PropStateEnum.ChestClosed);
var puzzle = new GroupInfo { Id = 58, SaveType = SaveTypeEnum.Permanent };
floorInfo.Groups[puzzle.Id] = puzzle;
var board = new EntityProp(scene, new MazePropExcel { ID = 103012, PropType = PropTypeEnum.PROP_MAZE_JIGSAW },
    puzzle, new PropInfo { ID = 300001 }) { State = PropStateEnum.Open };
var prize = Chest(puzzle, 300006, PropStateEnum.Hidden);
await scene.AddEntity(board);
await scene.AddEntity(prize);
await scene.InteractProp(board.EntityId, 1100);
Check("solving a jigsaw reveals its hidden chest", prize.State == PropStateEnum.ChestClosed);
await scene.InteractProp(prize.EntityId, 112131);
Check("a chest grants its quest item on the first opening",
    prize.State == PropStateEnum.ChestUsed && inventory.GetRemovableCount(ChestItem) == 1);
await scene.InteractProp(board.EntityId, 1010);
await scene.InteractProp(board.EntityId, 1100);
await scene.InteractProp(prize.EntityId, 112131);
Check("replaying a jigsaw cannot grant another quest item", prize.State == PropStateEnum.ChestUsed &&
    inventory.GetRemovableCount(ChestItem) == 1);
board.PropInfo.InteractLinks.Add(new PropInteractLink
    { GroupId = puzzle.Id, InstId = prize.InstId, InteractId = 120120 });
var linked = await scene.ApplyPropInteractFanOut(board);
Check("a graph reveal leaves claimed treasure alone", linked.Count == 0 && prize.State == PropStateEnum.ChestUsed);

// EventOpen equals 19. The target is the MazeProp ID, independent of its instance ID.
scene.IsLoaded = true;
Interact(118191, PropStateEnum.EventClose, PropStateEnum.EventOpen);
var bird = new EntityProp(scene, new MazePropExcel { ID = 103025, PropType = PropTypeEnum.PROP_LIGHT },
    puzzle, new PropInfo { ID = 300010, PropID = 103025 }) { State = PropStateEnum.EventClose };
await scene.AddEntity(bird);
await scene.InteractProp(bird.EntityId, 118191);
await scene.InteractProp(bird.EntityId, 118191);
await bird.SetState(PropStateEnum.EventOpen, true);
Check("only a real state transition on the configured floor counts for prop collection",
    quests.GetQuestProgress(904) == 1 && quests.GetQuestProgress(905) == 0 && quests.GetQuestProgress(906) == 0);
var otherBird = new EntityProp(scene, bird.Excel, puzzle, new PropInfo { ID = 300011, PropID = 103025 })
    { State = PropStateEnum.EventClose };
await scene.AddEntity(otherBird);
await scene.InteractProp(otherBird.EntityId, 118191);
Check("collecting another matching prop finishes the quest", quests.GetQuestStatus(904) == QuestStatus.QuestFinish);
var animal = new EntityProp(scene, new MazePropExcel { ID = 105067, PropType = PropTypeEnum.PROP_ORDINARY },
    puzzle, new PropInfo { ID = 300012, PropID = 105067 }) { State = PropStateEnum.ChestClosed };
await scene.AddEntity(animal);
await scene.InteractProp(animal.EntityId, 112131);
Check("a non-treasure prop reaching ChestUsed also counts when the quest names it",
    quests.GetQuestStatus(906) == QuestStatus.QuestFinish);

// Periodic flush: only dirty uids are written, so the prop states must be in the database afterwards.
DatabaseHelper.ClearDirty(Uid);
player.SetScenePropData(FloorId, 55, 300009, PropStateEnum.CheckPointEnable);
DatabaseHelper.Instance!.SaveDatabase();
Check("the periodic flush consumed the dirty flag", DatabaseHelper.DirtyCount == baseline);
using (var db = new SqliteConnection($"Data Source={Path.Combine(scratch, "regression.db")}"))
{
    db.Open();
    var saved = EntityStores.Map[typeof(SceneData)].LoadAll(db).OfType<SceneData>().SingleOrDefault(x => x.Uid == Uid);
    Check("the saved scene keeps permanent defeats and never records farm sources or GM copies",
        saved?.DefeatedMonsters.Count == 3 && saved.DefeatedMonsters.Any(row =>
            row.GroupId == guardGroup.Id && row.InstId == guard.InstId && row.Permanent));
    PropStateEnum? Saved(int groupId, int propId) =>
        saved != null && saved.ScenePropData.TryGetValue(FloorId, out var floor) &&
        floor.TryGetValue(groupId, out var group)
            ? group.SingleOrDefault(x => x.PropId == propId)?.State
            : null;
    Check("the saved scene keeps both the unlocked chest and the looted puzzle chest",
        Saved(guardGroup.Id, locked.InstId) == PropStateEnum.ChestClosed &&
        Saved(puzzle.Id, prize.InstId) == PropStateEnum.ChestUsed);
    Check("the flushed row carries the prop states",
        Saved(51, 300005) == PropStateEnum.Closed && Saved(55, 300009) == PropStateEnum.CheckPointEnable);
}

// Bubble bridges: taking a rotator back returns the charge its deploy spent. The component keeps this in memory.
var region = new March7thHoney.GameServer.Game.Scene.Component.RotatableRegionSceneComponent(null!);
var full = region.Energy;
Check("a deploy spends one charge", region.Deploy(4, 300001) && region.Energy == full - 1);
Check("taking the rotator back returns the charge", region.Remove(4, 300001) && region.Energy == full);
Check("a rotator that is not deployed cannot be taken back", !region.Remove(4, 300001) && region.Energy == full);

Console.WriteLine($"Scene prop dirty regression checks: {checks}, failures: {failures.Count}");
foreach (var failure in failures) Console.WriteLine($"  FAIL {failure}");
try { Directory.Delete(scratch, true); } catch (IOException) { }
return failures.Count == 0 ? 0 : 1;
