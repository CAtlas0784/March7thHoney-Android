using System.Collections.Concurrent;
using MemoryPack;
using March7thHoney.Enums.Mission;
using March7thHoney.Util;

namespace March7thHoney.Database.Quests;

[DbTable("Mission")]
public class MissionData : BaseDatabaseDataHelper
{
    public Dictionary<int, Dictionary<int, MissionInfo>> MissionInfo { get; set; } =
        []; // Dictionary<MissionId, Dictionary<SubMissionId, MissionInfo>> // seems like main missionId is not used

    public Dictionary<int, MissionPhaseEnum> MainMissionInfo { get; set; } =
        []; // Dictionary<MissionId, MissionPhaseEnum>

    public List<int> FinishedSubMissionIds { get; set; } = [];

    public List<int> RunningSubMissionIds { get; set; } = [];

    public List<int> FinishedMainMissionIds { get; set; } = [];

    public List<int> RunningMainMissionIds { get; set; } = [];

    /// <summary>
    ///     Mains whose story chain has queued them but whose level gate has not opened yet.
    ///     Existing rows leave this empty.
    /// </summary>
    public List<int> PreparedMainMissionIds { get; set; } = [];

    // The save thread serializes these while game threads update them, without a shared lock. Enumerating a plain
    // Dictionary under that race can throw or persist a duplicate key, and a duplicate key fails the next boot.
    // MemoryPack writes ConcurrentDictionary in Dictionary's format, and reading keeps the first of a duplicate
    // key instead of throwing, so existing rows load unchanged.
    public ConcurrentDictionary<int, int> SubMissionProgressDict { get; set; } = new();

    public ConcurrentDictionary<int, List<MissionCustomValueRecord>> MainMissionCustomValues { get; set; } = new();

    public int TrackingMainMissionId { get; set; }

    /// <summary>
    ///     Per-player override of ServerOption.EnableMission; null means "follow the server config".
    ///     /mission start sets it so a single player can play the story on a server that otherwise runs
    ///     with the mission system off.
    /// </summary>
    public bool? EnableMissionOverride { get; set; }

    // Tutorials auto-finished by the old skip path already paid their rewards. Replaying their
    // actual gameplay must not pay those main/sub rewards again. Existing rows default to empty.
    public List<int> ReplayedRogueTutorialRewardIds { get; set; } = [];

    public List<int> CancelledSubMissionIds { get; set; } = [];

    /// <summary>
    ///     Sub-missions whose SubRewardID items were credited in the current run, by the sub's own completion or by the
    ///     main's SubRewardList. A main pays an entry only while its sub is absent here, so the same items are never
    ///     credited twice. Existing rows default to empty and are not backfilled: Finish does not prove a payout.
    /// </summary>
    public List<int> PaidSubRewardIds { get; set; } = [];

    private static readonly object PaidSubRewardLock = new();

    /// <summary>Marks the sub paid; false when it already was, so a concurrent payout credits nothing.</summary>
    public bool TryClaimPaidSubReward(int subMissionId)
    {
        lock (PaidSubRewardLock)
        {
            PaidSubRewardIds ??= [];
            if (PaidSubRewardIds.Contains(subMissionId)) return false;
            PaidSubRewardIds.Add(subMissionId);
            return true;
        }
    }

    public void ReleasePaidSubReward(int subMissionId)
    {
        lock (PaidSubRewardLock) PaidSubRewardIds?.Remove(subMissionId);
    }

    public bool IsSubRewardPaid(int subMissionId)
    {
        lock (PaidSubRewardLock) return PaidSubRewardIds?.Contains(subMissionId) == true;
    }

    /// <summary>Forgets the payouts of a run that is being reset; true when anything was removed.</summary>
    public bool ClearPaidSubRewards(IEnumerable<int> subMissionIds)
    {
        lock (PaidSubRewardLock)
        {
            if (PaidSubRewardIds == null) return false;
            var removed = false;
            foreach (var id in subMissionIds) removed |= PaidSubRewardIds.Remove(id);
            return removed;
        }
    }

    /// <summary>Whether the mission system is live for this player. Get-only, so it is not a DB column.</summary>
    public bool MissionEnabled => EnableMissionOverride ?? ConfigManager.Config.ServerOption.EnableMission;

    public MissionPhaseEnum GetMainMissionStatus(int missionId)
    {
        if (FinishedMainMissionIds.Contains(missionId)) return MissionPhaseEnum.Finish;
        if (RunningMainMissionIds.Contains(missionId)) return MissionPhaseEnum.Accept;
        if (PreparedMainMissionIds?.Contains(missionId) == true) return MissionPhaseEnum.Prepared;
        return MissionPhaseEnum.None;
    }

    public MissionPhaseEnum GetSubMissionStatus(int missionId)
    {
        if (FinishedSubMissionIds.Contains(missionId)) return MissionPhaseEnum.Finish;
        if (RunningSubMissionIds.Contains(missionId)) return MissionPhaseEnum.Accept;
        if (CancelledSubMissionIds?.Contains(missionId) == true) return MissionPhaseEnum.Cancel;
        return MissionPhaseEnum.None;
    }

    public void SetMainMissionStatus(int missionId, MissionPhaseEnum phase)
    {
        PreparedMainMissionIds ??= [];
        if (phase == MissionPhaseEnum.Finish)
        {
            FinishedMainMissionIds.SafeAdd(missionId);
            RunningMainMissionIds.Remove(missionId);
            PreparedMainMissionIds.Remove(missionId);
        }
        else if (phase == MissionPhaseEnum.Accept)
        {
            FinishedMainMissionIds.Remove(missionId);
            RunningMainMissionIds.SafeAdd(missionId);
            PreparedMainMissionIds.Remove(missionId);
        }
        else if (phase == MissionPhaseEnum.Prepared)
        {
            FinishedMainMissionIds.Remove(missionId);
            RunningMainMissionIds.Remove(missionId);
            PreparedMainMissionIds.SafeAdd(missionId);
        }
        else
        {
            FinishedMainMissionIds.Remove(missionId);
            RunningMainMissionIds.Remove(missionId);
            PreparedMainMissionIds.Remove(missionId);
        }
    }

    public void SetSubMissionStatus(int missionId, MissionPhaseEnum phase)
    {
        CancelledSubMissionIds ??= [];
        if (phase == MissionPhaseEnum.Finish)
        {
            FinishedSubMissionIds.SafeAdd(missionId);
            RunningSubMissionIds.Remove(missionId);
            CancelledSubMissionIds.Remove(missionId);
        }
        else if (phase == MissionPhaseEnum.Accept)
        {
            FinishedSubMissionIds.Remove(missionId);
            RunningSubMissionIds.SafeAdd(missionId);
            CancelledSubMissionIds.Remove(missionId);
        }
        else if (phase == MissionPhaseEnum.Cancel)
        {
            FinishedSubMissionIds.Remove(missionId);
            RunningSubMissionIds.Remove(missionId);
            CancelledSubMissionIds.SafeAdd(missionId);
        }
        else
        {
            FinishedSubMissionIds.Remove(missionId);
            RunningSubMissionIds.Remove(missionId);
            CancelledSubMissionIds.Remove(missionId);
        }
    }

    public void MoveFromOld()
    {
        foreach (var main in MissionInfo)
        foreach (var sub in main.Value)
            if (sub.Value.Status == MissionPhaseEnum.Finish)
                FinishedSubMissionIds.SafeAdd(sub.Key);
            else if (sub.Value.Status == MissionPhaseEnum.Accept) RunningSubMissionIds.SafeAdd(sub.Key);

        MissionInfo.Clear();

        foreach (var main in MainMissionInfo)
            if (main.Value == MissionPhaseEnum.Finish)
                FinishedMainMissionIds.SafeAdd(main.Key);
            else if (main.Value == MissionPhaseEnum.Accept) RunningMainMissionIds.SafeAdd(main.Key);

        MainMissionInfo.Clear();
    }
}

[MemoryPackable]
public partial class MissionInfo
{
    public int MissionId { get; set; }
    public MissionPhaseEnum Status { get; set; }
}

[MemoryPackable]
public partial class MissionCustomValueRecord
{
    public uint Index { get; set; }
    public uint CustomValue { get; set; }
    public string Key { get; set; } = "";
}
