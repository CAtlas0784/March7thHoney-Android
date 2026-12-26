using March7thHoney.Data;
using March7thHoney.Data.Custom;
using March7thHoney.GameServer.Game.Mission;
using March7thHoney.GameServer.Server.Packet.Send.Badge;
using March7thHoney.Database.Avatar;
using March7thHoney.Database.ChallengeHoriz;
using March7thHoney.Database.Lineup;
using March7thHoney.Enums.Mission;
using March7thHoney.Enums.Scene;
using March7thHoney.GameServer.Game.Friend;
using March7thHoney.GameServer.Server.Packet.Send.ChallengeHoriz;
using March7thHoney.GameServer.Server.Packet.Send.Scene;
using March7thHoney.Proto;
using March7thHoney.Util;

namespace March7thHoney.GameServer.Game.Activity.ChallengeHoriz;

public partial class ChallengeHorizManager
{
    /// <summary>Technique points on entry; the lineup clamps them to its own maximum.</summary>
    private const int StartMp = 8;

    #region Run

    /// <summary>StartChallenge (10804): opens a run on a map with a squad.</summary>
    public Retcode StartRun(int groupId, int mapId, IEnumerable<AvatarIdentifier> avatars)
    {
        // A support loan is shared by multiple borrowers. Check the quota and publish the loan as one operation.
        lock (SupportGate) return OpenRun(groupId, mapId, avatars);
    }

    private Retcode OpenRun(int groupId, int mapId, IEnumerable<AvatarIdentifier> avatars)
    {
        if (Player.BattleInstance != null || Player.ChallengeManager?.ChallengeInstance != null)
            return Retcode.RetInBattleNow;
        if (!MissionManager.IsActivityModuleScheduled(5016402) ||
            Player.MissionManager?.GetMainMissionStatus(8050100) != MissionPhaseEnum.Finish)
            return Retcode.RetChallengeNotUnlock;
        var group = Config.CurrentGroup;
        if (group == null || group.GroupId != groupId || !group.MapIdList.Contains(mapId) ||
            Config.GetHardGroup(mapId) is not { } hardGroup)
        {
            Logger.Warn($"uid {Player.Uid}: season {groupId} map {mapId} is not in Config/Custom/ChallengeHoriz.json");
            return Retcode.RetChallengeNotExist;
        }

        var season = GetOrCreateSeason(groupId);
        if (season.Run != null) return Retcode.RetChallengeAlready;

        var squad = ToMembers(avatars, group);
        var retcode = CheckSquad(squad, hardGroup, groupId);
        if (retcode != Retcode.RetSucc) return retcode;

        season.Run = new ChallengeHorizRunData
        {
            MapId = mapId,
            Squad = squad!,
            RemainingRerolls = Config.Constants.AvatarBuildResetTime,
            StartRegularStars = season.BestRegularStars,
            StartColorStars = season.BestColorStars
        };
        UpdateBuffCandidates(season.Run);
        UpdateSupportRecord(groupId, season.Run);
        MarkDirty();
        return Retcode.RetSucc;
    }

    private Retcode CheckSquad(List<ChallengeHorizMember>? squad, ChallengeHorizHardGroupRow hardGroup, int groupId)
    {
        if (squad == null) return Retcode.RetAvatarNotExist;
        if (squad.Count < hardGroup.CharacterMin || squad.Count > hardGroup.CharacterMax)
            return Retcode.RetReqParaInvalid;
        var assists = squad.Where(x => x.AssistUid != 0).ToList();
        if (assists.Count > 1 || assists.Any(x => x.AssistUid == Player.Uid)) return Retcode.RetReqParaInvalid;
        return assists.All(x => CanBorrow(x, groupId)) ? Retcode.RetSucc : Retcode.RetAssistUsedTimesOver;
    }

    /// <summary>
    ///     ReplaceSquad (10835). Avatars that fought stay until their nodes are rolled back. A blessing whose avatar
    ///     left is chosen again, which keeps the number of blessings the rules give.
    /// </summary>
    public Retcode ReplaceSquad(IEnumerable<AvatarIdentifier> avatars)
    {
        lock (SupportGate) return UpdateSquad(avatars);
    }

    private Retcode UpdateSquad(IEnumerable<AvatarIdentifier> avatars)
    {
        if (Player.BattleInstance != null) return Retcode.RetInBattleNow;
        if (CurrentSeason is not { Run: { } run } season || Config.GetGroup(season.GroupId) is not { } group ||
            Config.GetHardGroup(run.MapId) is not { } hardGroup)
            return Retcode.RetChallengeNotDoing;

        var squad = ToMembers(avatars, group);
        var retcode = CheckSquad(squad, hardGroup, season.GroupId);
        if (retcode != Retcode.RetSucc) return retcode;

        if (squad == null) return Retcode.RetAvatarNotExist;
        if (run.CurrentNodeId != 0 || run.PendingRecord != null) return Retcode.RetChallengeLineupEditForbidden;
        bool InSquad(ChallengeHorizMember member) => squad.Any(member.IsSame);
        if (run.Records.Values.Any(record => record.Lineup.Any(x => !InSquad(x.Member))))
            return Retcode.RetChallengeLineupEditForbidden;

        run.Squad = squad;
        run.InitialBuffs.RemoveAll(x => !InSquad(x));
        foreach (var record in run.Records.Values)
            if (record.BuffedAvatar != null && !InSquad(record.BuffedAvatar))
                record.BuffedAvatar = null;
        foreach (var plan in run.Plans.Values) plan.RemoveAll(x => !InSquad(x));
        if (run.BuffCandidates.Any(x => !InSquad(x))) run.BuffCandidates.Clear();
        UpdateBuffCandidates(run);
        UpdateSupportRecord(season.GroupId, run);
        MarkDirty();
        return Retcode.RetSucc;
    }

    /// <summary>
    ///     FinishRun (10832): the run's stars go to the season's history and the run ends. The end of the run closes the
    ///     client's map window, and the reply opens the final settlement window. The notifies therefore go first: closing
    ///     the map while the settlement window still loads leaves the client stuck. A scene change follows the reply.
    /// </summary>
    public async ValueTask FinishRun()
    {
        if (CurrentSeason is not { Run: { } run } season)
        {
            await Player.SendPacket(new PacketChallengeHorizFinishRunScRsp(Retcode.RetChallengeNotDoing));
            return;
        }

        var (regular, color) = CountStars(run.MapId, run.Records.Values);
        if (!season.Maps.TryGetValue(run.MapId, out var map))
            season.Maps[run.MapId] = map = new ChallengeHorizMapHistory { MapId = run.MapId };
        map.ChallengeTimes++;
        if (map.Records.Count == 0 || (regular, color).CompareTo(CountStars(run.MapId, map.Records)) > 0)
            map.Records = [.. run.Records.Values];

        season.BestRegularStars = Math.Max(season.BestRegularStars, regular);
        season.BestColorStars = Math.Max(season.BestColorStars, color);
        var hadLimitedBadge = season.HasLimitedBadge;
        var hadPermanentBadge = season.HasPermanentBadge;
        season.HasLimitedBadge |= season.BestRegularStars >= Config.Constants.LimitedTimeBadgeGoldNum;
        season.HasPermanentBadge |= season.BestColorStars >= Config.Constants.PermanentBadgeColorNum;
        UpdateSupportRecord(season.GroupId, run);
        season.Run = null;
        MarkDirty();

        await Player.SendPacket(new PacketChallengeHorizStateScNotify(new FACOPPPLNFC
            { IIJLEGHAGGD = ToHistoryProto(season) }));
        await Player.SendPacket(new PacketChallengeHorizStateScNotify(new FACOPPPLNFC
        {
            ELIDOKIECMG = new FINPJAMIPCD { IMNGBHHAKAN = (uint)season.GroupId, NECCJMBJNEN = (uint)run.MapId }
        }));
        await Player.SendPacket(new PacketChallengeHorizFinishRunScRsp(Retcode.RetSucc));
        await LeaveNode();

        if (season.HasLimitedBadge != hadLimitedBadge || season.HasPermanentBadge != hadPermanentBadge)
            await Player.SendPacket(new PacketBadgeInfoScNotify(Player));
        var stars = new ChallengeHorizStarsSettled(season.BestRegularStars, season.BestColorStars);
        await Player.MissionManager!.HandleFinishType(MissionFinishTypeEnum.HorizCurrentGroupStarCnt, stars);
        await Player.MissionManager!.HandleFinishType(MissionFinishTypeEnum.StorySuccCntOrHorizGoldStarCnt, stars);
    }

    public bool HasRun => CurrentSeason?.Run != null;

    /// <summary>
    ///     Regular and color stars, one of each per node. Branch nodes (same predecessors, not king nodes) are
    ///     alternatives and share one star of each kind, which gives the last map its 12.
    /// </summary>
    private static (int Regular, int Color) CountStars(int mapId, IEnumerable<ChallengeHorizNodeRecord> records)
    {
        var byNode = records.ToDictionary(x => x.NodeId);
        var slots = Config.GetNodes(mapId)
            .GroupBy(x => x.IsKing ? $"king {x.NodeId}" : string.Join(',', x.PreNodeIdList))
            .Select(slot => slot.Select(x => byNode.GetValueOrDefault(x.NodeId)).OfType<ChallengeHorizNodeRecord>()
                .ToList())
            .ToList();
        return (slots.Count(slot => slot.Any(x => x.IsRegularTargetFinished)),
            slots.Count(slot => slot.Any(x => x.IsColorTargetFinished)));
    }

    #endregion

    #region Blessings

    private static IEnumerable<ChallengeHorizMember> GetBlessedAvatars(ChallengeHorizRunData run) =>
        run.InitialBuffs.Concat(run.Records.Values.OrderBy(x => x.NodeId).Select(x => x.BuffedAvatar)
            .OfType<ChallengeHorizMember>());

    private static int GetBuffLevel(ChallengeHorizRunData run, ChallengeHorizMember member) =>
        GetBlessedAvatars(run).Count(member.IsSame);

    private static bool IsInitialBuffDue(ChallengeHorizRunData run)
    {
        var constants = Config.Constants;
        var extra = run.Squad.Count - (Config.GetHardGroup(run.MapId)?.CharacterMin ?? run.Squad.Count);
        return run.InitialBuffs.Count <
               constants.InitBuffNum + Math.Max(0, extra) / Math.Max(1, constants.CharacterVariableBuffNum);
    }

    /// <summary>The first finished node whose blessing has not been given; king nodes earn none.</summary>
    private static ChallengeHorizNodeRecord? GetRecordWithBuffDue(ChallengeHorizRunData run)
    {
        return Config.GetNodes(run.MapId).Where(x => !x.IsKing)
            .Select(x => run.Records.GetValueOrDefault(x.NodeId))
            .FirstOrDefault(x => x is { BuffedAvatar: null });
    }

    /// <summary>Offers candidates when a blessing is due and none are offered, and withdraws them when none is due.</summary>
    private static void UpdateBuffCandidates(ChallengeHorizRunData run)
    {
        if (!IsInitialBuffDue(run) && GetRecordWithBuffDue(run) == null) run.BuffCandidates.Clear();
        else if (run.BuffCandidates.Count == 0) RollBuffCandidates(run);
    }

    // How the official server weighs the squad is unknown; every avatar has the same chance here.
    private static void RollBuffCandidates(ChallengeHorizRunData run)
    {
        run.BuffCandidates = run.Squad.OrderBy(_ => Random.Shared.Next())
            .Take(Config.Constants.BuffCandidateNum).ToList();
    }

    /// <summary>ChooseAvatarBuff (10857).</summary>
    public Retcode ChooseBuff(AvatarIdentifier? avatar)
    {
        if (CurrentSeason is not { Run: { } run } season || Config.GetGroup(season.GroupId) is not { } group)
            return Retcode.RetChallengeNotDoing;
        var member = ToMember(avatar, group);
        if (member == null || !run.BuffCandidates.Any(member.IsSame)) return Retcode.RetReqParaInvalid;

        if (IsInitialBuffDue(run)) run.InitialBuffs.Add(member);
        else if (GetRecordWithBuffDue(run) is { } record) record.BuffedAvatar = member;
        run.BuffCandidates.Clear();
        UpdateBuffCandidates(run);
        MarkDirty();
        return Retcode.RetSucc;
    }

    /// <summary>RefreshAvatarBuff (10813).</summary>
    public Retcode RerollBuff()
    {
        if (CurrentSeason?.Run is not { BuffCandidates.Count: > 0 } run) return Retcode.RetChallengeNotDoing;
        if (run.RemainingRerolls <= 0) return Retcode.RetReqParaInvalid;
        run.RemainingRerolls--;
        RollBuffCandidates(run);
        MarkDirty();
        return Retcode.RetSucc;
    }

    /// <summary>Blessing and lucky companion buffs of the team in the node, with the slot each belongs to.</summary>
    public IEnumerable<(int BuffId, int Slot)> GetTeamBuffs()
    {
        if (CurrentSeason is not { Run: { } run } season) yield break;
        var luckyLevels = Config.GetGroup(season.GroupId)?.AvatarEnhanceLevels ?? [];
        for (var slot = 0; slot < run.CurrentTeam.Count; slot++)
        {
            var member = run.CurrentTeam[slot];
            if (ResolveAvatar(member) is not { } avatar) continue;

            var blessing = Config.GetBuffId(Config.BuffData, avatar.AvatarId, GetBuffLevel(run, member));
            if (blessing != 0) yield return (blessing, slot);

            var lucky = Config.GetBuffId(Config.EnhanceData, avatar.AvatarId,
                luckyLevels.GetValueOrDefault(avatar.AvatarId));
            if (lucky != 0) yield return (lucky, slot);
        }
    }

    #endregion

    #region Nodes

    /// <summary>SetNodeLineup (10849): the client applies the plan by itself on success.</summary>
    public Retcode SetPlan(NPOEHJHOMMN? plan)
    {
        if (CurrentSeason?.Run is not { } run) return Retcode.RetChallengeNotDoing;
        var nodeId = (int)(plan?.CDMFHNGEFCN ?? 0);
        if (Config.GetNodes(run.MapId).All(x => x.NodeId != nodeId)) return Retcode.RetReqParaInvalid;
        var team = ToTeam(run, plan);
        if (team == null) return Retcode.RetReqParaInvalid;

        if (team.Count == 0) run.Plans.Remove(nodeId);
        else run.Plans[nodeId] = team;
        MarkDirty();
        return Retcode.RetSucc;
    }

    /// <summary>Null when the team is too large or not from the squad.</summary>
    private List<ChallengeHorizMember>? ToTeam(ChallengeHorizRunData run, NPOEHJHOMMN? plan)
    {
        if (plan == null || CurrentSeason is not { } season || Config.GetGroup(season.GroupId) is not { } group)
            return null;
        var team = ToMembers(plan.KHBJOAHCCCE, group);
        return team != null && team.Count <= GameConstants.MAX_LINEUP_AVATAR_COUNT &&
               team.All(x => run.Squad.Any(x.IsSame))
            ? team
            : null;
    }

    /// <summary>
    ///     CheckNodeStart (10815): the finished nodes whose team wore gear that another avatar of this team wears now.
    ///     The client shows them and sends the player back to the map to roll them back.
    /// </summary>
    public (Retcode, List<int>) CheckNodeStart(int nodeId, NPOEHJHOMMN? plan)
    {
        if (CurrentSeason?.Run is not { } run) return (Retcode.RetChallengeNotDoing, []);
        var (code, _, conflicts) = ValidateNode(run, nodeId, plan);
        return (code, conflicts);
    }

    private static bool SameTeam(ChallengeHorizNodeRecord record, List<ChallengeHorizMember> team) =>
        record.Lineup.Count == team.Count && record.Lineup.All(slot => team.Any(slot.Member.IsSame));

    private (Retcode Code, List<ChallengeHorizMember> Team, List<int> Conflicts) ValidateNode(
        ChallengeHorizRunData run, int nodeId, NPOEHJHOMMN? plan)
    {
        if (Player.BattleInstance != null || Player.ChallengeManager?.ChallengeInstance is not (null or ChallengeHorizInstance))
            return (Retcode.RetInBattleNow, [], []);
        if (plan != null && plan.CDMFHNGEFCN != 0 && plan.CDMFHNGEFCN != nodeId)
            return (Retcode.RetReqParaInvalid, [], []);
        var node = Config.GetNodes(run.MapId).Find(row => row.NodeId == nodeId);
        var challenge = Config.GetChallenge(run.MapId, nodeId);
        if (node == null || challenge == null) return (Retcode.RetChallengeNotExist, [], []);
        if (node.PreNodeIdList.Count > 0 && !node.PreNodeIdList.Any(run.Records.ContainsKey))
            return (Retcode.RetChallengeNotUnlock, [], []);

        // The client sends no plan when the team equals the one saved for the node (planToCarry in its _StartAsync).
        var team = plan == null ? [.. run.Plans.GetValueOrDefault(nodeId) ?? []] : ToTeam(run, plan);
        if (team == null) return (Retcode.RetReqParaInvalid, [], []);
        if (team.Count == 0) return (Retcode.RetChallengeLineupEmpty, [], []);
        if (team.Any(member => run.Records.Values.Count(record =>
                record.NodeId != nodeId && record.Lineup.Any(slot => slot.Member.IsSame(member))) >= Config.Constants.AvatarEnergy))
            return (Retcode.RetReqParaInvalid, [], []);

        return (Retcode.RetSucc, team, FindConflicts(run, nodeId, team));
    }

    private List<int> FindConflicts(ChallengeHorizRunData run, int nodeId, List<ChallengeHorizMember> team)
    {
        // Borrowed avatars wear their owner's items and trial avatars wear none of the inventory's.
        var equipment = new Dictionary<int, ChallengeHorizMember>();
        var relics = new Dictionary<int, ChallengeHorizMember>();
        foreach (var member in team)
        {
            if (member.AssistUid != 0 || ResolveAvatar(member) is not FormalAvatarInfo avatar) continue;
            var path = avatar.GetCurPathInfo();
            if (path.EquipId != 0) equipment[path.EquipId] = member;
            foreach (var relicId in path.Relic.Values.Where(x => x != 0)) relics[relicId] = member;
        }

        bool Reuses(ChallengeHorizLineupAvatar worn)
        {
            if (worn.Member.AvatarType != (int)AvatarType.AvatarFormalType) return false;
            return (worn.Equipment != null &&
                    equipment.TryGetValue(worn.Equipment.UniqueId, out var user) && !user.IsSame(worn.Member)) ||
                   worn.Relics.Values.Any(x =>
                       relics.TryGetValue(x.UniqueId, out var relicUser) && !relicUser.IsSame(worn.Member));
        }

        return run.Records.Values.Where(x => x.NodeId != nodeId && x.Lineup.Any(Reuses))
            .Select(x => x.NodeId).Order().ToList();
    }

    /// <summary>
    ///     StartNode (10803): checks the team, then loads the node's scene without telling the client. The caller sends
    ///     the reply first and the scene after it, because the client decides by the reply that it is in this mode.
    /// </summary>
    public async ValueTask<Retcode> StartNode(int nodeId, NPOEHJHOMMN? plan)
    {
        if (CurrentSeason?.Run is not { } run) return Retcode.RetChallengeNotDoing;
        var (code, team, conflicts) = ValidateNode(run, nodeId, plan);
        if (code != Retcode.RetSucc) return code;
        if (conflicts.Count != 0) return Retcode.RetChallengeLineupEditForbidden;
        if (run.BuffCandidates.Count != 0 || run.PendingRecord != null) return Retcode.RetReqParaInvalid;

        // A failed scene lookup must not delete the earlier record or replace the saved plan.
        run.CurrentNodeId = nodeId;
        run.CurrentTeam = [.. team];
        var entered = await LoadNodeScene(run);
        if (entered == Retcode.RetSucc)
        {
            // The client warned that another team resets the node's result.
            if (run.Records.TryGetValue(nodeId, out var record) && !SameTeam(record, team))
                await RemoveRecords(run, [nodeId]);
            run.Plans[nodeId] = team;
            MarkDirty();
        }
        return entered;
    }

    /// <summary>Restart (10839): the current node again with the same team. The caller sends the scene.</summary>
    public async ValueTask<Retcode> RestartNode()
    {
        if (CurrentSeason?.Run is not { CurrentNodeId: not 0 } run ||
            Player.ChallengeManager?.ChallengeInstance is not ChallengeHorizInstance)
            return Retcode.RetChallengeNotDoing;
        await Player.ForceQuitBattle();
        run.PendingRecord = null;
        MarkDirty();
        return await LoadNodeScene(run);
    }

    private async ValueTask<Retcode> LoadNodeScene(ChallengeHorizRunData run)
    {
        var challenge = Config.GetChallenge(run.MapId, run.CurrentNodeId)!;
        var lineupManager = Player.LineupManager!;
        var preparation = Player.ChallengeManager!.NextPreparationEnergy.Peek();
        var slots = new List<LineupAvatarInfo>();
        foreach (var member in run.CurrentTeam)
        {
            var avatar = ResolveAvatar(member);
            if (avatar == null) return AbortNode(run, Retcode.RetAvatarNotExist);
            slots.Add(new LineupAvatarInfo
            {
                BaseAvatarId = avatar.BaseAvatarId,
                AssistUid = member.AssistUid,
                SpecialAvatarId = member.AvatarType == (int)AvatarType.AvatarTrialType ? member.Id : 0
            });
            // A borrowed avatar is its owner's row and always joins at full HP and energy.
            if (member.AssistUid != 0) continue;
            if (avatar is SpecialAvatarInfo trial) trial.CheckLevel(Player.Data.WorldLevel);
            avatar.SetCurHp(GameConstants.FULL_HP, true);
            avatar.SetCurSp(preparation.Energy, true);
        }

        lineupManager.SetExtraLineup(ExtraLineupType.LineupChallenge, []);
        var lineup = lineupManager.GetExtraLineup(ExtraLineupType.LineupChallenge)!;
        lineup.BaseAvatars = slots;
        lineup.LeaderAvatarId = slots[0].BaseAvatarId;
        lineup.Mp = StartMp;

        Player.ChallengeManager.ChallengeInstance = new ChallengeHorizInstance(Player, this, challenge);
        var (success, _) = await Player.TryEnterScene(challenge.MapEntranceId, 0, false);
        if (!success)
        {
            Logger.Warn($"uid {Player.Uid}: entrance {challenge.MapEntranceId} of challenge {challenge.Id} did not load");
            ClearNodeState();
            return Retcode.RetChallengeNotExist;
        }

        Player.SceneInstance!.LeaveEntryId = Config.Constants.ReturnEntranceId;
        Player.ChallengeManager.NextPreparationEnergy.Commit(preparation);
        return Retcode.RetSucc;
    }

    private static Retcode AbortNode(ChallengeHorizRunData run, Retcode retcode)
    {
        run.CurrentNodeId = 0;
        run.CurrentTeam = [];
        return retcode;
    }

    /// <summary>Pushes the scene <see cref="StartNode" /> or <see cref="RestartNode" /> loaded.</summary>
    public async ValueTask SendNodeScene()
    {
        await Player.SendPacket(new PacketSyncServerSceneChangeNotify());
        await Player.SendPacket(new PacketEnterSceneByServerScNotify(Player.SceneInstance!));
    }

    /// <summary>Leave (10806), also sent from the pause menu of a running battle.</summary>
    public async ValueTask LeaveNode()
    {
        var inNode = Player.ChallengeManager!.ChallengeInstance is ChallengeHorizInstance;
        if (inNode) await Player.ForceQuitBattle();
        ClearNodeState();
        if (!inNode || Player.SceneInstance?.Excel.PlaneType != PlaneTypeEnum.Challenge) return;

        var (success, _) = await Player.TryEnterScene(Config.Constants.ReturnEntranceId, 0, true);
        if (!success) await Player.EnterScene(GameConstants.CHALLENGE_ENTRANCE, 0, true);
    }

    /// <summary>Forgets the node and gives the player the overworld team back. An undecided result is dropped.</summary>
    private void ClearNodeState()
    {
        if (CurrentSeason?.Run is { } run)
        {
            run.CurrentNodeId = 0;
            run.CurrentTeam = [];
            run.PendingRecord = null;
        }

        if (Player.ChallengeManager!.ChallengeInstance is ChallengeHorizInstance)
        {
            Player.ChallengeManager.ChallengeInstance = null;
            Player.LineupManager!.SetExtraLineup(ExtraLineupType.LineupChallenge, []);
            Player.LineupManager.SetExtraLineup(ExtraLineupType.LineupNone, []);
        }

        MarkDirty();
    }

    /// <summary>
    ///     Called at login before the saved scene loads: a player who logged out in a node goes on there, anyone else
    ///     is no longer in one.
    /// </summary>
    public void ResurrectInstance()
    {
        if (CurrentSeason?.Run is not { CurrentNodeId: not 0 } run) return;
        var challenge = Config.GetChallenge(run.MapId, run.CurrentNodeId);
        if (challenge != null && Player.ChallengeManager!.ChallengeInstance == null &&
            Player.Data.EntryId == challenge.MapEntranceId)
            Player.ChallengeManager.ChallengeInstance = new ChallengeHorizInstance(Player, this, challenge);
        else
            ClearNodeState();
    }

    #endregion

    #region Results

    /// <summary>
    ///     A finished battle. A first result is saved at once; a result for a node that has one waits for the player to
    ///     choose between the two. A lost battle leaves no result unless it reached the regular target before.
    /// </summary>
    public async ValueTask SettleNode(ChallengeHorizInstance instance, PVEBattleResultCsReq req)
    {
        if (req.EndStatus is not (BattleEndStatus.BattleEndWin or BattleEndStatus.BattleEndLose)) return;
        if (!ReferenceEquals(Player.ChallengeManager?.ChallengeInstance, instance) ||
            CurrentSeason is not { Run: { CurrentNodeId: not 0, PendingRecord: null } run } season ||
            Config.GetChallenge(run.MapId, run.CurrentNodeId)?.Id != instance.Config.Id) return;

        var won = req.EndStatus == BattleEndStatus.BattleEndWin;
        var (regular, regularProgress) = ReadTarget(req, instance.Config.ChallengeTargetId, won);
        var (color, colorProgress) = ReadTarget(req, instance.Config.ChallengeColorTargetId, won);
        // Lending an avatar to this mode earns the support reward (help text 5484581954535574548).
        if (won)
            await AssistRewardService.CreditBattle(Player, req,
                run.CurrentTeam.Where(x => x.AssistUid != 0).Select(x => x.AssistUid));
        if (!won && !regular) return;

        var record = new ChallengeHorizNodeRecord
        {
            NodeId = run.CurrentNodeId,
            EndStatus = (int)req.EndStatus,
            IsRegularTargetFinished = regular,
            IsColorTargetFinished = color,
            RegularProgress = regularProgress,
            ColorProgress = colorProgress,
            Lineup = run.CurrentTeam.Select(x => TakeSnapshot(run, x)).OfType<ChallengeHorizLineupAvatar>().ToList()
        };

        if (run.Records.ContainsKey(record.NodeId))
        {
            run.PendingRecord = record;
            MarkDirty();
            await Player.SendPacket(new PacketChallengeHorizStateScNotify(new FACOPPPLNFC
                { CGMCKBGFDMJ = ToPendingResultProto(run) }));
            return;
        }

        await SaveRecord(season.GroupId, run, record);
    }

    private static (bool Reached, uint Progress) ReadTarget(PVEBattleResultCsReq req, int targetId, bool won)
    {
        if (req.Stt is not { } stats || Config.GetTarget(targetId) is not { } target) return (false, 0);
        stats.BattleTargetInfo.TryGetValue(5, out var list);
        var reported = list?.BattleTargetList_.FirstOrDefault(row => row.Id == targetId);
        // Challenge targets are in bucket 5. The result has dedicated counters for rounds, cleared
        // waves and score. Rage has no equivalent there, so a missing rage report cannot earn a star.
        uint? progress = targetId switch
        {
            5001 or 5002 when stats.RoundCnt > 0 => stats.RoundCnt,
            5003 or 5004 when stats.CocoonDeadWave > 0 => stats.CocoonDeadWave,
            5005 => won ? 1u : 0u,
            5007 or 5008 when stats.ChallengeScore > 0 => stats.ChallengeScore,
            _ => reported?.Progress
        };
        return progress is { } value ? (target.IsReached(value, won), value) : (false, 0);
    }

    private async ValueTask SaveRecord(int groupId, ChallengeHorizRunData run, ChallengeHorizNodeRecord record)
    {
        var hadCandidates = run.BuffCandidates.Count > 0;
        run.Records[record.NodeId] = record;
        UpdateBuffCandidates(run);
        UpdateSupportRecord(groupId, run);
        MarkDirty();

        await Player.SendPacket(new PacketChallengeHorizStateScNotify(new FACOPPPLNFC
            { FOPPJGIPOLF = new HHOJCPOJJBM { ABNAJKNENOJ = ToRecordProto(record) } }));
        if (!hadCandidates && run.BuffCandidates.Count > 0)
            await Player.SendPacket(new PacketChallengeHorizStateScNotify(new FACOPPPLNFC
                { GKOJIOBCJLA = ToPendingBuffProto(run) }));
    }

    public bool HasPendingResult => CurrentSeason?.Run?.PendingRecord != null;

    /// <summary>
    ///     Submit (10818) after its reply: the new result replaces the saved one and keeps the blessing that one gave,
    ///     or it is dropped. The client waits for the settlement notify only when it keeps the new result.
    /// </summary>
    public async ValueTask DecidePendingResult(bool keepNew)
    {
        if (CurrentSeason is not { Run: { PendingRecord: { } pending } run } season) return;
        run.PendingRecord = null;
        MarkDirty();
        if (!keepNew) return;

        pending.BuffedAvatar = run.Records.GetValueOrDefault(pending.NodeId)?.BuffedAvatar;
        await SaveRecord(season.GroupId, run, pending);
    }

    /// <summary>
    ///     Rollback (10809): the nodes and all that follow lose their results, which returns the avatars' energy and
    ///     takes back the blessings those nodes gave.
    /// </summary>
    public async ValueTask<Retcode> Rollback(IEnumerable<uint> nodeIds)
    {
        if (CurrentSeason is not { Run: { } run } season) return Retcode.RetChallengeNotDoing;
        if (Player.BattleInstance != null || run.PendingRecord != null) return Retcode.RetInBattleNow;
        var roots = nodeIds.Distinct().ToList();
        if (roots.Count == 0 || roots.Any(id => id > int.MaxValue || !run.Records.ContainsKey((int)id)))
            return Retcode.RetReqParaInvalid;
        var removed = roots.SelectMany(id => Config.GetNodeAndFollowing(run.MapId, (int)id)).ToHashSet();
        if (run.CurrentNodeId != 0 && removed.Contains(run.CurrentNodeId)) await LeaveNode();

        foreach (var nodeId in removed) run.Plans.Remove(nodeId);
        await RemoveRecords(run, removed);
        UpdateSupportRecord(season.GroupId, run);
        return Retcode.RetSucc;
    }

    /// <summary>Removes the results and tells the client, then sends the run for the plans and the blessing on offer.</summary>
    private async ValueTask RemoveRecords(ChallengeHorizRunData run, HashSet<int> nodeIds)
    {
        var removed = nodeIds.Where(x => run.Records.Remove(x)).Order().ToList();
        UpdateBuffCandidates(run);
        MarkDirty();
        if (removed.Count == 0) return;

        var cleared = new EDPCIOHIOHE();
        cleared.CPOCNHJAPOP.AddRange(removed.Select(x => (uint)x));
        await Player.SendPacket(new PacketChallengeHorizStateScNotify(new FACOPPPLNFC { BDDHIMKCNNK = cleared }));
        await Player.SendPacket(new PacketChallengeHorizStateScNotify(new FACOPPPLNFC { KHFHNDEBGDH = ToRunProto() }));
    }

    #endregion
}
