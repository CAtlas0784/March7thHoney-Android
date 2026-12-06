using March7thHoney.Data;
using March7thHoney.Enums.Quest;
using March7thHoney.Proto;

namespace March7thHoney.Database.Quests;

/// <summary>
///     Quests every player holds from the start. An auto-unlocked quest that has not moved yet is "doing, progress
///     0" for everyone, so it is implied by the quest table instead of stored per player: storing it cost about
///     4,300 records per player, most of the quest save and the largest share of the server's resident memory.
///     A record is written only once such a quest changes.
/// </summary>
public static class QuestDefaults
{
    /// <summary>QuestData.QuestType of the daily training (每日实训) quests, which only the daily roll hands out.</summary>
    public const int DailyQuestType = 5;

    private static readonly object CacheLock = new();
    private static object? _cachedTable;
    private static int _cachedCount = -1;
    private static HashSet<int> _ids = [];
    private static int[] _orderedIds = [];

    /// <summary>Auto-unlocked, non-daily quest IDs of the loaded quest table, in table order.</summary>
    public static IReadOnlyList<int> AutoAcceptedIds
    {
        get
        {
            Refresh();
            return _orderedIds;
        }
    }

    public static bool IsAutoAccepted(int questId)
    {
        Refresh();
        return _ids.Contains(questId);
    }

    /// <summary>Whether a stored record says nothing beyond what <see cref="IsAutoAccepted" /> already implies.</summary>
    public static bool IsImpliedRecord(QuestInfo info)
    {
        return info is { QuestStatus: QuestStatus.QuestDoing, Progress: 0, FinishTime: 0 } &&
               IsAutoAccepted(info.QuestId);
    }

    /// <summary>
    ///     Drops the stored records that only repeat the implied state. Callers must keep the player offline while it
    ///     runs: a record removed here could otherwise be mutated through a reference the game thread still holds.
    /// </summary>
    /// <returns>The number of records removed.</returns>
    public static int Compact(QuestData data)
    {
        var removed = 0;
        foreach (var pair in data.Quests)
            if (IsImpliedRecord(pair.Value) && data.Quests.TryRemove(pair))
                removed++;
        return removed;
    }

    // The quest table is loaded once at startup (or replaced wholesale by a cache load), so the set is rebuilt only
    // when a different or resized table is seen. Before resources load the table is empty and nothing is implied.
    private static void Refresh()
    {
        var table = GameData.QuestDataData;
        if (ReferenceEquals(table, Volatile.Read(ref _cachedTable)) && table.Count == _cachedCount) return;

        lock (CacheLock)
        {
            if (ReferenceEquals(table, _cachedTable) && table.Count == _cachedCount) return;

            var ordered = table.Values
                .Where(q => q.UnlockType == QuestUnlockTypeEnum.AutoUnlock && q.QuestType != DailyQuestType)
                .Select(q => q.QuestID)
                .ToArray();
            _ids = [.. ordered];
            _orderedIds = ordered;
            _cachedCount = table.Count;
            Volatile.Write(ref _cachedTable, table);
        }
    }
}
