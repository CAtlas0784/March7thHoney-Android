using Newtonsoft.Json;

namespace March7thHoney.Data.Custom;

/// <summary>
///     The relics /build equips, by avatar path. Config/Custom/RelicBuild.json is derived from the client tables
///     AvatarRelicRecommend and AvatarRelicRecommendLD: the first recommended sets, the recommended main affixes, then the
///     recommended sub affixes, filled up to four by RelicSubAffixAvatarValue. Resource.bin has neither the recommended
///     sub affixes nor the LD table, so the result is shipped instead of being worked out at run time.
/// </summary>
public class RelicBuildConfig
{
    [JsonProperty("Avatars")] public Dictionary<int, List<RelicBuildPiece>> Avatars { get; set; } = [];
}

public class RelicBuildPiece
{
    [JsonProperty("RelicID")] public int RelicId { get; set; }
    [JsonProperty("MainAffixID")] public int MainAffixId { get; set; }

    /// <summary>Sub affix id to its number of rolls; every roll has the highest quality.</summary>
    [JsonProperty("SubAffixes")] public Dictionary<int, int> SubAffixes { get; set; } = [];
}
