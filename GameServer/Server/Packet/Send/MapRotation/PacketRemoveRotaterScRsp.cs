using March7thHoney.Kcp;
using March7thHoney.Proto;

namespace March7thHoney.GameServer.Server.Packet.Send.MapRotation;

public class PacketRemoveRotaterScRsp : BasePacket
{
    /// <summary>The client collapses the bridge of the echoed volume and shows the pool given here.</summary>
    public PacketRemoveRotaterScRsp(RotaterData rotater, int curNum, int maxNum) : base(CmdIds.RemoveRotaterScRsp)
    {
        SetData(new RemoveRotaterScRsp
        {
            EnergyInfo = new RotaterEnergyInfo
            {
                CurNum = (uint)curNum,
                MaxNum = (uint)maxNum
            },
            RotaterData = new RotaterData
            {
                GroupId = rotater.GroupId,
                InstanceId = rotater.InstanceId
            }
        });
    }

    public PacketRemoveRotaterScRsp(Retcode retcode) : base(CmdIds.RemoveRotaterScRsp)
    {
        SetData(new RemoveRotaterScRsp { Retcode = (uint)retcode });
    }
}
