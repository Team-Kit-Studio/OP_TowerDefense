using Godot;
using System.Collections.Generic;

/// <summary>
/// Сетевой менеджер (autoload). Локальный host-client.
/// Closed — вышли мы сами, HostLeft — мир покинул хост.
/// </summary>
public partial class NetworkManager : Node
{
    public const int Port = 7777;
    public const int MaxPlayers = 4;
    public const string PlayerScenePath = "res://Scenes/Player/Player.tscn";

    [Signal] public delegate void LobbyChangedEventHandler();
    [Signal] public delegate void JoinFailedEventHandler();
    [Signal] public delegate void ClosedEventHandler();
    [Signal] public delegate void HostLeftEventHandler();

    public static NetworkManager Instance { get; private set; }

    private readonly List<long> _peers = new List<long>();
    private bool _active;

    public string LocalNickname = "Игрок";
    public string PendingAddress = "127.0.0.1";
    public bool JoinRequested;

    public bool IsActive { get { return _active; } }
    public int PlayerCount { get { return _peers.Count; } }
    public long LocalId { get { return Multiplayer.GetUniqueId(); } }

    public override void _Ready()
    {
        Instance = this;

        Multiplayer.PeerConnected += OnPeerConnected;
        Multiplayer.PeerDisconnected += OnPeerDisconnected;
        Multiplayer.ConnectionFailed += OnConnectionFailed;
        Multiplayer.ServerDisconnected += OnServerDisconnected;
    }

    public Error HostGame()
    {
        ENetMultiplayerPeer peer = new ENetMultiplayerPeer();
        Error error = peer.CreateServer(Port, MaxPlayers);
        if (error != Error.Ok)
        {
            GD.PushWarning("NetworkManager: сервер не создан — " + error);
            return error;
        }

        Multiplayer.MultiplayerPeer = peer;
        _active = true;
        JoinRequested = false;
        _peers.Clear();
        _peers.Add(1);

        EmitSignal(SignalName.LobbyChanged);
        return Error.Ok;
    }

    public Error JoinGame(string address)
    {
        ENetMultiplayerPeer peer = new ENetMultiplayerPeer();
        Error error = peer.CreateClient(address, Port);
        if (error != Error.Ok)
        {
            GD.PushWarning("NetworkManager: подключение не началось — " + error);
            return error;
        }

        Multiplayer.MultiplayerPeer = peer;
        _active = true;
        return Error.Ok;
    }

    /// <summary>Покидаем мир. Хост сначала предупреждает клиентов, потом закрывает peer.</summary>
    public void Leave()
    {
        if (Multiplayer.IsServer())
            Rpc("HostLeavingRpc");

        ClosePeerDeferred();
    }

    private async void ClosePeerDeferred()
    {
        // Даём прощальному пакету уйти до закрытия соединения.
        await ToSignal(GetTree().CreateTimer(0.15), "timeout");

        Multiplayer.MultiplayerPeer = new OfflineMultiplayerPeer();
        _active = false;
        JoinRequested = false;
        _peers.Clear();
        EmitSignal(SignalName.Closed);
    }

    /// <summary>Хост уходит из мира: клиенты показывают экран сразу, не дожидаясь таймаута.</summary>
    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void HostLeavingRpc()
    {
        EmitSignal(SignalName.HostLeft);
    }

    private void OnPeerConnected(long id)
    {
        if (!Multiplayer.IsServer())
            return;

        if (!_peers.Contains(id))
            _peers.Add(id);

        BroadcastLobby();
        EmitSignal(SignalName.LobbyChanged);
    }

    private void OnPeerDisconnected(long id)
    {
        if (!Multiplayer.IsServer())
            return;

        _peers.Remove(id);
        BroadcastLobby();
        EmitSignal(SignalName.LobbyChanged);
    }

    private void BroadcastLobby()
    {
        Rpc("UpdateLobby", string.Join(",", _peers));
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void UpdateLobby(string packed)
    {
        _peers.Clear();
        if (packed.Length > 0)
        {
            string[] parts = packed.Split(',');
            foreach (string part in parts)
                _peers.Add(long.Parse(part));
        }

        EmitSignal(SignalName.LobbyChanged);
    }

    private void OnConnectionFailed()
    {
        GD.PushWarning("NetworkManager: хост не ответил");
        Multiplayer.MultiplayerPeer = new OfflineMultiplayerPeer();
        _active = false;
        JoinRequested = false;
        EmitSignal(SignalName.JoinFailed);
    }

    /// <summary>Соединение оборвалось само: хост закрыл игру или пропал.</summary>
    private void OnServerDisconnected()
    {
        GD.PushWarning("NetworkManager: соединение с хостом потеряно");
        Multiplayer.MultiplayerPeer = new OfflineMultiplayerPeer();
        _active = false;
        JoinRequested = false;
        _peers.Clear();
        EmitSignal(SignalName.HostLeft);
    }
}