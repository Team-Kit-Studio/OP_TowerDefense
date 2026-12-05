using Godot;

/// <summary>
/// Игровое меню (Esc). Мир не замирает.
/// Все узлы берутся из сцены, ничего не создаётся кодом.
/// </summary>
public partial class GameMenu : Control
{
    public Game OwnerGame;

    private Button _openLan;
    private Label _ipLabel;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;

        Button back = GetNodeOrNull<Button>("UI/Panel/BackToGameButton");
        if (back != null)
            back.Pressed += () => { if (OwnerGame != null) OwnerGame.ClosePauseMenu(); };

        Button toMenu = GetNodeOrNull<Button>("UI/Panel/OutToMenuButton");
        if (toMenu != null)
            toMenu.Pressed += () => { if (OwnerGame != null) OwnerGame.LeaveToMenu(); };

        Button quit = GetNodeOrNull<Button>("UI/Panel/QuitTheGameButton");
        if (quit != null)
            quit.Pressed += () => { if (OwnerGame != null) OwnerGame.QuitGame(); };

        _openLan = GetNodeOrNull<Button>("UI/Panel/OpenLanButton");
        if (_openLan != null)
            _openLan.Pressed += OnOpenLan;

        _ipLabel = GetNodeOrNull<Label>("UI/Panel/IpLabel");

        RefreshLan();
    }

    private void OnOpenLan()
    {
        if (NetworkManager.Instance == null)
            return;

        Error error = NetworkManager.Instance.OpenLan();
        if (error != Error.Ok)
        {
            if (_ipLabel != null)
                _ipLabel.Text = "Не удалось открыть порт " + NetworkManager.Port;
            return;
        }

        RefreshLan();
    }

    private void RefreshLan()
    {
        bool hosting = NetworkManager.Instance != null
            && NetworkManager.Instance.IsActive
            && Multiplayer.IsServer();

        if (_openLan != null)
            _openLan.Disabled = hosting;

        if (_ipLabel != null)
        {
            _ipLabel.Text = hosting
                ? "IP для подключения: " + NetworkManager.Instance.LocalIpAddress + ":" + NetworkManager.Port
                : "";
        }
    }
}