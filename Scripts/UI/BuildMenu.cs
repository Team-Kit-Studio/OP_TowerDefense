using Godot;

public partial class BuildMenu : CanvasLayer
{
	private Control _panel;
	private Player _player;
	private Button _magicArrowTowerButton;
	private Button _fireballTowerButton;
	private Button _closeMenuButton;
	private TowerPlacementController _placementController;

	public override void _Ready()
	{
		_panel = GetNode<Control>("Panel");

		_magicArrowTowerButton = GetNode<Button>("Panel/VBoxContainer/MagicArrowTowerButton");
		_fireballTowerButton = GetNode<Button>("Panel/VBoxContainer/FireballTowerButton");
		_closeMenuButton = GetNode<Button>("Panel/CloseMenuButton");

		foreach (Node node in GetTree().GetNodesInGroup("Players"))
		{
			if (node is Player player && player.IsMultiplayerAuthority())
			{
				_player = player;
				break;
			}
		}

		if (_player != null)
			_placementController = _player.GetNode<TowerPlacementController>("TowerPlacementController");

		_magicArrowTowerButton.Pressed += OnMagicArrowTowerPressed;
		_fireballTowerButton.Pressed += OnFireballTowerPressed;
		_closeMenuButton.Pressed += OnCloseMenuPressed;

		_panel.Visible = false;
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event.IsActionPressed("build_menu"))
		{
			SetMenuVisible(!_panel.Visible);
			GetViewport().SetInputAsHandled();
		}
	}

	private void SetMenuVisible(bool visible)
	{
		_panel.Visible = visible;

		if (_player != null)
			_player.IsBuildMenuOpen = visible;

		Input.MouseMode = visible
			? Input.MouseModeEnum.Visible
			: Input.MouseModeEnum.Captured;
	}

	private void OnMagicArrowTowerPressed()
	{
		if (_placementController == null)
		{
			GD.PrintErr("BuildMenu: TowerPlacementController НЕ найден!");
			return;
		}

		PackedScene towerScene = GD.Load<PackedScene>(
			"res://Scenes/Buildings/Towers/magic_arrow_tower.tscn"
		);

		if (towerScene == null)
		{
			GD.PrintErr("BuildMenu/MagicArrowTowerButton: Не удалось загрузить сцену башни");
			return;
		}

		_placementController.StartPlacement(towerScene);

		SetMenuVisible(false);
	}
	
	private void OnFireballTowerPressed()
	{
		if (_placementController == null)
		{
			GD.PrintErr("BuildMenu: TowerPlacementController НЕ найден!");
			return;
		}

		PackedScene towerScene = GD.Load<PackedScene>(
            "res://Scenes/Buildings/Towers/fireball_tower.tscn"
		);

		if (towerScene == null)
		{
			GD.PrintErr("BuildMenu/FireballTowerButton: Не удалось загрузить сцену башни");
			return;
		}

		_placementController.StartPlacement(towerScene);

		SetMenuVisible(false);
	}

	private void OnCloseMenuPressed()
	{
		if ( _placementController == null )
		{
			GD.PrintErr("BuildMenu: TowerPlacementController НЕ найден!");
			return;
		}

		SetMenuVisible(!_panel.Visible);
		GetViewport().SetInputAsHandled();
	}
}
