using Godot;

/// <summary>
/// Главное меню: один мир. «Играть» запускает одиночный мир,
/// «Присоединиться» открывает экран ввода IP и подключает к чужому LAN-миру.
/// Хостинг включается в игровом меню («Открыть для сети»).
/// Экраны и узлы назначаются в инспекторе через экспорты.
/// </summary>
public partial class MainMenu : Control
{
    [ExportSubgroup("Путь к игровой сцене")]
    [Export] public string GameScenePath = "res://Scenes/Levels/Game.tscn";

    [ExportGroup("Экраны")]

    [Export] public Control MainScreen;
    [Export] public Control JoinScreen;

    [ExportGroup("Главный экран")]

    [Export] public Button PlayButton;
    [Export] public Button JoinButton;
    [Export] public Button QuitButton;
    [Export] public LineEdit NicknameField;

    [ExportGroup("Экран подключения")]

    [Export] public LineEdit AddressField;
    [Export] public Button ConnectButton;
    [Export] public Button JoinBackButton;
    [Export] public Label JoinStatus;

    public override void _Ready()
    {
        Input.MouseMode = Input.MouseModeEnum.Visible;

        ShowMain();

        if (PlayButton != null)
            PlayButton.Pressed += OnPlay;

        if (JoinButton != null)
            JoinButton.Pressed += ShowJoin;

        if (QuitButton != null)
            QuitButton.Pressed += () => GetTree().Quit();

        if (ConnectButton != null)
            ConnectButton.Pressed += OnConnect;

        if (JoinBackButton != null)
            JoinBackButton.Pressed += ShowMain;
    }

    private void ShowMain()
    {
        if (MainScreen != null)
            MainScreen.Visible = true;
        if (JoinScreen != null)
            JoinScreen.Visible = false;
    }

    private void ShowJoin()
    {
        if (MainScreen != null)
            MainScreen.Visible = false;
        if (JoinScreen != null)
            JoinScreen.Visible = true;

        SetJoinStatus("");
    }

    private void OnPlay()
    {
        SaveNickname();

        if (NetworkManager.Instance != null)
            NetworkManager.Instance.JoinRequested = false;

        GetTree().ChangeSceneToFile(GameScenePath);
    }

    private void OnConnect()
    {
        string address = AddressField != null ? AddressField.Text.Trim() : "";
        if (address.Length == 0)
        {
            SetJoinStatus("Введи IP хоста");
            return;
        }

        SaveNickname();

        if (NetworkManager.Instance != null)
        {
            NetworkManager.Instance.PendingAddress = address;
            NetworkManager.Instance.JoinRequested = true;
        }

        GetTree().ChangeSceneToFile(GameScenePath);
    }

    private void SaveNickname()
    {
        if (NetworkManager.Instance == null || NicknameField == null)
            return;

        string text = NicknameField.Text.Trim();
        NetworkManager.Instance.LocalNickname = text.Length > 0 ? text : "Игрок";
    }

    private void SetJoinStatus(string text)
    {
        if (JoinStatus != null)
            JoinStatus.Text = text;
    }
}