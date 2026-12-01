using March7thHoney.Data.Config.Scene;
using March7thHoney.Data.Excel;
using March7thHoney.Database;
using March7thHoney.Database.Generated;
using March7thHoney.Database.Scene;
using March7thHoney.Enums.Scene;
using March7thHoney.GameServer.Game.Player;
using March7thHoney.GameServer.Game.Scene;
using March7thHoney.GameServer.Game.Scene.Entity;
using March7thHoney.Internationalization;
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

// Periodic flush: only dirty uids are written, so the prop states must be in the database afterwards.
DatabaseHelper.ClearDirty(Uid);
player.SetScenePropData(FloorId, 55, 300009, PropStateEnum.CheckPointEnable);
DatabaseHelper.Instance!.SaveDatabase();
Check("the periodic flush consumed the dirty flag", DatabaseHelper.DirtyCount == baseline);
using (var db = new SqliteConnection($"Data Source={Path.Combine(scratch, "regression.db")}"))
{
    db.Open();
    var saved = EntityStores.Map[typeof(SceneData)].LoadAll(db).OfType<SceneData>().SingleOrDefault(x => x.Uid == Uid);
    PropStateEnum? Saved(int groupId, int propId) =>
        saved != null && saved.ScenePropData.TryGetValue(FloorId, out var floor) &&
        floor.TryGetValue(groupId, out var group)
            ? group.SingleOrDefault(x => x.PropId == propId)?.State
            : null;
    Check("the flushed row carries the prop states",
        Saved(51, 300005) == PropStateEnum.Closed && Saved(55, 300009) == PropStateEnum.CheckPointEnable);
}

Console.WriteLine($"Scene prop dirty regression checks: {checks}, failures: {failures.Count}");
foreach (var failure in failures) Console.WriteLine($"  FAIL {failure}");
try { Directory.Delete(scratch, true); } catch (IOException) { }
return failures.Count == 0 ? 0 : 1;
