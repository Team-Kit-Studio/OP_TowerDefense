using Godot;

/// <summary>
/// Меню проигрыша. Перезапуск только когда его подтвердили все игроки.
/// Все узлы берутся из сцены.
/// </summary>
public partial class LoseMenu : Control
{
    public Game OwnerGame;

    private Button _restart;
    private Label _status;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;

        _restart = GetNodeOrNull<Button>("UI/Panel/RestartButton");
        if (_restart != null)
            _restart.Pressed += OnRestart;

        Button toMenu = GetNodeOrNull<Button>("UI/Panel/OutToMenuButton");
        if (toMenu != null)
            toMenu.Pressed += () => { if (OwnerGame != null) OwnerGame.LeaveToMenu(); };

        Button quit = GetNodeOrNull<Button>("UI/Panel/QuitTheGameButton");
        if (quit != null)
            quit.Pressed += () => { if (OwnerGame != null) OwnerGame.QuitGame(); };

        _status = GetNodeOrNull<Label>("UI/Panel/RestartStatus");
    }

    private void OnRestart()
    {
        if (_restart != null)
            _restart.Disabled = true;

        if (OwnerGame != null)
            OwnerGame.ConfirmRestart();
    }

    /// <summary>Счётчик подтверждений: «Перезапуск: 1/2».</summary>
    public void SetStatus(int votes, int total)
    {
        if (_status != null)
            _status.Text = "Перезапуск: " + votes + "/" + total;
    }
}