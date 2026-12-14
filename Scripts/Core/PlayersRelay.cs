using Godot;

/// <summary>
/// Приёмник состояния игроков. Живёт на узле Players, который есть у всех
/// с момента загрузки сцены — пакеты не теряются, пока игрок ещё не создан.
/// </summary>
public partial class PlayersRelay : Godot.Node3D
{
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false,
         TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    public void PushState(long peerId, Vector3 position, Vector3 rotation, float speed, bool onFloor,
                          string nickname, int health, bool dead, int hitId)
    {
        if (Multiplayer.GetRemoteSenderId() != peerId)
            return;

        Player player = GetNodeOrNull<Player>("Player_" + peerId);
        if (player == null)
            return;

        player.ApplyNetworkState(position, rotation, speed, onFloor, nickname, health, dead, hitId);
    }

    /// <summary>Удар игрока — событие редкое, шлём надёжно. Ищем через группу, а не по пути.</summary>
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    public void PushAttack(long peerId, int kind)
    {
        if (Multiplayer.GetRemoteSenderId() != peerId)
            return;

        Player target = null;
        foreach (Node node in GetTree().GetNodesInGroup("player"))
        {
            Player player = node as Player;
            if (player != null && player.GetMultiplayerAuthority() == peerId)
            {
                target = player;
                break;
            }
        }

        if (target == null)
            return;

        target.PlayNetworkAttack(kind);
    }
}