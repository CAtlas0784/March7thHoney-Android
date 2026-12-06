using March7thHoney.Database.Account;
using Microsoft.AspNetCore.Http;
using static March7thHoney.WebServer.Http.WebResults;
using RiskIndex = March7thHoney.Database.Account.AccountRiskHelper.ClusterIndex;
using Evaluation = March7thHoney.Database.Account.AccountRiskHelper.RiskEvaluation;

namespace March7thHoney.WebServer.Controllers;

public static partial class AdminRoutes
{
    private static string? ReviewGroupKey(Evaluation e)
    {
        if (e.ManualState == AccountRiskData.StateWhitelisted) return null;
        if (e.EvidenceStage is "repeated" or "handover" && e.PreparationDeviceKey != null)
            return e.PreparationDeviceKey;
        return e.BatchRestricted || e.ManualState == AccountRiskData.StateWatched ? $"uid:{e.Uid}" : null;
    }

    private static RiskReviewGroup SummarizeGroup(string key, List<Evaluation> members, RiskIndex index)
    {
        var category = members.Any(e => e.EvidenceStage == "handover") ? "handover"
            : members.Any(e => e.EvidenceStage == "repeated") ? "repeated"
            : members.Any(e => e.BatchRestricted) ? "restricted" : "watch";
        var label = index.ReadableDeviceByKey.GetValueOrDefault(key) ??
            (key.StartsWith("uid:", StringComparison.Ordinal) ? $"UID {members[0].Uid}" : key);
        return new RiskReviewGroup(key, label, category, members.Count, members.Max(e => e.Score),
            members.Max(e => index.AccountsByUid[e.Uid].CreatedAt));
    }

    private static IResult GetRiskGroupDirectory()
    {
        var index = AccountRiskHelper.BuildClusterIndex(GetAllAccounts());
        var groups = new List<RiskReviewGroup>();
        var evaluations = index.AccountsByUid.Values.Select(a => AccountRiskHelper.EvaluateAccount(a, index));
        foreach (var group in evaluations.GroupBy(ReviewGroupKey))
            if (group.Key is { } key)
                groups.Add(SummarizeGroup(key, group.ToList(), index));
        groups = groups.OrderByDescending(g => g.max_score).ThenByDescending(g => g.latest_registration)
            .ThenBy(g => g.key, StringComparer.Ordinal).ToList();
        return Success(new RiskGroupDirectory(BuildRiskPolicyDto(), groups));
    }

    private static IResult GetRiskGroupDetail(string? key)
    {
        var index = AccountRiskHelper.BuildClusterIndex(GetAllAccounts());
        List<AccountData> candidates = [];
        if (key != null && index.ByDeviceKey.TryGetValue(key, out var peers))
            candidates = peers;
        else if (key?.StartsWith("uid:", StringComparison.Ordinal) == true &&
                 int.TryParse(key.AsSpan(4), out var uid) && index.AccountsByUid.TryGetValue(uid, out var account))
            candidates = [account];

        var members = candidates.Select(a => AccountRiskHelper.EvaluateAccount(a, index))
            .Where(e => ReviewGroupKey(e) == key)
            .OrderByDescending(e => e.Score).ThenBy(e => e.Uid).ToList();
        if (key == null || members.Count == 0)
            return Error("Review group no longer exists", statusCode: StatusCodes.Status404NotFound);

        var group = SummarizeGroup(key, members, index);
        var nodes = members.Select(e => new RiskGraphNode(e.Uid, e.Score, e.EvidenceStage)).ToList();
        var sources = new List<RiskGroupSource>();
        if (index.ByDeviceKey.ContainsKey(key))
            sources.Add(new("device", group.label, members.Select(e => e.Uid).ToList()));
        foreach (var stage in members.GroupBy(e => e.EvidenceStage is "repeated" or "handover"
                     ? e.EvidenceStage : e.BatchRestricted ? "restricted" : "watch"))
            sources.Add(new(stage.Key, "", stage.Select(e => e.Uid).ToList()));

        // Only the selected members may contribute shared attributes or appear at the end of an edge.
        var scoped = AccountRiskHelper.BuildClusterIndex(members.Select(e => index.AccountsByUid[e.Uid]));
        foreach (var cluster in AccountRiskHelper.BuildClusters(scoped, members.ToDictionary(e => e.Uid)))
        {
            if (cluster.IdentityKey == key) continue;
            sources.Add(new(cluster.Kind, cluster.RawValue.Length > 0 ? cluster.RawValue : cluster.IdentityKey, cluster.Uids));
        }
        return Success(new RiskGroupDetail(group, nodes, sources));
    }
}
