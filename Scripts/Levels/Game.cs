using Godot;
using System.Collections.Generic;

/// <summary>
/// Игровая сцена: один мир, сеть включается из игрового меню.
/// Esc — игровое меню, база разрушена — меню проигрыша,
/// перезапуск по подтверждению всех игроков.
/// Маркеры спавна поднимаются под масштаб персонажа.
/// При подключении нового клиента сервер рассылает ему всех живых врагов.
/// Фоновая музыка играет по кругу (назначается в инспекторе).
/// </summary>
public partial class Game : Godot.Node3D
{
    [ExportSubgroup("Путь к сцене главного меню")]
    [Export] public string MenuScenePath = "res://Scenes/Menu/Main_menu.tscn";

    [ExportSubgroup("Сцена игрового меню (Esc)")]
    [Export] public PackedScene PauseMenuScene;

    [ExportSubgroup("Сцена меню проигрыша")]
    [Export] public PackedScene LoseMenuScene;

    [ExportSubgroup("Точка появления игроков")]
    [Export] public NodePath SpawnPointPath = "PlayerSpawn";

    [ExportSubgroup("Фоновая музыка (назначить в инспекторе)")]
    [Export] public AudioStream BackgroundMusic;

    private NetworkManager _network;
    private Godot.Node3D _players;
    private MainBaseScript _base;
    private EnemiesRelay _enemiesRelay;
    private Label _status;
    private CanvasLayer _menuLayer;
    private AudioStreamPlayer _musicPlayer;

    private GameMenu _pauseMenu;
    private LoseMenu _loseMenu;
    private bool _pauseOpen;
    private bool _loseOpen;
    private bool _hostLeft;
    private bool _joining;
    private bool _connectedSubscribed;
    private float _hudTimer;

    private float _slotScale = 1.0f;
    private bool _spawnScaleApplied;

    private readonly HashSet<long> _restartVotes = new HashSet<long>();

    /// <summary>Открыто игровое меню или меню проигрыша — ввод игрока блокируется.</summary>
    public bool IsMenuOpen
    {
        get { return _pauseOpen || _loseOpen; }
    }

    public override void _Ready()
    {
        AddToGroup("game");

        _network = NetworkManager.Instance;
        _players = GetNode<Godot.Node3D>("Players");
        _base = GetTree().GetFirstNodeInGroup("base") as MainBaseScript;
        _enemiesRelay = GetTree().GetFirstNodeInGroup("enemies") as EnemiesRelay;

        if (_base != null)
            _base.BaseDestroyed += OnBaseDestroyed;

        _menuLayer = new CanvasLayer();
        _menuLayer.Name = "MenuLayer";
        _menuLayer.Layer = 10;
        AddChild(_menuLayer);

        // Фоновая музыка: создаётся кодом, играет по кругу.
        if (BackgroundMusic != null)
        {
            _musicPlayer = new AudioStreamPlayer();
            _musicPlayer.Stream = BackgroundMusic;
            _musicPlayer.VolumeDb = -10.0f;
            _musicPlayer.Bus = "Master";
            AddChild(_musicPlayer);
            _musicPlayer.Play();
        }

        CreateHud();

        Multiplayer.PeerDisconnected += OnPeerDisconnected;

        if (_network != null)
        {
            _network.LobbyChanged += UpdateHud;
            _network.Closed += OnClosed;
            _network.HostLeft += OnHostLeft;
        }

        if (_network != null && _network.JoinRequested)
        {
            _network.JoinRequested = false;
            _joining = true;

            Multiplayer.ConnectedToServer += OnConnectedToServer;
            _connectedSubscribed = true;
            _network.JoinFailed += OnJoinFailed;

            Error error = _network.JoinGame(_network.PendingAddress);
            if (error != Error.Ok)
            {
                GD.PushError("Game: подключение не началось — " + error);
                GetTree().ChangeSceneToFile(MenuScenePath);
            }
        }
        else if (_network != null && _network.IsActive && !Multiplayer.IsServer())
        {
            _joining = true;
            RpcId(1, "ReportReady");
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

        // Отписываемся только если реально подписывались, иначе Godot ругается.
        if (_connectedSubscribed)
        {
            Multiplayer.ConnectedToServer -= OnConnectedToServer;
            _connectedSubscribed = false;
        }

        if (_network != null)
        {
            _network.LobbyChanged -= UpdateHud;
            _network.Closed -= OnClosed;
            _network.HostLeft -= OnHostLeft;
            _network.JoinFailed -= OnJoinFailed;
        }

        if (_musicPlayer != null)
        {
            _musicPlayer.Stop();
            _musicPlayer.QueueFree();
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

    /// <summary>Esc обрабатываем до GUI, иначе сфокусированная кнопка съедает клавишу.</summary>
    public override void _Input(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_cancel"))
        {
            TogglePauseMenu();
            GetViewport().SetInputAsHandled();
        }
    }

    // ---------- игровое меню ----------

    public void TogglePauseMenu()
    {
        if (_loseOpen || _hostLeft)
            return;

        if (_pauseOpen)
            ClosePauseMenu();
        else
            OpenPauseMenu();
    }

    private void OpenPauseMenu()
    {
        if (PauseMenuScene == null)
        {
            GD.PushWarning("Game: не назначена сцена игрового меню");
            return;
        }

        if (_pauseMenu == null)
        {
            _pauseMenu = PauseMenuScene.Instantiate<GameMenu>();
            _pauseMenu.OwnerGame = this;
            _menuLayer.AddChild(_pauseMenu);
        }

        SetMenuVisible(_pauseMenu, true);
        _pauseOpen = true;
        UpdateMouseMode();
    }

    public void ClosePauseMenu()
    {
        SetMenuVisible(_pauseMenu, false);

        _pauseOpen = false;
        UpdateMouseMode();
    }

    /// <summary>CanvasLayer не наследует visible родителя — гасим и корень, и вложенные канвы.</summary>
    private static void SetMenuVisible(Control root, bool visible)
    {
        if (root == null)
            return;

        root.Visible = visible;

        foreach (Node child in root.GetChildren())
        {
            if (child is CanvasLayer layer)
                layer.Visible = visible;
        }
    }

    // ---------- меню проигрыша ----------

    private void OnBaseDestroyed()
    {
        if (!Multiplayer.IsServer())
            return;

        Rpc("ShowLoseRpc");
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ShowLoseRpc()
    {
        ClosePauseMenu();

        if (LoseMenuScene == null)
        {
            GD.PushWarning("Game: не назначена сцена меню проигрыша");
            return;
        }

        if (_loseMenu == null)
        {
            _loseMenu = LoseMenuScene.Instantiate<LoseMenu>();
            _loseMenu.OwnerGame = this;
            _menuLayer.AddChild(_loseMenu);
        }

        SetMenuVisible(_loseMenu, true);
        _loseOpen = true;
        UpdateMouseMode();
        BroadcastRestartStatus();
    }

    // ---------- перезапуск по согласию всех ----------

    public void ConfirmRestart()
    {
        if (Multiplayer.IsServer())
            AddRestartVote(1);
        else
            RpcId(1, "ConfirmRestartRpc");
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ConfirmRestartRpc()
    {
        if (!Multiplayer.IsServer())
            return;

        AddRestartVote(Multiplayer.GetRemoteSenderId());
    }

    private void AddRestartVote(long peerId)
    {
        _restartVotes.Add(peerId);
        BroadcastRestartStatus();

        if (_restartVotes.Count >= CountPlayers())
            Rpc("RestartWorldRpc");
    }

    private void BroadcastRestartStatus()
    {
        if (Multiplayer.IsServer())
            Rpc("UpdateRestartStatusRpc", _restartVotes.Count, CountPlayers());
    }

    /// <summary>Считает только реальных игроков (узлы с именем Player_*).</summary>
    private int CountPlayers()
    {
        int count = 0;
        foreach (Node child in _players.GetChildren())
        {
            if (child.Name.ToString().StartsWith("Player_"))
                count++;
        }
        return count;
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void UpdateRestartStatusRpc(int votes, int total)
    {
        if (_loseMenu != null)
            _loseMenu.SetStatus(votes, total);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RestartWorldRpc()
    {
        string path = GetTree().CurrentScene.SceneFilePath;
        GetTree().CallDeferred("change_scene_to_file", path);
    }

    // ---------- выход ----------

    public void LeaveToMenu()
    {
        if (_musicPlayer != null)
            _musicPlayer.Stop();

        if (_network != null && _network.IsActive)
            _network.Leave();
        else
            GetTree().ChangeSceneToFile(MenuScenePath);
    }

    public void QuitGame()
    {
        GetTree().Quit();
    }

    private void OnHostLeft()
    {
        _hostLeft = true;
        ClosePauseMenu();
        UpdateMouseMode();
    }

    private void OnClosed()
    {
        GetTree().ChangeSceneToFile(MenuScenePath);
    }

    // ---------- мышь ----------

    private Player LocalPlayer()
    {
        foreach (Node node in GetTree().GetNodesInGroup("player"))
        {
            Player player = node as Player;
            if (player != null && player.GetMultiplayerAuthority() == Multiplayer.GetUniqueId())
                return player;
        }
        return null;
    }

    private void UpdateMouseMode()
    {
        Player local = LocalPlayer();
        bool blocked = _pauseOpen || _loseOpen || _hostLeft || (local != null && local.IsDead);

        Input.MouseMode = blocked ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
    }

    // ---------- спавн игроков и масштаб ----------

    /// <summary>Поднимает маркеры спавна под рост персонажа, взяв масштаб из самого игрока.</summary>
    private void ApplySpawnScale(float s)
    {
        if (_spawnScaleApplied || s <= 0.0f)
            return;

        _spawnScaleApplied = true;
        _slotScale = s;

        Node3D points = GetNodeOrNull<Node3D>("SpawnPoints");
        if (points != null)
        {
            foreach (Node child in points.GetChildren())
            {
                if (child is Node3D marker)
                    marker.Position = new Vector3(marker.Position.X, marker.Position.Y * s, marker.Position.Z);
            }
        }

        Node3D playerSpawn = GetNodeOrNull<Node3D>(SpawnPointPath);
        if (playerSpawn != null)
            playerSpawn.Position = new Vector3(playerSpawn.Position.X, playerSpawn.Position.Y * s, playerSpawn.Position.Z);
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

        // Рассылаем новому клиенту всех живых врагов, чтобы он увидел уже идущую волну.
        if (_enemiesRelay != null)
            _enemiesRelay.SyncEnemiesTo(newcomer);
    }

    private void SpawnPlayerFor(long peerId)
    {
        if (!Multiplayer.IsServer())
            return;

        if (_players.HasNode("Player_" + peerId))
            return;

        Node3D marker = GetNodeOrNull<Node3D>(SpawnPointPath);
        Vector3 anchor = marker != null ? marker.GlobalPosition : Vector3.Zero;

        int slot = CountPlayers();
        Vector3 position = anchor + new Vector3(slot * 2.0f * _slotScale, 0.0f, 0.0f);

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
        player.AddToGroup("Players");
        _players.AddChild(player);

        ApplySpawnScale(player.Scale.X);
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
        {
            Rpc("RemovePlayerRpc", id);
            _restartVotes.Remove(id);
            BroadcastRestartStatus();
        }

        UpdateHud();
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

    // ---------- HUD ----------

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

        string role = _joining ? "клиент" : (_network.IsActive ? "хост" : "одиночный");
        _status.Text = "Ты " + role + " (id " + _network.LocalId + ")     игроков: " + _network.PlayerCount;

        if (_base == null)
            _base = GetTree().GetFirstNodeInGroup("base") as MainBaseScript;

        if (_base != null)
            _status.Text += "     База: " + _base.CurrentHealth + " / " + _base.MaxHealthValue;
    }
}