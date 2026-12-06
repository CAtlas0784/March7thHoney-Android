using System.Collections.Concurrent;
using MemoryPack;
using March7thHoney.Proto;

namespace March7thHoney.Database.Quests;

[DbTable("quest_data")]
public class QuestData : BaseDatabaseDataHelper
{
    // Game threads mutate this without the per-uid lock the save thread holds while serializing. A plain
    // Dictionary corrupted under that race and persisted duplicate keys, which then failed every boot
    // ("An item with the same key has already been added"). The serialized format is the same as Dictionary's,
    // and MemoryPack's ConcurrentDictionary formatter keeps the first entry of a duplicate key instead of throwing.
    public ConcurrentDictionary<int, QuestInfo> Quests { get; set; } = new();
}

[MemoryPackable]
public partial class QuestInfo
{
    public int QuestId { get; set; }
    public QuestStatus QuestStatus { get; set; }
    public int Progress { get; set; }
    public long FinishTime { get; set; }

    public Quest ToProto()
    {
        return new Quest
        {
            Id = (uint)QuestId,
            Status = QuestStatus,
            Progress = (uint)Progress,
            FinishTime = FinishTime
        };
    }
}
