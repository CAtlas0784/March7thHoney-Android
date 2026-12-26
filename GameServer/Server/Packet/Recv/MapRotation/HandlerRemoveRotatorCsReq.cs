using March7thHoney.GameServer.Game.Scene.Component;
using March7thHoney.GameServer.Server.Packet.Send.MapRotation;
using March7thHoney.Kcp;
using March7thHoney.Proto;

namespace March7thHoney.GameServer.Server.Packet.Recv.MapRotation;

[Opcode(CmdIds.RemoveRotatorCsReq)]
public class HandlerRemoveRotatorCsReq : Handler<RemoveRotatorCsReq>
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player, RemoveRotatorCsReq req)
    {
        // The request's only field is the RotaterData of the volume to take back.
        var rotater = req.JJBDGCGPPFI;
        var region = player.SceneInstance == null ? null : RotatableRegionSceneComponent.Of(player.SceneInstance);
        if (rotater == null || region?.Remove((int)rotater.GroupId, (int)rotater.InstanceId) != true)
        {
            // The client passes over this retcode without an error message.
            await connection.SendPacket(new PacketRemoveRotaterScRsp(Retcode.RetMapRotationRotaterNotDeployed));
            return;
        }

        await connection.SendPacket(new PacketRemoveRotaterScRsp(rotater, region.Energy,
            RotatableRegionSceneComponent.MaxEnergy));
    }
}
