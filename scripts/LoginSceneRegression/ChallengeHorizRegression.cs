using Google.Protobuf;
using March7thHoney.Data;
using March7thHoney.Data.Custom;
using March7thHoney.Database;
using March7thHoney.Database.ChallengeHoriz;
using March7thHoney.Database.Generated;
using March7thHoney.Enums.Mission;
using March7thHoney.GameServer.Game.Activity.ChallengeHoriz;
using March7thHoney.GameServer.Game.Player;
using March7thHoney.GameServer.Game.Scene.Entity;
using March7thHoney.GameServer.Server.Packet;
using March7thHoney.Kcp;
using March7thHoney.Kcp.KcpSharp;
using March7thHoney.Proto;
using March7thHoney.Util;
using Microsoft.Data.Sqlite;
using Newtonsoft.Json;

internal static class ChallengeHorizRegression
{
    public static async Task Run(string repository, string scratch, KcpConversation peer, Action<string, bool> check,
        Func<Func<Task>, Task<List<(ushort Id, byte[] Body)>>> capture)
    {
        var oldConfig = GameData.ChallengeHorizConfig;
        var oldSchedule = GameData.ActivityConfig;
        var oldQuests = ConfigManager.Config.ServerOption.EnableQuest;
        var player = new PlayerInstance(60822);
        var friend = new PlayerInstance(60823);
        try
        {
            GameData.ChallengeHorizConfig = JsonConvert.DeserializeObject<ChallengeHorizConfig>(
                File.ReadAllText(Path.Combine(repository, "Config/Custom/ChallengeHoriz.json"))) ??
                throw new InvalidDataException("Missing ChallengeHoriz configuration.");
            GameData.ActivityConfig = JsonConvert.DeserializeObject<ActivityConfig>(
                File.ReadAllText(Path.Combine(repository, "Config/Custom/ActivityConfig.json"))) ??
                throw new InvalidDataException("Missing activity schedule.");
            ConfigManager.Config.ServerOption.EnableQuest = true;
            await player.InitializeAsync();
            await friend.InitializeAsync();
            var game = new Journey(player, peer, check, capture);
            await game.Play(friend, scratch);
        }
        finally
        {
            player.Connection = null;
            player.BattleInstance = null;
            GameData.ChallengeHorizConfig = oldConfig;
            GameData.ActivityConfig = oldSchedule;
            ConfigManager.Config.ServerOption.EnableQuest = oldQuests;
        }
    }

    private sealed class Journey(PlayerInstance player, KcpConversation peer, Action<string, bool> check,
        Func<Func<Task>, Task<List<(ushort Id, byte[] Body)>>> capture)
    {
        private readonly ProbeConnection _connection = new(peer) { Player = player };
        private readonly ChallengeHorizManager _manager = player.GetComponent<ChallengeHorizManager>();
        private static ChallengeHorizConfig Config => GameData.ChallengeHorizConfig;
        private ChallengeHorizRunData Run => _manager.Data.Seasons[4001].Run ??
            throw new InvalidOperationException("No active journey.");

        private Task<List<(ushort Id, byte[] Body)>> Request(int command, IMessage? message = null)
        {
            var handler = HandlerManager.GetHandler(command) ?? throw new InvalidOperationException($"Missing handler {command}.");
            return capture(() => handler.OnHandle(_connection, [], message?.ToByteArray() ?? []));
        }

        private async Task<T> Reply<T>(int command, int response, MessageParser<T> parser, IMessage? request = null)
            where T : IMessage<T>
        {
            var frames = await Request(command, request);
            return parser.ParseFrom(frames.Single(frame => frame.Id == response).Body);
        }

        private async Task<SceneMapInfo> Map()
        {
            var response = await Reply(CmdIds.GetSceneMapInfoCsReq, CmdIds.GetSceneMapInfoScRsp, GetSceneMapInfoScRsp.Parser,
                new GetSceneMapInfoCsReq { SceneIdentifiers = { new SceneIdentifier { FloorId = 20581001 } } });
            return response.SceneMapInfo.Single();
        }

        private Task<IAMLEAKDNBJ> Start(uint map, IEnumerable<AvatarIdentifier> squad)
        {
            var request = new LILDLIEEKED { IMNGBHHAKAN = 4001, NECCJMBJNEN = map };
            request.OBGCLMAALOF.AddRange(squad.Select(member => new KOONFJKJBEN { MLFLPFMLKNF = member }));
            return Reply(CmdIds.LILDLIEEKED, CmdIds.IAMLEAKDNBJ, IAMLEAKDNBJ.Parser, request);
        }

        private static NPOEHJHOMMN Plan(int node, IEnumerable<AvatarIdentifier> team)
        {
            var plan = new NPOEHJHOMMN { CDMFHNGEFCN = (uint)node };
            plan.KHBJOAHCCCE.AddRange(team);
            return plan;
        }

        private async Task Choose()
        {
            for (var i = 0; i < 8 && _manager.ToPendingBuffProto() is { } pending; i++)
            {
                var response = await Reply(CmdIds.OMLNAIPAIGA, CmdIds.PJKIBPLJBFP, PJKIBPLJBFP.Parser,
                    new OMLNAIPAIGA { GMIOEGOKAFB = pending.LNFJMBABGGH.First() });
                if (response.JKCOAIGJMMM != 0) throw new InvalidOperationException("The offered blessing was rejected.");
            }
            if (_manager.ToPendingBuffProto() != null) throw new InvalidOperationException("Blessing queue did not drain.");
        }

        private async Task<bool> Enter(int node, IEnumerable<AvatarIdentifier>? team)
        {
            var frames = await Request(CmdIds.OAECEPJIKLB,
                new OAECEPJIKLB { CDMFHNGEFCN = (uint)node, KGOLCEDGCLA = team == null ? null : Plan(node, team) });
            var responseAt = frames.FindIndex(frame => frame.Id == CmdIds.ONNGDFEBMCC);
            var sceneAt = frames.FindIndex(frame => frame.Id == CmdIds.EnterSceneByServerScNotify);
            var response = ONNGDFEBMCC.Parser.ParseFrom(frames[responseAt].Body);
            var challenge = Config.GetChallenge(Run.MapId, node);
            var ok = response.JKCOAIGJMMM == 0 && sceneAt > responseAt && response.AAAHKPNPMIF?.CDMFHNGEFCN == node &&
                     response.AAAHKPNPMIF.DGAJAEMIAAI == challenge?.Id && player.SceneInstance?.FloorId == 30150001 &&
                     player.SceneInstance.Entities.Values.OfType<EntityMonster>()
                         .Any(monster => monster.GroupId == 14 && monster.InstId == 200001);
            check($"Our Wondrous Journey node {node} announces the selected encounter before its scene " +
                  $"(ret={response.JKCOAIGJMMM}, floor={player.SceneInstance?.FloorId})", ok);
            return ok;
        }

        private async Task<SceneBattleInfo?> Attack()
        {
            var scene = player.SceneInstance ?? throw new InvalidOperationException("No journey scene.");
            var monster = scene.Entities.Values.OfType<EntityMonster>().FirstOrDefault(m => m.GroupId == 14);
            if (monster == null || scene.AvatarInfo.Values.FirstOrDefault() is not { } caster)
            {
                check("Our Wondrous Journey has an attackable monster and a caster", false);
                return null;
            }
            var response = await Reply(CmdIds.SceneCastSkillCsReq, CmdIds.SceneCastSkillScRsp, SceneCastSkillScRsp.Parser,
                new SceneCastSkillCsReq
                {
                    CastEntityId = 900, AttackedByEntityId = (uint)caster.EntityId,
                    AssistMonsterEntityIdList = { (uint)monster.EntityId },
                    SkillExtraTags = { SkillExtraTag.SceneCastSkillProjectileHit, SkillExtraTag.SceneCastSkillProjectileLifetimeFinish }
                });
            var challenge = Config.GetChallenge(Run.MapId, Run.CurrentNodeId) ??
                throw new InvalidDataException("Missing journey challenge.");
            var battle = response.BattleInfo;
            check($"Our Wondrous Journey battle {challenge.Id} carries its own stage, roster, targets and buffs",
                battle != null && response.Retcode == 0 && battle.StageId == challenge.EventIdList[0] &&
                battle.BattleAvatarList.Count == Run.CurrentTeam.Count &&
                battle.BattleTargetInfo[5].BattleTargetList_.Select(t => (int)t.Id)
                    .SequenceEqual([challenge.ChallengeTargetId, challenge.ChallengeColorTargetId]) &&
                challenge.BuffIdList.Concat(challenge.DebuffIdList).All(id => battle.BuffList.Any(b => b.Id == id)));
            return battle;
        }

        private async Task<List<(ushort Id, byte[] Body)>> End(SceneBattleInfo battle, bool perfect = true,
            bool stale = false)
        {
            var result = new PVEBattleResultCsReq
            {
                StageId = battle.StageId, BattleId = stale ? battle.BattleId + 1 : battle.BattleId,
                EndStatus = BattleEndStatus.BattleEndWin,
                Stt = new BattleStatistics
                {
                    RoundCnt = perfect ? 1u : 3u, CocoonDeadWave = perfect ? 5u : 3u,
                    ChallengeScore = perfect ? 40000u : 24000u
                }
            };
            var targets = new BattleTargetList();
            foreach (var target in battle.BattleTargetInfo[5].BattleTargetList_)
            {
                var progress = target.Id switch
                {
                    5001 or 5002 => result.Stt.RoundCnt,
                    5003 or 5004 => result.Stt.CocoonDeadWave,
                    5005 => 1u,
                    5006 => perfect ? 1u : 4u,
                    5007 or 5008 => result.Stt.ChallengeScore,
                    _ => throw new InvalidDataException("Unknown journey target.")
                };
                targets.BattleTargetList_.Add(new BattleTarget { Id = target.Id, Progress = progress });
            }
            result.Stt.BattleTargetInfo[5] = targets;
            return await Request(CmdIds.PVEBattleResultCsReq, result);
        }

        private Task<ABPOKALGEBJ> Claim(int line) =>
            Reply(CmdIds.OKGBILEKLBI, CmdIds.ABPOKALGEBJ, ABPOKALGEBJ.Parser,
                new OKGBILEKLBI { IMNGBHHAKAN = 4001, JBFGHGAHEIK = (uint)line });

        private async Task<bool> PlayPath(int[] path, AvatarIdentifier[] members)
        {
            for (var i = 0; i < path.Length; i++)
            {
                var node = path[i];
                await Choose();
                if (i == 3 && members.Length == 8)
                    check("a journey avatar cannot enter a third distinct node",
                        _manager.CheckNodeStart(node, Plan(node, members.Take(4))).Item1 != Retcode.RetSucc);
                var offset = i * 4 % members.Length;
                if (!await Enter(node, members.Skip(offset).Take(4))) return false;
                var fight = await Attack();
                if (fight == null) return false;
                var frames = await End(fight);
                var record = Run.Records.GetValueOrDefault(node);
                check($"Our Wondrous Journey node {node} settles both goals before returning to the map",
                    record is { IsRegularTargetFinished: true, IsColorTargetFinished: true, Lineup.Count: 4 } &&
                    frames.Any(frame => frame.Id == CmdIds.FACOPPPLNFC &&
                        FACOPPPLNFC.Parser.ParseFrom(frame.Body).FOPPJGIPOLF?.ABNAJKNENOJ?.CDMFHNGEFCN == node));
                await Request(CmdIds.EMDFCGCFNAF);
                if (player.SceneInstance?.EntryId != Config.Constants.ReturnEntranceId)
                {
                    check("Our Wondrous Journey returns to the stage's actual entrance", false);
                    return false;
                }
            }
            return true;
        }

        internal async Task Play(PlayerInstance friend, string scratch)
        {
            var missions = player.MissionManager ?? throw new InvalidOperationException("Missing missions.");
            var quests = player.QuestManager ?? throw new InvalidOperationException("Missing quests.");
            var owned = player.AvatarManager ?? throw new InvalidOperationException("Missing avatars.");
            var owner = friend.AvatarManager ?? throw new InvalidOperationException("Missing support owner.");
            var friends = player.FriendManager ?? throw new InvalidOperationException("Missing friend data.");
            var other = friend.FriendManager ?? throw new InvalidOperationException("Missing friend data.");
            player.Data.Level = 50;
            player.Data.WorldLevel = 3;
            var ids = Config.AvatarDuties.Select(row => row.AvatarId)
                .Where(id => id is >= 1001 and < 1300 && GameData.AvatarConfigData.ContainsKey(id))
                .Distinct().Take(24).ToArray();
            foreach (var id in ids)
                if (owned.GetFormalAvatar(id) == null) await owned.AddAvatar(id, false, false);
            var roster = ids.Select(id => new AvatarIdentifier { Id = (uint)id, AvatarType = AvatarType.AvatarFormalType })
                .ToArray();
            var squad = roster.Take(7).Append(
                new AvatarIdentifier { Id = 3711408, AvatarType = AvatarType.AvatarTrialType }).ToArray();
            check("the journey export includes all groups, stages, battle targets and a legal large squad",
                roster.Length == 24 && Config.CurrentGroup?.GroupId == 4001 &&
                Config.Challenges.All(row => row.EventIdList.All(GameData.StageConfigData.ContainsKey) &&
                    row.NpcMonsterIdList.All(GameData.NpcMonsterDataData.ContainsKey) &&
                    Config.GetTarget(row.ChallengeTargetId) != null && Config.GetTarget(row.ChallengeColorTargetId) != null));
            player.Connection = _connection;
            missions.Data.EnableMissionOverride = true;
            missions.Data.SetMainMissionStatus(4020103, MissionPhaseEnum.Finish);
            missions.Data.SetMainMissionStatus(1054804, MissionPhaseEnum.Finish);
            var lockedMap = await Map();
            check("the journey cannot start before Unfold the Old Star Map",
                !lockedMap.MazeGroupList.Any(g => g.GroupId == 235) &&
                (await Start(101, squad)).JKCOAIGJMMM == (uint)Retcode.RetChallengeNotUnlock && !_manager.HasRun);
            await capture(async () => await missions.AcceptMainMission(8050100));
            await capture(async () => await player.TryEnterScene(2058103, 0, false));
            var guideMap = await Map();
            check("the journey guide activates its first client-owned group on the actual entry floor",
                guideMap.ClientGroupMissionInfo.SubMissionStatusList.Any(row =>
                    row.Id == 805010001 && row.Status == MissionStatus.MissionDoing) &&
                guideMap.MazeGroupList.Any(row => row.GroupId == 253));
            foreach (var sub in new[] { 805010001, 805010002 })
                await Request(CmdIds.FinishTalkMissionCsReq, new FinishTalkMissionCsReq
                    { TalkStr = $"Mission_{sub}", SubMissionId = (uint)sub });
            var opened = await Map();
            check($"the journey guide opens the permanent map marker and actual server console " +
                  $"(floor={player.SceneInstance?.FloorId}, flag={opened.FloorSavedValueMap.GetValueOrDefault("FSV_ChallengeHorizEntry")})",
                missions.GetMainMissionStatus(8050100) == MissionPhaseEnum.Finish &&
                opened.FloorSavedValueMap.GetValueOrDefault("FSV_ChallengeHorizEntry") == 1 &&
                opened.MazeGroupList.Any(group => group.GroupId == 235) &&
                player.SceneInstance?.Entities.Values.OfType<EntityProp>().Any(prop =>
                    prop.GroupId == 235 && prop.InstId == 300001 && prop.Excel.ID == 984) == true);
            if (missions.GetMainMissionStatus(8050100) != MissionPhaseEnum.Finish) return;
            // The alternative unlock predates the Journey. A returning account with Pure Fiction history
            // must not have to run the new mode to recover the same Lynx quest.
            var fiction = GameData.ChallengeConfigData.Values.Where(row => row.IsStory() && row.Floor == 2)
                .OrderByDescending(row => row.GroupID).First();
            var friendMissions = friend.MissionManager ?? throw new InvalidOperationException("Missing friend missions.");
            var friendChallenges = friend.ChallengeManager ?? throw new InvalidOperationException("Missing friend challenges.");
            friendChallenges.AddHistory(fiction.ID, 1, 30000);
            await friendMissions.HandleFinishType(MissionFinishTypeEnum.StorySuccCntOrHorizGoldStarCnt);
            check("returning Pure Fiction players recover the alternative Lynx unlock without journey stars",
                friend.QuestManager?.GetQuestStatus(3000142) == QuestStatus.QuestFinish &&
                friend.QuestManager.GetQuestStatus(2200510) != QuestStatus.QuestFinish);

            var before = await Reply(CmdIds.CFAOECPGLPP, CmdIds.DBPPOFOBJAB, DBPPOFOBJAB.Parser);
            check("a fresh journey exposes the current season without a phantom run",
                before.LNGLLPJFMJA?.IMNGBHHAKAN == 4001 && before.KHFHNDEBGDH == null);
            var trialCount = owned.Data.TrialAvatars.Count;
            var alias = new AvatarIdentifier { Id = 1408, AvatarType = AvatarType.AvatarFormalType };
            if (owned.GetFormalAvatar(1408) == null)
                await capture(async () => await owned.AddAvatar(1408, false, false));
            check("invalid journey squads cannot add trials or duplicate a base avatar",
                (await Start(999, squad)).JKCOAIGJMMM != 0 &&
                (await Start(101, squad.Take(7))).JKCOAIGJMMM != 0 &&
                (await Start(101, squad.Append(alias))).JKCOAIGJMMM != 0 &&
                (await Start(101, squad.Append(squad[0]))).JKCOAIGJMMM != 0 &&
                owned.Data.TrialAvatars.Count == trialCount && !_manager.HasRun);
            await owner.AddAvatar(1301, false, false);
            var support = new AvatarIdentifier
                { Id = 1301, AvatarType = AvatarType.AvatarAssistType, AssistUid = (uint)friend.Uid };
            var assisted = squad.Take(7).Append(support).ToArray();
            check("a journey cannot borrow an unpublished or unrelated roster member",
                (await Start(101, assisted)).JKCOAIGJMMM != 0 && !_manager.HasRun);
            friends.FriendData.FriendDetailList[friend.Uid] = new();
            other.FriendData.FriendDetailList[player.Uid] = new();
            owner.Data.AssistAvatars = [1301];
            var first = await Start(101, assisted);
            check("the support owner sees one loan for repeated use by the same account",
                first is { JKCOAIGJMMM: 0, KHFHNDEBGDH.ODHMGPNECFO: not null } &&
                _manager.ReplaceSquad(assisted) == Retcode.RetSucc &&
                friend.GetComponent<ChallengeHorizManager>().Data.SupportRecords.Count == 1);
            if (first.KHFHNDEBGDH == null) return;
            var squadUpdate = new KEEBIHJANNK();
            squadUpdate.OBGCLMAALOF.AddRange(squad.Select(x => new KOONFJKJBEN { MLFLPFMLKNF = x }));
            var update = await Reply(CmdIds.KEEBIHJANNK, CmdIds.NOLCKCDFBFC, NOLCKCDFBFC.Parser, squadUpdate);
            check("a valid unplayed squad can be replaced without resetting the run",
                update.JKCOAIGJMMM == 0 && Run.Squad.Count == 8 && Run.Squad.All(m => m.AssistUid == 0));
            var beforeReroll = _manager.ToPendingBuffProto();
            var roll = await Reply(CmdIds.HEAMCIPJFCG, CmdIds.NJONCJPPHJN, NJONCJPPHJN.Parser);
            check("the initial blessing offer exposes three candidates and charges only a successful reroll",
                beforeReroll?.LNFJMBABGGH.Count == 3 && roll.PAHPDBKIBBK + 1 == beforeReroll.PAHPDBKIBBK &&
                _manager.ChooseBuff(support) != Retcode.RetSucc && _manager.ToPendingBuffProto() != null);
            await Choose();
            check("journey node preflight rejects unknown or locked nodes and a plan for a different node",
                _manager.CheckNodeStart(200, Plan(200, squad.Take(4))).Item1 != Retcode.RetSucc &&
                _manager.CheckNodeStart(2, Plan(2, squad.Take(4))).Item1 == Retcode.RetChallengeNotUnlock &&
                _manager.CheckNodeStart(1, Plan(2, squad.Take(4))).Item1 != Retcode.RetSucc);
            check("a node without a saved team cannot start when the client sends none",
                _manager.CheckNodeStart(1, null).Item1 == Retcode.RetChallengeLineupEmpty);
            check("a saved team with a trial avatar passes the preflight without being sent again",
                _manager.SetPlan(Plan(1, squad.Skip(4))) == Retcode.RetSucc &&
                _manager.CheckNodeStart(1, null).Item1 == Retcode.RetSucc);
            if (!await Enter(1, null)) return;
            check("the node starts with the saved team, trial avatar included",
                Run.CurrentTeam.Count == 4 && Run.CurrentTeam.Any(member => member.Id == 3711408));
            var fight = await Attack();
            if (fight == null) return;
            await End(fight, stale: true);
            check("an outdated journey battle cannot consume a new node or replace the active team",
                Run.Records.Count == 0 && player.BattleInstance?.BattleId == fight.BattleId &&
                _manager.ReplaceSquad(assisted) != Retcode.RetSucc);
            await End(fight);
            await Choose();
            var firstBuff = Run.Records.GetValueOrDefault(1)?.BuffedAvatar;
            var restart = await Reply(CmdIds.NBJAKGAFPDA, CmdIds.CELLJKMDOGK, CELLJKMDOGK.Parser);
            check("restarting a journey node keeps its first score and paid blessing",
                restart.JKCOAIGJMMM == 0 && firstBuff != null && Run.Records[1].IsColorTargetFinished);
            var rematch = await Attack();
            if (rematch == null) return;
            await End(rematch, false);
            check("a weaker retry leaves the saved score intact until the comparison is answered",
                _manager.HasPendingResult && Run.Records[1].IsColorTargetFinished &&
                Run.PendingRecord is { IsColorTargetFinished: false });
            await Request(CmdIds.EFHLINPHEOE, new EFHLINPHEOE { IOBCIMIPEOM = false });
            check("rejecting a result preserves the original score and blessing",
                !_manager.HasPendingResult && Run.Records[1].IsColorTargetFinished &&
                ReferenceEquals(firstBuff, Run.Records[1].BuffedAvatar));
            await Request(CmdIds.NBJAKGAFPDA);
            var replacement = await Attack();
            if (replacement == null) return;
            await End(replacement, false);
            await Request(CmdIds.EFHLINPHEOE, new EFHLINPHEOE { IOBCIMIPEOM = true });
            check("accepting a retry preserves the original blessing without offering a duplicate",
                !_manager.HasPendingResult && !Run.Records[1].IsColorTargetFinished &&
                ReferenceEquals(firstBuff, Run.Records[1].BuffedAvatar) && _manager.ToPendingBuffProto() == null);
            await Request(CmdIds.EMDFCGCFNAF);
            check("a completed journey node can be planned with another team and keeps its result until that team starts",
                _manager.SetPlan(Plan(1, squad.Take(4))) == Retcode.RetSucc &&
                _manager.CheckNodeStart(1, Plan(1, squad.Take(4))).Item1 == Retcode.RetSucc && Run.Records.ContainsKey(1));
            check("an invalid rollback list leaves the entire route intact",
                await _manager.Rollback([1, 999]) == Retcode.RetReqParaInvalid && Run.Records.ContainsKey(1));
            var rollback = await Reply(CmdIds.BGHGCAKEKDP, CmdIds.PABCPKKIFNH, PABCPKKIFNH.Parser,
                new BGHGCAKEKDP { MKPJMHHJEDP = { 1 } });
            check("reverting the node refunds appearances and removes only the earned node blessing",
                rollback.JKCOAIGJMMM == 0 && Run.Records.Count == 0 && Run.InitialBuffs.Count == 1);
            if (!await PlayPath([1, 2, 3, 4], squad)) return;
            var finish = await Reply(CmdIds.FBGLDEDLPIM, CmdIds.FIBLLHIIDCG, FIBLLHIIDCG.Parser);
            var season = _manager.Data.Seasons[4001];
            check("a completed first difficulty persists separate regular and color scores and awards the Lynx quest",
                finish.JKCOAIGJMMM == 0 && !_manager.HasRun && season.BestRegularStars == 4 && season.BestColorStars == 4 &&
                quests.GetQuestStatus(3000142) == QuestStatus.QuestFinish && quests.GetQuestStatus(2200510) != QuestStatus.QuestFinish);

            var initial = player.Data.Hcoin;
            var missing = GameData.RewardDataData[102402];
            GameData.RewardDataData.Remove(102402);
            try
            {
                var failed = await Claim(2000);
                check("a missing milestone prevents every credit and leaves all stars claimable",
                    failed.JKCOAIGJMMM != 0 && failed.DJOBNPIAEJP.Count == 0 &&
                    season.ClaimedRegularStars.Count == 0 && player.Data.Hcoin == initial);
            }
            finally
            {
                GameData.RewardDataData[102402] = missing;
            }
            var paid = await Claim(2000);
            var color = await Claim(2100);
            check("the first tier pays exact per-row rewards once on both reward lines",
                paid.JKCOAIGJMMM == 0 && paid.DJOBNPIAEJP.Count == 4 && player.Data.Hcoin == initial + 360 &&
                color.DJOBNPIAEJP is [{ AEPNOLALLCB: 3 }] && (await Claim(2000)).JKCOAIGJMMM != 0 &&
                (await Claim(2100)).JKCOAIGJMMM != 0 && (await Claim(999)).JKCOAIGJMMM != 0 &&
                player.Data.Hcoin == initial + 360);

            var hardest = await Start(104, roster);
            check("the largest journey map accepts the required number of distinct avatars",
                hardest is { JKCOAIGJMMM: 0, KHFHNDEBGDH.OLNPADIMCEO.Count: 24 });
            if (hardest.KHFHNDEBGDH == null ||
                !await PlayPath([1, 2, 3, 4, 5, 6, 7, 9, 10, 11, 12, 13], roster)) return;
            var summary = await Request(CmdIds.FBGLDEDLPIM);
            var ended = summary.FindIndex(f => f.Id == CmdIds.FACOPPPLNFC &&
                FACOPPPLNFC.Parser.ParseFrom(f.Body).ELIDOKIECMG is { NECCJMBJNEN: 104 });
            check("the end of the run reaches the client before the reply that opens the final settlement",
                ended >= 0 && ended < summary.FindIndex(f => f.Id == CmdIds.FIBLLHIIDCG));
            check("one full branch plus all three final trials gives twelve stars, badges and unlock progress",
                season is { BestRegularStars: 12, BestColorStars: 12, HasLimitedBadge: true, HasPermanentBadge: true } &&
                quests.GetQuestStatus(2200510) == QuestStatus.QuestFinish &&
                quests.GetQuestStatus(2000501) == QuestStatus.QuestFinish &&
                summary.Any(f => f.Id == CmdIds.BadgeInfoScNotify));
            var badges = await Reply(CmdIds.EJBNBFIIBGM, CmdIds.GetBadgeInfoScRsp, GetBadgeInfoScRsp.Parser);
            check("the active season badge expires and the all-color badge is permanent",
                badges.AIANIJCIBGE.CPMCCCODGAB.Any(badge => badge.EIKLMFPMJJD == 230800 &&
                    badge.ExpireTime > DateTimeOffset.UtcNow.ToUnixTimeSeconds() && badge.ExpireTime < uint.MaxValue) &&
                badges.AIANIJCIBGE.CPMCCCODGAB.Any(badge => badge.EIKLMFPMJJD == 230801 && badge.ExpireTime == uint.MaxValue));
            var later = await Claim(2000);
            var last = await Claim(2100);
            check("the final journey tier credits only new levels including the empty badge milestone",
                later.JKCOAIGJMMM == 0 && later.DJOBNPIAEJP.Count == 8 && last.JKCOAIGJMMM == 0 &&
                last.DJOBNPIAEJP.Select(x => x.AEPNOLALLCB).SequenceEqual([6u, 9u, 12u]) &&
                last.DJOBNPIAEJP.Last().ENGHMIAMPLG.ItemList_.Count == 0 && player.Data.Hcoin == initial + 1000);
            var history = await Reply(CmdIds.CFAOECPGLPP, CmdIds.DBPPOFOBJAB, DBPPOFOBJAB.Parser);
            check("journey history retains both maps after the run is released",
                history.KHFHNDEBGDH == null && history.LNGLLPJFMJA is { LKCLJIAEGGG.Count: 2, AECBNIPHAFK: 12, KDBDDJIFCFC: 12 });

            var db = DatabaseHelper.Instance ?? throw new InvalidOperationException("Missing regression database.");
            db.SaveUidData(player.Uid);
            await using var sqlite = new SqliteConnection($"Data Source={Path.Combine(scratch, "regression.db")}");
            await sqlite.OpenAsync();
            var loaded = EntityStores.Map[typeof(PlayerChallengeHorizData)].LoadAll(sqlite)
                .OfType<PlayerChallengeHorizData>().Single(row => row.Uid == player.Uid);
            check("journey milestones, maps and both badge flags survive a SQLite reload",
                loaded.Seasons[4001] is { Maps.Count: 2, ClaimedRegularStars.Count: 12, ClaimedColorStars.Count: 4,
                    HasLimitedBadge: true, HasPermanentBadge: true, Run: null });
        }
    }
}
