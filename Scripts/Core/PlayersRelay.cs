using Godot;

/// <summary>
/// Приёмник состояния игроков. Живёт на узле Players, который существует
/// у всех участников с момента загрузки сцены — поэтому пакеты не теряются
/// с ошибкой «узел не найден», пока конкретный игрок ещё не создан.
/// </summary>
public partial class PlayersRelay : Node3D
{
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false,
         TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    public void PushState(long peerId, Vector3 position, Vector3 rotation, float speed, bool onFloor,
                          string nickname, int health, bool dead, int hitId)
    {
        // Состояние игрока имеет право присылать только его владелец.
        if (Multiplayer.GetRemoteSenderId() != peerId)
            return;

        Player player = GetNodeOrNull<Player>("Player_" + peerId);
        if (player == null)
            return;   // игрок ещё не создан — просто пропускаем этот кадр

        player.ApplyNetworkState(position, rotation, speed, onFloor, nickname, health, dead, hitId);
    }

    /// <summary>Удар — событие редкое, шлём надёжно, а не в потоке состояния.</summary>
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    public void PushAttack(long peerId, int kind)
    {
        if (Multiplayer.GetRemoteSenderId() != peerId)
            return;

        Player player = GetNodeOrNull<Player>("Player_" + peerId);
        if (player == null)
            return;

        player.PlayNetworkAttack(kind);
    }
}