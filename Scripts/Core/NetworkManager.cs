using Godot;
using System.Collections.Generic;

/// <summary>
/// Сетевой менеджер (autoload). Локальный host-client:
/// один игрок поднимает сервер, остальные подключаются по IP.
/// Живёт на всех машинах по пути /root/NetworkManager.
/// </summary>
public partial class NetworkManager : Node
{
    public const int Port = 7777;
    public const int MaxPlayers = 4;
    public const string PlayerScenePath = "res://Scenes/Player/Player.tscn";

    [Signal] public delegate void LobbyChangedEventHandler();
    [Signal] public delegate void JoinFailedEventHandler();
    [Signal] public delegate void ClosedEventHandler();

    public static NetworkManager Instance { get; private set; }

    private readonly List<long> _peers = new List<long>();
    private bool _active;

    /// <summary>Ник текущего игрока. Заполняется в меню до старта игры.</summary>
    public string LocalNickname = "Игрок";

    /// <summary>Адрес хоста. Подключение выполняется уже из игровой сцены.</summary>
    public string PendingAddress = "127.0.0.1";

    /// <summary>Меню попросило подключиться. Сбрасывается в игровой сцене.</summary>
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

    /// <summary>Поднимает сервер и делает нас хостом. Хост всегда имеет id 1.</summary>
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

    /// <summary>Подключается к хосту. Результат придёт сигналами.</summary>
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

    /// <summary>Закрывает соединение и возвращает игру в офлайн.</summary>
    public void Leave()
    {
        Multiplayer.MultiplayerPeer = new OfflineMultiplayerPeer();
        _active = false;
        JoinRequested = false;
        _peers.Clear();
        EmitSignal(SignalName.Closed);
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

    // Список id передаём строкой через запятую — просто и без возни с типами Variant.
    private void BroadcastLobby()
    {
        Rpc("UpdateLobby", string.Join(",", _peers));
    }

    /// <summary>Хост рассылает актуальный список игроков всем клиентам.</summary>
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

    private void OnServerDisconnected()
    {
        GD.PushWarning("NetworkManager: хост закрыл игру");
        Multiplayer.MultiplayerPeer = new OfflineMultiplayerPeer();
        _active = false;
        JoinRequested = false;
        _peers.Clear();
        EmitSignal(SignalName.Closed);
    }
}