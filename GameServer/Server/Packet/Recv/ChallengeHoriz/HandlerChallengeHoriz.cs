using March7thHoney.GameServer.Game.Activity.ChallengeHoriz;
using March7thHoney.GameServer.Game.Player;
using March7thHoney.GameServer.Server.Packet.Send.ChallengeHoriz;
using March7thHoney.Kcp;
using March7thHoney.Proto;

namespace March7thHoney.GameServer.Server.Packet.Recv.ChallengeHoriz;

// Our Wondrous Journey (我见奇旅) requests, sent by the client's network service LOBMPKNHDGE in the 4.8.51 dump. The names
// in the summaries are those of the async methods that send them.

/// <summary>GetCurrentNode (NGMOEDGCBKA, 10825, empty): awaited during login.</summary>
[Opcode(CmdIds.NGMOEDGCBKA)]
public sealed class HandlerChallengeHorizGetCurrentNodeCsReq : PlayerHandler
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player)
    {
        await connection.SendPacket(
            new PacketChallengeHorizGetCurrentNodeScRsp(player.GetComponent<ChallengeHorizManager>()));
    }
}

/// <summary>GetData (CFAOECPGLPP, 10859, empty): sent after login and when the season changes.</summary>
[Opcode(CmdIds.CFAOECPGLPP)]
public sealed class HandlerChallengeHorizGetDataCsReq : PlayerHandler
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player)
    {
        await connection.SendPacket(new PacketChallengeHorizGetDataScRsp(player.GetComponent<ChallengeHorizManager>()));
    }
}

/// <summary>
///     StartChallenge (LILDLIEEKED, 10804): IMNGBHHAKAN = season, NECCJMBJNEN = map, OBGCLMAALOF = squad. MNAKIEOGPDK of
///     a squad entry is a number the client computes from the avatar's build; the server has no use for it.
/// </summary>
[Opcode(CmdIds.LILDLIEEKED)]
public sealed class HandlerChallengeHorizStartRunCsReq : Handler<LILDLIEEKED>
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player, LILDLIEEKED req)
    {
        var manager = player.GetComponent<ChallengeHorizManager>();
        var retcode = manager.StartRun((int)req.IMNGBHHAKAN, (int)req.NECCJMBJNEN,
            req.OBGCLMAALOF.Select(x => x.MLFLPFMLKNF));
        await connection.SendPacket(new PacketChallengeHorizStartRunScRsp(retcode, manager));
    }
}

/// <summary>ReplaceSquad (KEEBIHJANNK, 10835): OBGCLMAALOF = the whole new squad.</summary>
[Opcode(CmdIds.KEEBIHJANNK)]
public sealed class HandlerChallengeHorizReplaceSquadCsReq : Handler<KEEBIHJANNK>
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player, KEEBIHJANNK req)
    {
        var manager = player.GetComponent<ChallengeHorizManager>();
        var retcode = manager.ReplaceSquad(req.OBGCLMAALOF.Select(x => x.MLFLPFMLKNF));
        await connection.SendPacket(new PacketChallengeHorizReplaceSquadScRsp(retcode, manager));
    }
}

/// <summary>SetNodeLineup (LEBNIANLODK, 10849): KGOLCEDGCLA = node and planned team.</summary>
[Opcode(CmdIds.LEBNIANLODK)]
public sealed class HandlerChallengeHorizSetNodeLineupCsReq : Handler<LEBNIANLODK>
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player, LEBNIANLODK req)
    {
        var retcode = player.GetComponent<ChallengeHorizManager>().SetPlan(req.KGOLCEDGCLA);
        await connection.SendPacket(new PacketChallengeHorizSetNodeLineupScRsp(retcode));
    }
}

/// <summary>CheckNodeStart (LDHOJHNKJIP, 10815): CDMFHNGEFCN = node, KGOLCEDGCLA = team, absent = the saved one.</summary>
[Opcode(CmdIds.LDHOJHNKJIP)]
public sealed class HandlerChallengeHorizCheckNodeStartCsReq : Handler<LDHOJHNKJIP>
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player, LDHOJHNKJIP req)
    {
        var (retcode, conflicts) = player.GetComponent<ChallengeHorizManager>()
            .CheckNodeStart((int)req.CDMFHNGEFCN, req.KGOLCEDGCLA);
        await connection.SendPacket(new PacketChallengeHorizCheckNodeStartScRsp(retcode, conflicts));
    }
}

/// <summary>
///     StartNode (OAECEPJIKLB, 10803): CDMFHNGEFCN = node, KGOLCEDGCLA = team, absent = the saved one. The scene follows
///     the reply.
/// </summary>
[Opcode(CmdIds.OAECEPJIKLB)]
public sealed class HandlerChallengeHorizStartNodeCsReq : Handler<OAECEPJIKLB>
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player, OAECEPJIKLB req)
    {
        var manager = player.GetComponent<ChallengeHorizManager>();
        var retcode = await manager.StartNode((int)req.CDMFHNGEFCN, req.KGOLCEDGCLA);
        await connection.SendPacket(new PacketChallengeHorizStartNodeScRsp(retcode, manager));
        if (retcode == Retcode.RetSucc) await manager.SendNodeScene();
    }
}

/// <summary>Leave (EMDFCGCFNAF, 10806, empty): the client forgets the node on the reply, then the scene changes.</summary>
[Opcode(CmdIds.EMDFCGCFNAF)]
public sealed class HandlerChallengeHorizLeaveCsReq : PlayerHandler
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player)
    {
        await connection.SendPacket(new PacketChallengeHorizLeaveScRsp());
        await player.GetComponent<ChallengeHorizManager>().LeaveNode();
    }
}

/// <summary>Restart (NBJAKGAFPDA, 10839, empty): fight the current node again.</summary>
[Opcode(CmdIds.NBJAKGAFPDA)]
public sealed class HandlerChallengeHorizRestartCsReq : PlayerHandler
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player)
    {
        var manager = player.GetComponent<ChallengeHorizManager>();
        var retcode = await manager.RestartNode();
        await connection.SendPacket(new PacketChallengeHorizRestartScRsp(retcode, manager));
        if (retcode == Retcode.RetSucc) await manager.SendNodeScene();
    }
}

/// <summary>Rollback (BGHGCAKEKDP, 10809): MKPJMHHJEDP = nodes.</summary>
[Opcode(CmdIds.BGHGCAKEKDP)]
public sealed class HandlerChallengeHorizRollbackCsReq : Handler<BGHGCAKEKDP>
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player, BGHGCAKEKDP req)
    {
        var retcode = await player.GetComponent<ChallengeHorizManager>().Rollback(req.MKPJMHHJEDP);
        await connection.SendPacket(new PacketChallengeHorizRollbackScRsp(retcode));
    }
}

/// <summary>FinishRun (FBGLDEDLPIM, 10832, empty): the manager replies, because the state notifies go first.</summary>
[Opcode(CmdIds.FBGLDEDLPIM)]
public sealed class HandlerChallengeHorizFinishRunCsReq : PlayerHandler
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player)
    {
        await player.GetComponent<ChallengeHorizManager>().FinishRun();
    }
}

/// <summary>ChooseAvatarBuff (OMLNAIPAIGA, 10857): GMIOEGOKAFB = the avatar to bless.</summary>
[Opcode(CmdIds.OMLNAIPAIGA)]
public sealed class HandlerChallengeHorizChooseBuffCsReq : Handler<OMLNAIPAIGA>
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player, OMLNAIPAIGA req)
    {
        var manager = player.GetComponent<ChallengeHorizManager>();
        var retcode = manager.ChooseBuff(req.GMIOEGOKAFB);
        await connection.SendPacket(new PacketChallengeHorizChooseBuffScRsp(retcode, manager));
    }
}

/// <summary>RefreshAvatarBuff (HEAMCIPJFCG, 10813, empty).</summary>
[Opcode(CmdIds.HEAMCIPJFCG)]
public sealed class HandlerChallengeHorizRefreshBuffCsReq : PlayerHandler
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player)
    {
        var manager = player.GetComponent<ChallengeHorizManager>();
        var retcode = manager.RerollBuff();
        await connection.SendPacket(new PacketChallengeHorizRefreshBuffScRsp(retcode, manager));
    }
}

/// <summary>Submit (EFHLINPHEOE, 10818): IOBCIMIPEOM = keep the new result instead of the saved one.</summary>
[Opcode(CmdIds.EFHLINPHEOE)]
public sealed class HandlerChallengeHorizSubmitResultCsReq : Handler<EFHLINPHEOE>
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player, EFHLINPHEOE req)
    {
        var manager = player.GetComponent<ChallengeHorizManager>();
        await connection.SendPacket(new PacketChallengeHorizSubmitResultScRsp(
            manager.HasPendingResult ? Retcode.RetSucc : Retcode.RetChallengeNotDoing));
        await manager.DecidePendingResult(req.IOBCIMIPEOM);
    }
}

/// <summary>Claim (OKGBILEKLBI, 10808): IMNGBHHAKAN = season, JBFGHGAHEIK = reward line group.</summary>
[Opcode(CmdIds.OKGBILEKLBI)]
public sealed class HandlerChallengeHorizTakeRewardCsReq : Handler<OKGBILEKLBI>
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player, OKGBILEKLBI req)
    {
        var (retcode, rewards) = await player.GetComponent<ChallengeHorizManager>()
            .TakeRewards((int)req.IMNGBHHAKAN, (int)req.JBFGHGAHEIK);
        await connection.SendPacket(new PacketChallengeHorizTakeRewardScRsp(retcode, rewards));
    }
}

/// <summary>History (BBBAHNILJPB, 10820): LJMNNBMALLL = player, IMNGBHHAKAN = season.</summary>
[Opcode(CmdIds.BBBAHNILJPB)]
public sealed class HandlerChallengeHorizGetHistoryCsReq : Handler<BBBAHNILJPB>
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player, BBBAHNILJPB req)
    {
        await connection.SendPacket(new PacketChallengeHorizGetHistoryScRsp(req.LJMNNBMALLL, req.IMNGBHHAKAN));
    }
}

/// <summary>GetRecords (DJPGGAPLDNO, 10831, empty): who borrowed the player's support avatars.</summary>
[Opcode(CmdIds.DJPGGAPLDNO)]
public sealed class HandlerChallengeHorizGetSupportRecordsCsReq : PlayerHandler
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player)
    {
        await connection.SendPacket(
            new PacketChallengeHorizGetSupportRecordsScRsp(player.GetComponent<ChallengeHorizManager>()));
    }
}

/// <summary>GetAssistUsage (KBOLKKBMDPF, 10837, empty): which friends can still lend an avatar.</summary>
[Opcode(CmdIds.KBOLKKBMDPF)]
public sealed class HandlerChallengeHorizGetAssistUsageCsReq : PlayerHandler
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player)
    {
        await connection.SendPacket(
            new PacketChallengeHorizGetAssistUsageScRsp(player.GetComponent<ChallengeHorizManager>()));
    }
}

/// <summary>Report (EKKJPECNGFF, 10833): AJDCANKOGBK = the page opened or closed; only acknowledged.</summary>
[Opcode(CmdIds.EKKJPECNGFF)]
public sealed class HandlerChallengeHorizReportCsReq : PlayerHandler
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player)
    {
        await connection.SendPacket(new PacketChallengeHorizReportScRsp());
    }
}
