using Godot;

/// <summary>
/// Сетевая игровая сцена.
/// Хост попадает сюда сразу после создания комнаты и мгновенно получает игрока.
/// Клиент попадает сюда по запросу из меню, подключается и сообщает о готовности —
/// только тогда сервер создаёт ему персонажа. Спавн идёт через RPC.
/// </summary>
public partial class Game : Node3D
{
    /// <summary>Путь к сцене главного меню.</summary>
    [Export] public string MenuScenePath = "res://Scenes/Main_Menu/test_menu.tscn";

    private NetworkManager _network;
    private Node3D _players;
    private Label _status;
    private bool _joining;

    public override void _Ready()
    {
        _network = NetworkManager.Instance;
        _players = GetNode<Node3D>("Players");

        CreateHud();

        Multiplayer.PeerDisconnected += OnPeerDisconnected;

        if (_network != null)
        {
            _network.LobbyChanged += UpdateHud;
            _network.Closed += OnClosed;
        }

        // Роль определяем по запросу из меню, а не по Multiplayer.IsServer():
        // без сети IsServer() тоже возвращает true.
        if (_network != null && _network.JoinRequested)
        {
            _network.JoinRequested = false;
            _joining = true;

            Multiplayer.ConnectedToServer += OnConnectedToServer;
            _network.JoinFailed += OnJoinFailed;

            Error error = _network.JoinGame(_network.PendingAddress);
            if (error != Error.Ok)
            {
                GD.PushError("Game: подключение не началось — " + error);
                GetTree().ChangeSceneToFile(MenuScenePath);
            }
        }
        else
        {
            // Хост уже поднял сервер в меню. Либо сцену открыли напрямую (F6) —
            // тогда это одиночный запуск, и игрок создастся локально.
            SpawnPlayerFor(1);
        }

        UpdateHud();
    }

    public override void _ExitTree()
    {
        Multiplayer.PeerDisconnected -= OnPeerDisconnected;
        Multiplayer.ConnectedToServer -= OnConnectedToServer;

        if (_network != null)
        {
            _network.LobbyChanged -= UpdateHud;
            _network.Closed -= OnClosed;
            _network.JoinFailed -= OnJoinFailed;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_cancel"))
        {
            if (_network != null && _network.IsActive)
                _network.Leave();          // переход в меню сделает OnClosed
            else
                GetTree().ChangeSceneToFile(MenuScenePath);
        }
    }

    /// <summary>Соединение установлено — сообщаем серверу, что мы готовы к спавну.</summary>
    private void OnConnectedToServer()
    {
        RpcId(1, "ReportReady");
        UpdateHud();
    }

    private void OnJoinFailed()
    {
        GD.PushWarning("Game: хост не ответил, возвращаемся в меню");
        GetTree().ChangeSceneToFile(MenuScenePath);
    }

    /// <summary>
    /// Клиент готов. Сервер отдаёт ему всех, кто уже в мире,
    /// и создаёт его самого у всех участников.
    /// </summary>
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReportReady()
    {
        if (!Multiplayer.IsServer())
            return;

        long newcomer = Multiplayer.GetRemoteSenderId();

        foreach (Node child in _players.GetChildren())
        {
            long existing = ParseId(child.Name);
            Node3D existingPlayer = child as Node3D;

            if (existing > 0 && existingPlayer != null)
                RpcId(newcomer, "SpawnPlayerRpc", existing, existingPlayer.Position);
        }

        SpawnPlayerFor(newcomer);
    }

    private void SpawnPlayerFor(long peerId)
    {
        if (!Multiplayer.IsServer())
            return;

        if (_players.HasNode("Player_" + peerId))
            return;

        // Слот считаем по числу уже созданных игроков, а не по peer id:
        // у клиентов id — случайное большое число, а не 2, 3, 4.
        int slot = _players.GetChildCount();
        Vector3 position = new Vector3(slot * 2.0f, 1.0f, 0.0f);

        Rpc("SpawnPlayerRpc", peerId, position);
    }

    /// <summary>Создаёт игрока одинаково на всех машинах: имя, права и позиция совпадают.</summary>
    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SpawnPlayerRpc(long peerId, Vector3 position)
    {
        if (_players.HasNode("Player_" + peerId))
            return;

        PackedScene scene = GD.Load<PackedScene>(NetworkManager.PlayerScenePath);
        if (scene == null)
        {
            GD.PushError("Game: не найдена сцена игрока " + NetworkManager.PlayerScenePath);
            return;
        }

        Node3D player = scene.Instantiate<Node3D>();
        player.Name = "Player_" + peerId;
        player.SetMultiplayerAuthority((int)peerId);

        // Позиция локальная, относительно узла Players.
        player.Position = position;
        _players.AddChild(player);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RemovePlayerRpc(long peerId)
    {
        Node player = _players.GetNodeOrNull("Player_" + peerId);
        if (player != null)
            player.QueueFree();
    }

    private void OnPeerDisconnected(long id)
    {
        if (Multiplayer.IsServer())
            Rpc("RemovePlayerRpc", id);

        UpdateHud();
    }

    private void OnClosed()
    {
        GetTree().ChangeSceneToFile(MenuScenePath);
    }

    /// <summary>Достаёт peer id из имени узла вида Player_2.</summary>
    private static long ParseId(string nodeName)
    {
        int index = nodeName.LastIndexOf('_');
        if (index < 0 || index + 1 >= nodeName.Length)
            return -1;

        long value;
        if (long.TryParse(nodeName.Substring(index + 1), out value))
            return value;

        return -1;
    }

    private void CreateHud()
    {
        CanvasLayer layer = new CanvasLayer();
        AddChild(layer);

        _status = new Label();
        _status.Position = new Vector2(20.0f, 20.0f);
        _status.AddThemeFontSizeOverride("font_size", 18);
        layer.AddChild(_status);
    }

    private void UpdateHud()
    {
        if (_status == null || _network == null)
            return;

        string role = _joining ? "клиент" : "хост";
        _status.Text = "Ты " + role + " (id " + _network.LocalId + ")     игроков: " + _network.PlayerCount;
    }
}