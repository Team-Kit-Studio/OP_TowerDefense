using Godot;

/// <summary>
/// Сетевая игровая сцена: спавн игроков, HUD, экран проигрыша.
/// Хост создаёт себе игрока сразу, клиент — после ReportReady.
/// </summary>
public partial class Game : Godot.Node3D
{
    [ExportSubgroup("Путь к сцене главного меню")]
    [Export] public string MenuScenePath = "res://Scenes/Main_Menu/Main_menu.tscn";

    [ExportSubgroup("Путь к сцене проигрыша")]
    [Export] public string LoseScenePath = "res://Scenes/Levels/Lose.tscn";

    private NetworkManager _network;
    private Godot.Node3D _players;
    private MainBaseScript _base;
    private Label _status;
    private bool _joining;
    private float _hudTimer;

    public override void _Ready()
    {
        _network = NetworkManager.Instance;
        _players = GetNode<Godot.Node3D>("Players");
        _base = GetTree().GetFirstNodeInGroup("base") as MainBaseScript;

        if (_base != null)
            _base.BaseDestroyed += OnBaseDestroyed;

        CreateHud();

        Multiplayer.PeerDisconnected += OnPeerDisconnected;

        if (_network != null)
        {
            _network.LobbyChanged += UpdateHud;
            _network.Closed += OnClosed;
        }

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
            SpawnPlayerFor(1);
        }

        UpdateHud();
    }

    public override void _ExitTree()
    {
        if (_base != null)
            _base.BaseDestroyed -= OnBaseDestroyed;

        Multiplayer.PeerDisconnected -= OnPeerDisconnected;
        Multiplayer.ConnectedToServer -= OnConnectedToServer;

        if (_network != null)
        {
            _network.LobbyChanged -= UpdateHud;
            _network.Closed -= OnClosed;
            _network.JoinFailed -= OnJoinFailed;
        }
    }

    public override void _Process(double delta)
    {
        _hudTimer -= (float)delta;
        if (_hudTimer > 0.0f)
            return;

        _hudTimer = 0.25f;
        UpdateHud();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_cancel"))
        {
            if (_network != null && _network.IsActive)
                _network.Leave();
            else
                GetTree().ChangeSceneToFile(MenuScenePath);
        }
    }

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
            Godot.Node3D existingPlayer = child as Godot.Node3D;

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

        int slot = _players.GetChildCount();
        Vector3 position = new Vector3(slot * 2.0f, 1.0f, 0.0f);

        Rpc("SpawnPlayerRpc", peerId, position);
    }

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

        Godot.Node3D player = scene.Instantiate<Godot.Node3D>();
        player.Name = "Player_" + peerId;
        player.SetMultiplayerAuthority((int)peerId);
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

    /// <summary>Свой собственный выход: уходим в меню. Выход хоста обрабатывает Player.</summary>
    private void OnClosed()
    {
        GetTree().ChangeSceneToFile(MenuScenePath);
    }

        /// <summary>База разрушена: показываем экран проигрыша всем игрокам.</summary>
    private void OnBaseDestroyed()
    {
        if (!Multiplayer.IsServer())
            return;

        Rpc("ShowLoseScreenRpc");
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ShowLoseScreenRpc()
    {
        foreach (Node node in _players.GetChildren())
        {
            Player player = node as Player;
            if (player != null)
                player.ShowLoseScreen();
        }
    }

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

        if (_base == null)
            _base = GetTree().GetFirstNodeInGroup("base") as MainBaseScript;

        if (_base != null)
            _status.Text += "     База: " + _base.CurrentHealth + " / " + _base.MaxHealthValue;
    }
}