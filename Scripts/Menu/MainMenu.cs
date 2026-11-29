using Godot;
using System.Net;
using System.Net.Sockets;

/// <summary>
/// Главное меню: одиночная игра, мультиплеер, выход.
/// Три экрана переключаются через Visible, без смены сцен.
/// Подключение к хосту только запоминается здесь — выполняется уже в игровой сцене.
/// </summary>
public partial class MainMenu : Control
{
    private const string SingleScenePath = "res://Scenes/Levels/test.tscn";
    private const string GameScenePath = "res://Scenes/Levels/Game.tscn";

    private Control _main;
    private Control _multiplayer;
    private Control _join;
    private Label _status;
    private Label _joinStatus;
    private LineEdit _address;
    private LineEdit _nicknameInput;
    private NetworkManager _network;
    private string _localAddress = "127.0.0.1";

    public override void _Ready()
    {
        _network = NetworkManager.Instance;
        _localAddress = GetLocalAddress();

        // Экраны теперь Control, а не VBoxContainer.
        _main = GetNode<Control>("MainScreen");
        _multiplayer = GetNode<Control>("MultiplayerScreen");
        _join = GetNode<Control>("JoinScreen");

        Button singleBtn = GetNode<Button>("MainScreen/SinglePlayer");
        Button multiBtn = GetNode<Button>("MainScreen/Multiplayer");
        Button quitBtn = GetNode<Button>("MainScreen/Quit");

        Button createBtn = GetNode<Button>("MultiplayerScreen/CreateRoom");
        Button joinBtn = GetNode<Button>("MultiplayerScreen/JoinRoom");
        Button backToMainBtn = GetNode<Button>("MultiplayerScreen/Back");

        Button connectBtn = GetNode<Button>("JoinScreen/Connect");
        Button backToMultiBtn = GetNode<Button>("JoinScreen/Back");

        _status = GetNode<Label>("MultiplayerScreen/Status");
        _joinStatus = GetNodeOrNull<Label>("JoinScreen/Status");
        _address = GetNode<LineEdit>("JoinScreen/Address");
        _nicknameInput = GetNode<LineEdit>("MainScreen/NickName_Input/NicknameInput");

        singleBtn.Pressed += OnSinglePlayer;
        multiBtn.Pressed += OnMultiplayer;
        quitBtn.Pressed += OnQuit;

        createBtn.Pressed += OnCreate;
        joinBtn.Pressed += OnJoin;
        backToMainBtn.Pressed += () => ShowScreen(_main);

        connectBtn.Pressed += OnConnect;
        backToMultiBtn.Pressed += OnBackFromJoin;

        _address.TextSubmitted += (_) => OnConnect();
        _address.TextChanged += OnAddressChanged;

        if (_network != null)
        {
            _network.LobbyChanged += OnLobbyChanged;
            _network.JoinFailed += OnJoinFailed;
            _network.Closed += OnClosed;
        }

        ShowScreen(_main);
    }

    public override void _ExitTree()
    {
        if (_network != null)
        {
            _network.LobbyChanged -= OnLobbyChanged;
            _network.JoinFailed -= OnJoinFailed;
            _network.Closed -= OnClosed;
        }
    }

    private void ShowScreen(Control screen)
    {
        _main.Visible = screen == _main;
        _multiplayer.Visible = screen == _multiplayer;
        _join.Visible = screen == _join;

        if (screen == _multiplayer)
            _status.Text = "Твой IP: " + _localAddress + " — сообщи его второму игроку";

        if (screen == _join)
            OnAddressChanged(_address.Text);
    }

    /// <summary>
    /// Подсказка под полем адреса: показываем свой IP и отмечаем,
    /// если введён именно он (это режим теста на одной машине).
    /// </summary>
    private void OnAddressChanged(string text)
    {
        if (_joinStatus == null)
            return;

        string trimmed = text.Trim();

        if (trimmed.Length == 0)
        {
            _joinStatus.Text = "Твой IP: " + _localAddress + " — впиши адрес хоста, а не свой";
            return;
        }

        if (trimmed == _localAddress || trimmed == "127.0.0.1" || trimmed == "localhost")
        {
            _joinStatus.Text = "Это твой собственный адрес — подойдёт для теста в двух окнах";
            return;
        }

        _joinStatus.Text = "Подключимся к " + trimmed + "   (твой IP: " + _localAddress + ")";
    }

    private string ReadNickname()
    {
        string text = _nicknameInput.Text.Trim();
        return string.IsNullOrEmpty(text) ? "Игрок" : text;
    }

    private void OnSinglePlayer()
    {
        if (_network != null)
        {
            _network.LocalNickname = ReadNickname();
            if (_network.IsActive)
                _network.Leave();
        }

        GetTree().ChangeSceneToFile(SingleScenePath);
    }

    private void OnMultiplayer()
    {
        ShowScreen(_multiplayer);
    }

    private void OnQuit()
    {
        GetTree().Quit();
    }

    private void OnCreate()
    {
        if (_network == null)
            return;

        _network.LocalNickname = ReadNickname();

        Error error = _network.HostGame();
        if (error != Error.Ok)
        {
            _status.Text = "Не удалось создать комнату: " + error;
            return;
        }

        GetTree().ChangeSceneToFile(GameScenePath);
    }

    private void OnJoin()
    {
        ShowScreen(_join);
    }

    private void OnBackFromJoin()
    {
        if (_network != null && _network.IsActive)
            _network.Leave();

        ShowScreen(_multiplayer);
    }

    private void OnConnect()
    {
        if (_network == null)
            return;

        _network.LocalNickname = ReadNickname();

        string text = _address.Text.Trim();
        if (string.IsNullOrEmpty(text))
        {
            if (_joinStatus != null)
                _joinStatus.Text = "Введите адрес";
            return;
        }

        // Сначала грузим уровень, подключаться будем уже оттуда —
        // иначе обновления хоста придут в узлы, которых ещё нет.
        _network.PendingAddress = text;
        _network.JoinRequested = true;
        GetTree().ChangeSceneToFile(GameScenePath);
    }

    private void OnLobbyChanged()
    {
        // Подключение теперь идёт из игровой сцены.
    }

    private void OnJoinFailed()
    {
        if (_join.Visible && _joinStatus != null)
            _joinStatus.Text = "Хост не ответил. Проверьте адрес и брандмауэр.";
    }

    private void OnClosed()
    {
        if (_multiplayer.Visible || _join.Visible)
            ShowScreen(_main);
    }

    private static string GetLocalAddress()
    {
        try
        {
            foreach (IPAddress address in Dns.GetHostAddresses(Dns.GetHostName()))
            {
                if (address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address))
                    return address.ToString();
            }
        }
        catch (System.Exception)
        {
        }

        return "127.0.0.1";
    }
}