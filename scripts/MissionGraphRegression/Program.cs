using March7thHoney.Data.Config;
using March7thHoney.Data.Config.Scene;
using March7thHoney.Data.Config.Task;
using March7thHoney.Data.Excel;
using March7thHoney.Database.Player;
using March7thHoney.Enums.Avatar;
using March7thHoney.Enums.Scene;
using March7thHoney.Enums.Task;
using March7thHoney.GameServer.Game.Mission;
using March7thHoney.GameServer.Game.LevelTasks;
using March7thHoney.GameServer.Game.Player;
using March7thHoney.GameServer.Game.Scene;
using March7thHoney.GameServer.Game.Scene.Entity;
using Gender = March7thHoney.Proto.Gender;
using MissionStatus = March7thHoney.Proto.MissionStatus;
using MissionSync = March7thHoney.Proto.MissionSync;
using SubMissionData = March7thHoney.Data.Excel.SubMissionData;

// Resource-free regression for mission level graphs that change prop state.
// The graph objects and the scene entity are built directly; no private resources, network or client are used.

var failures = new List<string>();
var checks = 0;
void Check(string name, bool pass)
{
    checks++;
    Console.WriteLine($"{(pass ? "PASS" : "FAIL")} {name}");
    if (!pass) failures.Add(name);
}

// The official 4.8 server only lists a step for the client to reset when its main starts there.
var openingSync = new MissionSync();
MissionSyncBuilder.NoteAcceptedSub(openingSync, 200010601, opensMain: true);
Check("a main that starts lists its opening step for the client to reset",
    openingSync.LEBFLAKCJCM.SequenceEqual(new[] { 200010601u }) &&
    openingSync.MissionList.Single().Status == MissionStatus.MissionDoing);
var followingSync = new MissionSync();
MissionSyncBuilder.NoteAcceptedSub(followingSync, 200010603);
Check("a step that follows another opens without being reset in the client",
    followingSync.LEBFLAKCJCM.Count == 0 &&
    followingSync.MissionList.Single().Status == MissionStatus.MissionDoing);

static DynamicFloat Constant(int value) => new()
{
    FixedValue = new FixedValueInfo<int> { Value = value }
};

var player = new PlayerInstance(new PlayerData { Uid = 910001 }) { Uid = 910001 };
var plane = new MazePlaneExcel { PlaneID = 998, StartFloorID = 9981 };
var scene = new SceneInstance(player, plane, 9981, 1);
typeof(PlayerInstance).GetProperty(nameof(PlayerInstance.SceneInstance))!.SetValue(player, scene);

var group = new GroupInfo { Id = 51, SaveType = SaveTypeEnum.Reset };
var propInfo = new PropInfo { ID = 300005, PropID = 300005 };
var excel = new MazePropExcel { ID = 300005 };
var prop = new EntityProp(scene, excel, group, propInfo)
{
    GroupId = 51,
    InstId = 300005,
    State = PropStateEnum.Closed
};
scene.Entities[1] = prop;

var task = new PropStateExecute
{
    Type = "RPG.GameCore.PropStateExecute",
    State = PropStateEnum.Open,
    TargetType = new TargetFetchAdvPropEx
    {
        Type = "RPG.GameCore.TargetFetchAdvPropEx",
        FetchType = TargetFetchAdvPropFetchTypeEnum.SinglePropByPropID,
        SinglePropID = new FetchAdvPropData
        {
            GroupID = Constant(51),
            ID = Constant(300005)
        }
    }
};

var levelTask = new LevelTask(player);
await levelTask.PropStateExecute(task, new SubMissionData(0));
Check("PropStateExecute applies the requested state to the resolved prop", prop.State == PropStateEnum.Open);

prop.State = PropStateEnum.Closed;
var missing = new PropStateExecute
{
    Type = "RPG.GameCore.PropStateExecute",
    State = PropStateEnum.Open,
    TargetType = new TargetFetchAdvPropEx
    {
        Type = "RPG.GameCore.TargetFetchAdvPropEx",
        FetchType = TargetFetchAdvPropFetchTypeEnum.SinglePropByPropID,
        SinglePropID = new FetchAdvPropData
        {
            GroupID = Constant(51),
            ID = Constant(999999)
        }
    }
};
await levelTask.PropStateExecute(missing, new SubMissionData(0));
Check("an unknown prop leaves the state unchanged", prop.State == PropStateEnum.Closed);

// A PropSetupUITrigger's ButtonCallback is the player's press. The server dispatches it early, at mission
// accept, so a PropStateExecute inside it must leave the prop for the real interaction.
prop.State = PropStateEnum.Closed;
var uiTrigger = new PropSetupUITrigger
{
    Type = "RPG.GameCore.PropSetupUITrigger",
    ButtonCallback = [task]
};
await levelTask.TriggerInitAct(new LevelInitSequeceConfigInfo { TaskList = [uiTrigger] },
    new SubMissionData(0));
Check("a ButtonCallback PropStateExecute dispatched at accept leaves the prop state unchanged",
    prop.State == PropStateEnum.Closed);

await levelTask.TriggerInitAct(new LevelInitSequeceConfigInfo { TaskList = [task] },
    new SubMissionData(0));
Check("a PropStateExecute in the graph's own task list still applies after a button dispatch",
    prop.State == PropStateEnum.Open);

// The first task yields in a client-owned callback. The ordinary graph task after that callback
// must see the restored dispatch scope and must not run until the callback has returned.
player.Data.CurrentGender = Gender.Man;
var probe = new PausableLevelTask(player);
var pause = new UnknownTaskConfigInfo { Type = "RPG.GameCore.PauseUntilReleased" };
var predicate = new PredicateTaskList
{
    Type = "RPG.GameCore.PredicateTaskList",
    Predicate = new ByHeroGender
    {
        Type = "RPG.GameCore.ByHeroGender",
        Gender = GenderTypeEnum.GENDER_MAN
    },
    SuccessTaskList = [pause, task]
};
var button = new PropSetupUITrigger
{
    Type = "RPG.GameCore.PropSetupUITrigger",
    ButtonCallback = [predicate]
};
var afterButton = new UnknownTaskConfigInfo { Type = "RPG.GameCore.ObserveAfterButton" };
prop.State = PropStateEnum.Closed;
probe.ObservedProp = prop;
var dispatch = probe.TriggerStartAct(new LevelStartSequeceConfigInfo { TaskList = [button, afterButton, task] },
    new SubMissionData(1)).AsTask();
Check("the start sequence waits for the selected predicate branch and its button callback",
    probe.Started && !dispatch.IsCompleted && probe.StateAfterButton == null && prop.State == PropStateEnum.Closed);
probe.Release.TrySetResult();
await dispatch.WaitAsync(TimeSpan.FromSeconds(5));
Check("the button keeps its client-only scope after the asynchronous task",
    probe.StateAfterButton == PropStateEnum.Closed);
Check("the graph resumes after the asynchronous callback and applies its own state",
    prop.State == PropStateEnum.Open);

Console.WriteLine($"Mission graph regression checks: {checks}, failures: {failures.Count}");
return failures.Count == 0 ? 0 : 1;

sealed class PausableLevelTask(PlayerInstance player) : LevelTask(player)
{
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool Started { get; private set; }
    public EntityProp? ObservedProp { get; set; }
    public PropStateEnum? StateAfterButton { get; private set; }

    public async ValueTask<object?> PauseUntilReleased(TaskConfigInfo act, SubMissionData subMission,
        GroupInfo? group = null)
    {
        Started = true;
        await Release.Task;
        return null;
    }

    public ValueTask<object?> ObserveAfterButton(TaskConfigInfo act, SubMissionData subMission, GroupInfo? group = null)
    {
        StateAfterButton = ObservedProp?.State;
        return ValueTask.FromResult<object?>(null);
    }
}
