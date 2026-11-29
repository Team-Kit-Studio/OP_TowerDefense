using Godot;

/// <summary>Режим камеры игрока.</summary>
public enum CameraView
{
    FirstPerson,
    ThirdPerson
}

/// <summary>
/// Игрок: движение, два режима камеры, ник над головой, здоровье, смерть и HUD.
/// Свой экземпляр управляется локально и рассылает состояние через PlayersRelay.
/// Чужие экземпляры физикой не двигаются, а плавно догоняют присланную позицию.
/// </summary>
public partial class Player : CharacterBody3D
{
    [ExportGroup("Движение")]

    [ExportSubgroup("Скорость ходьбы, м/с")]
    [Export(PropertyHint.Range, "1,10,0.1")]
    public float WalkSpeed = 4.5f;

    [ExportSubgroup("Скорость спринта (Shift), м/с")]
    [Export(PropertyHint.Range, "2,15,0.1")]
    public float SprintSpeed = 7.0f;

    [ExportSubgroup("Разгон: 12 — резко, 3 — с инерцией")]
    [Export(PropertyHint.Range, "1,30,0.5")]
    public float Acceleration = 12.0f;

    [ExportSubgroup("Прыжок: 4.5 — примерно 1 метр")]
    [Export(PropertyHint.Range, "2,10,0.1")]
    public float JumpVelocity = 4.5f;

    [ExportGroup("Камера")]

    [ExportSubgroup("Режим при старте")]
    [Export] public CameraView StartView = CameraView.FirstPerson;

    [ExportSubgroup("Мышь: меньше — плавнее обзор")]
    [Export(PropertyHint.Range, "0.0005,0.01,0.0001")]
    public float MouseSensitivity = 0.0025f;

    [ExportSubgroup("Отвод камеры в третьем лице, м")]
    [Export(PropertyHint.Range, "1,8,0.1")]
    public float ThirdPersonDistance = 3.5f;

    [ExportSubgroup("Пределы зума колесом, м")]
    [Export(PropertyHint.Range, "0.5,8,0.1")]
    public float MinDistance = 1.5f;

    [Export(PropertyHint.Range, "1,12,0.1")]
    public float MaxDistance = 7.0f;

    [ExportSubgroup("Шаг зума колесом, м")]
    [Export(PropertyHint.Range, "0.1,2,0.1")]
    public float ZoomStep = 0.5f;

    [ExportSubgroup("Скорость перелёта между режимами")]
    [Export(PropertyHint.Range, "1,30,0.5")]
    public float ViewSwitchSpeed = 10.0f;

    [ExportSubgroup("Поле зрения: первое / третье лицо")]
    [Export(PropertyHint.Range, "50,110,1")]
    public float FirstPersonFov = 75.0f;

    [Export(PropertyHint.Range, "50,110,1")]
    public float ThirdPersonFov = 70.0f;

    [ExportGroup("Сеть")]

    [ExportSubgroup("Жёсткость догона чужого игрока: 10 мягко, 30 резко")]
    [Export(PropertyHint.Range, "4,40,1")]
    public float FollowStiffness = 18.0f;

    [ExportSubgroup("Как часто слать своё состояние, секунд")]
    [Export(PropertyHint.Range, "0.02,0.2,0.005")]
    public float SendInterval = 0.05f;

    /// <summary>Горизонтальная скорость. Владелец пишет, остальные читают.</summary>
    [Export] public float NetSpeed;

    /// <summary>Стоит ли игрок на земле. Владелец пишет, остальные читают.</summary>
    [Export] public bool NetOnFloor = true;

    [ExportGroup("Ник и здоровье")]

    /// <summary>Ник игрока. Владелец задаёт из меню, остальным приходит по сети.</summary>
    [Export]
    public string Nickname
    {
        get { return _nickname; }
        set
        {
            _nickname = value;
            UpdateNameplate();
        }
    }

    /// <summary>Максимальное здоровье.</summary>
    [Export(PropertyHint.Range, "1,500,1")]
    public int MaxHealth = 100;

    /// <summary>Текущее здоровье. Владелец пишет, остальные читают.</summary>
    [Export(PropertyHint.Range, "0,500,1")]
    public int Health
    {
        get { return _health; }
        set
        {
            _health = Mathf.Clamp(value, 0, MaxHealth);
            UpdateHealthHud();
        }
    }

    [ExportGroup("Смерть")]

    /// <summary>Путь к сцене главного меню.</summary>
    [Export] public string MenuScenePath = "res://Scenes/Main_Menu/test_menu.tscn";

    /// <summary>Мёртв ли игрок. Владелец пишет, остальные играют анимацию смерти.</summary>
    [Export]
    public bool NetDead
    {
        get { return _dead; }
        set
        {
            if (_dead == value)
                return;

            _dead = value;

            if (_dead)
            {
                if (_animator != null)
                    _animator.PlayDeath();

                if (IsMultiplayerAuthority())
                    ShowDeathScreen(true);
            }
            else
            {
                if (_animator != null)
                    _animator.ResetLock();

                if (IsMultiplayerAuthority())
                    ShowDeathScreen(false);
            }
        }
    }

    /// <summary>Счётчик попаданий: меняется при уроне, чтобы чужие клиенты сыграли реакцию.</summary>
    [Export]
    public int NetHitId
    {
        get { return _hitId; }
        set
        {
            if (_hitId == value)
                return;

            _hitId = value;

            if (!_dead && !IsMultiplayerAuthority() && _animator != null)
                _animator.PlayHit();
        }
    }

    [Signal] public delegate void ViewChangedEventHandler(bool thirdPerson);
    [Signal] public delegate void HealthChangedEventHandler(int current, int max);
    [Signal] public delegate void DiedEventHandler();

    private Node3D _head;
    private SpringArm3D _springArm;
    private Camera3D _camera;
    private Node3D _model;
    private PlayerAnimator _animator;
    private Label3D _nameplate;
    private Label _healthLabel;
    private Control _deathScreen;
    private PlayersRelay _relay;

    private string _nickname = "";
    private int _health = 100;
    private bool _dead;
    private int _hitId;

    private float _gravity;
    private float _pitch;
    private CameraView _view;
    private float _tpsDistance;
    private float _currentLength;
    private Vector3 _spawnPosition;

    private double _sendTimer;
    private Vector3 _netPosition;
    private float _netYaw;
    private bool _hasNetState;

    public bool IsThirdPerson
    {
        get { return _view == CameraView.ThirdPerson; }
    }

    public override void _Ready()
    {
        _head = GetNodeOrNull<Node3D>("Head");
        _springArm = GetNodeOrNull<SpringArm3D>("Head/SpringArm3D");
        _camera = GetNodeOrNull<Camera3D>("Head/SpringArm3D/Camera3D");
        _model = GetNodeOrNull<Node3D>("Model");
        _animator = GetNodeOrNull<PlayerAnimator>("Animator");
        _nameplate = GetNodeOrNull<Label3D>("Nameplate");
        _healthLabel = GetNodeOrNull<Label>("HUD/HealthLabel");
        _deathScreen = GetNodeOrNull<Control>("HUD/DeathScreen");
        _relay = GetParent() as PlayersRelay;

        if (_deathScreen != null)
            _deathScreen.Visible = false;

        Button respawnButton = GetNodeOrNull<Button>("HUD/DeathScreen/Panel/Respawn");
        if (respawnButton != null)
            respawnButton.Pressed += Respawn;

        Button toMenuButton = GetNodeOrNull<Button>("HUD/DeathScreen/Panel/ToMenu");
        if (toMenuButton != null)
            toMenuButton.Pressed += OnToMenuPressed;

        _spawnPosition = GlobalPosition;

        if (_head == null)
            GD.PushWarning("Player: не найден узел Head");
        if (_springArm == null)
            GD.PushWarning("Player: не найден Head/SpringArm3D");
        if (_camera == null)
            GD.PushWarning("Player: не найден Head/SpringArm3D/Camera3D");
        if (_animator == null)
            GD.PushWarning("Player: на узле Animator нет скрипта PlayerAnimator");

        bool mine = IsMultiplayerAuthority();

        // HUD и камера — только своему игроку.
        CanvasLayer hud = GetNodeOrNull<CanvasLayer>("HUD");
        if (hud != null)
            hud.Visible = mine;

        if (_camera != null)
            _camera.Current = mine;

        if (mine)
            Input.MouseMode = Input.MouseModeEnum.Captured;

        if (_springArm != null)
            _springArm.AddExcludedObject(GetRid());

        if (mine)
        {
            Nickname = NetworkManager.Instance != null ? NetworkManager.Instance.LocalNickname : "Игрок";
            Health = MaxHealth;
        }

        _gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();

        _tpsDistance = ThirdPersonDistance;
        _view = StartView;
        _currentLength = _view == CameraView.FirstPerson ? 0.0f : _tpsDistance;

        if (_springArm != null)
            _springArm.SpringLength = _currentLength;

        ApplyView();
        UpdateNameplate();
        UpdateHealthHud();
    }

    public override void _ExitTree()
    {
        if (IsMultiplayerAuthority())
            Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!IsMultiplayerAuthority())
            return;

        if (_dead)
            return;

        // Временная проверка HUD: K — получить 10 урона. Убрать, когда появятся враги.
        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.K)
            TakeDamage(10);

        if (@event is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            RotateY(-motion.Relative.X * MouseSensitivity);

            float limit = Mathf.DegToRad(80.0f);
            _pitch = Mathf.Clamp(_pitch - motion.Relative.Y * MouseSensitivity, -limit, limit);

            if (_head != null)
                _head.Rotation = new Vector3(_pitch, 0.0f, 0.0f);
        }

        if (@event is InputEventMouseButton button && button.Pressed && IsThirdPerson)
        {
            if (button.ButtonIndex == MouseButton.WheelUp)
                _tpsDistance = Mathf.Clamp(_tpsDistance - ZoomStep, MinDistance, MaxDistance);
            else if (button.ButtonIndex == MouseButton.WheelDown)
                _tpsDistance = Mathf.Clamp(_tpsDistance + ZoomStep, MinDistance, MaxDistance);
        }

        if (@event.IsActionPressed("toggle_view"))
            ToggleView();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        if (IsMultiplayerAuthority())
        {
            if (!_dead)
            {
                MovePlayer(dt);
                NetSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
                NetOnFloor = IsOnFloor();
                UpdateCamera(dt);
            }

            BroadcastState(dt);
        }
        else
        {
            FollowNetworkState(dt);
        }

        if (_animator != null)
            _animator.UpdateLocomotion(NetSpeed, NetOnFloor);
    }

    /// <summary>Отправляет своё состояние через ретранслятор.</summary>
    private void BroadcastState(float dt)
    {
        if (_relay == null)
            return;   // одиночная игра — рассылать некому

        _sendTimer += dt;
        if (_sendTimer < SendInterval)
            return;

        _sendTimer = 0.0;

        _relay.Rpc("PushState", Multiplayer.GetUniqueId(), GlobalPosition, Rotation,
            NetSpeed, NetOnFloor, Nickname, Health, NetDead, NetHitId);
    }

    /// <summary>Запоминает цель, к которой чужой игрок плавно дойдёт.</summary>
    public void ApplyNetworkState(Vector3 position, Vector3 rotation, float speed, bool onFloor,
                                  string nickname, int health, bool dead, int hitId)
    {
        _netPosition = position;
        _netYaw = rotation.Y;
        _hasNetState = true;

        NetSpeed = speed;
        NetOnFloor = onFloor;
        Nickname = nickname;
        Health = health;
        NetDead = dead;
        NetHitId = hitId;
    }

    /// <summary>
    /// Чужой игрок: физикой не двигаем, а плавно догоняем присланную позицию.
    /// Экспоненциальное сглаживание не зависит от частоты кадров.
    /// </summary>
    private void FollowNetworkState(float dt)
    {
        if (!_hasNetState)
            return;

        float weight = 1.0f - Mathf.Exp(-FollowStiffness * dt);

        GlobalPosition = GlobalPosition.Lerp(_netPosition, weight);

        float yaw = Mathf.LerpAngle(Rotation.Y, _netYaw, weight);
        Rotation = new Vector3(0.0f, yaw, 0.0f);
    }

    /// <summary>Физика своего игрока: гравитация, прыжок, ввод, разгон.</summary>
    private void MovePlayer(float dt)
    {
        Vector3 velocity = Velocity;

        if (!IsOnFloor())
            velocity.Y -= _gravity * dt;
        else if (velocity.Y < 0.0f)
            velocity.Y = -0.1f;

        if (IsOnFloor() && Input.IsActionJustPressed("jump"))
            velocity.Y = JumpVelocity;

        Vector2 input = Input.GetVector("move_left", "move_right", "move_forward", "move_back");
        Vector3 direction = (GlobalTransform.Basis * new Vector3(input.X, 0.0f, input.Y)).Normalized();
        float speed = Input.IsActionPressed("sprint") ? SprintSpeed : WalkSpeed;

        float weight = Mathf.Clamp(Acceleration * dt, 0.0f, 1.0f);
        velocity.X = Mathf.Lerp(velocity.X, direction.X * speed, weight);
        velocity.Z = Mathf.Lerp(velocity.Z, direction.Z * speed, weight);

        Velocity = velocity;
        MoveAndSlide();
    }

    private void UpdateCamera(float dt)
    {
        if (_springArm == null)
            return;

        float target = IsThirdPerson ? _tpsDistance : 0.0f;
        float weight = Mathf.Clamp(ViewSwitchSpeed * dt, 0.0f, 1.0f);
        _currentLength = Mathf.Lerp(_currentLength, target, weight);
        _springArm.SpringLength = _currentLength;

        if (_camera != null)
        {
            float blend = Mathf.Clamp(_currentLength / Mathf.Max(0.01f, ThirdPersonDistance), 0.0f, 1.0f);
            _camera.Fov = Mathf.Lerp(FirstPersonFov, ThirdPersonFov, blend);
        }
    }

    /// <summary>Наносит урон. Пока только владелец; с врагами вызов пойдёт через сервер.</summary>
    public void TakeDamage(int damage)
    {
        if (damage <= 0 || _dead || !IsMultiplayerAuthority())
            return;

        Health -= damage;
        NetHitId += 1;
        EmitSignal(SignalName.HealthChanged, _health, MaxHealth);

        if (_health <= 0)
        {
            NetDead = true;
            EmitSignal(SignalName.Died);
        }
        else if (_animator != null)
        {
            _animator.PlayHit();
        }
    }

    /// <summary>Лечит. Пока только владелец.</summary>
    public void Heal(int amount)
    {
        if (amount <= 0 || _health <= 0 || !IsMultiplayerAuthority())
            return;

        Health += amount;
        EmitSignal(SignalName.HealthChanged, _health, MaxHealth);
    }

    /// <summary>Возрождение: здоровье, позиция и снятие блокировки анимаций.</summary>
    public void Respawn()
    {
        if (!IsMultiplayerAuthority())
            return;

        NetDead = false;
        Health = MaxHealth;
        GlobalPosition = _spawnPosition;
        Velocity = Vector3.Zero;
        EmitSignal(SignalName.HealthChanged, _health, MaxHealth);
    }

    private void ShowDeathScreen(bool show)
    {
        if (_deathScreen != null)
            _deathScreen.Visible = show;

        Input.MouseMode = show ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
    }

    private void OnToMenuPressed()
    {
        if (NetworkManager.Instance != null && NetworkManager.Instance.IsActive)
            NetworkManager.Instance.Leave();
        else
            GetTree().ChangeSceneToFile(MenuScenePath);
    }

    public void ToggleView()
    {
        SetView(IsThirdPerson ? CameraView.FirstPerson : CameraView.ThirdPerson);
    }

    public void SetView(CameraView view)
    {
        if (_view == view)
            return;

        _view = view;
        ApplyView();
    }

    private void ApplyView()
    {
        if (_model != null)
        {
            // Своё тело прячем в первом лице. Чужое видно всегда.
            bool hideBody = IsMultiplayerAuthority() && !IsThirdPerson;
            SetModelShadowOnly(_model, hideBody);
        }

        EmitSignal(SignalName.ViewChanged, IsThirdPerson);
    }

    private void UpdateNameplate()
    {
        if (_nameplate == null)
            return;

        _nameplate.Text = string.IsNullOrEmpty(_nickname) ? "Игрок" : _nickname;
        _nameplate.Modulate = IsMultiplayerAuthority()
            ? new Color(0.4f, 1.0f, 0.4f)
            : new Color(1.0f, 1.0f, 1.0f);
    }

    private void UpdateHealthHud()
    {
        if (_healthLabel == null)
            return;

        _healthLabel.Text = "HP: " + _health + " / " + MaxHealth;

        float frac = MaxHealth > 0 ? (float)_health / MaxHealth : 0.0f;
        if (frac > 0.6f)
            _healthLabel.Modulate = new Color(0.4f, 1.0f, 0.4f);
        else if (frac > 0.3f)
            _healthLabel.Modulate = new Color(1.0f, 0.85f, 0.2f);
        else
            _healthLabel.Modulate = new Color(1.0f, 0.3f, 0.3f);
    }

    private static void SetModelShadowOnly(Node node, bool shadowOnly)
    {
        if (node is MeshInstance3D mesh)
        {
            mesh.CastShadow = shadowOnly
                ? GeometryInstance3D.ShadowCastingSetting.ShadowsOnly
                : GeometryInstance3D.ShadowCastingSetting.On;
        }

        foreach (Node child in node.GetChildren())
            SetModelShadowOnly(child, shadowOnly);
    }
}