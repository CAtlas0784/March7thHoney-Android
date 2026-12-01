using March7thHoney.Database;
using March7thHoney.Database.Generated;
using March7thHoney.Database.Scene;
using March7thHoney.GameServer.Game.Player;
using March7thHoney.Internationalization;
using March7thHoney.Util;
using Microsoft.Data.Sqlite;

// Teleport-unlock persistence regression: RecordTeleportUnlock writes SceneData.UnlockedTeleportData, so a
// new unlock must flag the owner for the periodic flush. Resource-free: isolated config, temporary SQLite.
var repository = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var scratch = Path.Combine(Path.GetTempPath(), "m7h-teleportunlock-regression-" + Guid.NewGuid().ToString("N"));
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

const int Uid = 72001;
const int FloorId = 20101001;
var player = new PlayerInstance(Uid) { Uid = Uid };
var sceneData = DatabaseHelper.Instance!.GetInstanceOrCreateNew<SceneData>(Uid);
typeof(PlayerInstance).GetProperty(nameof(PlayerInstance.SceneData))!.SetValue(player, sceneData);

DatabaseHelper.ClearDirty(Uid);
var baseline = DatabaseHelper.DirtyCount;

Check("an already-known waypoint leaves the player clean",
    !await player.RecordTeleportUnlock(FloorId, 0, false) && DatabaseHelper.DirtyCount == baseline);

Check("a new unlock is recorded", await player.RecordTeleportUnlock(FloorId, 1001, false));
Check("a new unlock flags the player for the next flush", DatabaseHelper.DirtyCount == baseline + 1);

DatabaseHelper.ClearDirty(Uid);
Check("repeating an unlock reports false and does not flag the player again",
    !await player.RecordTeleportUnlock(FloorId, 1001, false) && DatabaseHelper.DirtyCount == baseline);

Check("a second waypoint on the same floor is new", await player.RecordTeleportUnlock(FloorId, 1002, false));
Check("a second waypoint flags the player again", DatabaseHelper.DirtyCount == baseline + 1);

// The notify=true path must persist as well (the packet itself needs no live session here).
DatabaseHelper.ClearDirty(Uid);
Check("a notified unlock is recorded", await player.RecordTeleportUnlock(FloorId + 1, 2001, true));
Check("a notified unlock flags the player", DatabaseHelper.DirtyCount == baseline + 1);

// Periodic flush: only dirty uids are written, so the unlock must be in the database afterwards.
DatabaseHelper.Instance!.SaveDatabase();
Check("the periodic flush consumed the dirty flag", DatabaseHelper.DirtyCount == baseline);
using (var db = new SqliteConnection($"Data Source={Path.Combine(scratch, "regression.db")}"))
{
    db.Open();
    var saved = EntityStores.Map[typeof(SceneData)].LoadAll(db).OfType<SceneData>().SingleOrDefault(x => x.Uid == Uid);
    Check("the flushed row carries every recorded unlock",
        saved != null &&
        saved.UnlockedTeleportData.TryGetValue(FloorId, out var first) && first.Contains(1001) && first.Contains(1002) &&
        saved.UnlockedTeleportData.TryGetValue(FloorId + 1, out var second) && second.Contains(2001));
}

Console.WriteLine($"TeleportUnlock regression checks: {checks}, failures: {failures.Count}");
foreach (var failure in failures) Console.WriteLine($"  FAIL {failure}");
try { Directory.Delete(scratch, true); } catch (IOException) { }
return failures.Count == 0 ? 0 : 1;
