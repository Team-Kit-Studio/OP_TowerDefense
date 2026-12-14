using Godot;

/// <summary>Режим камеры игрока.</summary>
public enum CameraView
{
    FirstPerson,
    ThirdPerson
}

/// <summary>
/// Игрок: движение, две камеры, руки и оружие в первом лице, ник, здоровье,
/// смерть, удары с выпадом, урон по врагам, отталкивание при получении урона,
/// экран «хост вышел». Мировые величины умножаются на Scale корня сцены.
/// Звуки попадания по врагу добавляются в анимации через AnimationPlayer.
/// </summary>
public partial class Player : CharacterBody3D
{
    private const float SlashLungeDelay = 0.12f;
    private const float SlashLungeTime = 0.26f;
    private const float ThrustLungeDelay = 0.10f;
    private const float ThrustLungeTime = 0.24f;
    private const float LungeFovKick = 7.0f;
    private const float AirLungeScale = 0.6f;
    private const float HitDelaySlash = 0.28f;
    private const float HitDelayThrust = 0.22f;

    private float _slashLungeSpeed = 6.0f;
    private float _thrustLungeSpeed = 10.0f;
    private float _hitReach = 1.6f;
    private float _hitHeight = 1.0f;
    private float _hitKnockForce = 6.0f;
    private float _hitKnockTime = 0.2f;

    private const uint EnemyLayer = 2;
    private const string FpsPartsGroup = "fps_parts";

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

    [ExportGroup("Отталкивание при уроне")]

    [ExportSubgroup("Сила отталкивания, м/с")]
    [Export(PropertyHint.Range, "0,20,0.5")]
    public float HitKnockbackForce = 6.0f;

    [ExportSubgroup("Длительность отталкивания, сек")]
    [Export(PropertyHint.Range, "0.05,1,0.05")]
    public float HitKnockbackTime = 0.2f;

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

    [ExportGroup("Атаки")]

    [ExportSubgroup("Блокировка движения: рубящий, сек")]
    [Export(PropertyHint.Range, "0.1,1.5,0.05")]
    public float SlashLock = 0.55f;

    [ExportSubgroup("Блокировка движения: колющий, сек")]
    [Export(PropertyHint.Range, "0.1,1.5,0.05")]
    public float ThrustLock = 0.40f;

    [ExportGroup("Ник и здоровье")]

    [ExportSubgroup("Ник над головой")]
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

    [ExportSubgroup("Максимальное здоровье")]
    [Export(PropertyHint.Range, "1,500,1")]
    public int MaxHealth = 100;

    [ExportSubgroup("Текущее здоровье")]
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

    [ExportSubgroup("Путь к сцене главного меню")]
    [Export] public string MenuScenePath = "res://Scenes/Menu/Main_menu.tscn";

    [ExportSubgroup("Мёртв ли игрок (заполняется по сети)")]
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
                _attackLock = 0.0f;
                _lunging = false;
                _lungeSpeedNow = 0.0f;
                _hitPending = false;
                _knockTimer = 0.0f;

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

    [ExportGroup("Сеть")]

    [ExportSubgroup("Жёсткость догона чужого игрока")]
    [Export(PropertyHint.Range, "4,40,1")]
    public float FollowStiffness = 22.0f;

    [ExportSubgroup("Как часто слать своё состояние, сек")]
    [Export(PropertyHint.Range, "0.02,0.2,0.005")]
    public float SendInterval = 0.05f;

    [ExportSubgroup("Скорость для анимации чужого игрока")]
    [Export] public float NetSpeed;

    [ExportSubgroup("Опора для анимации чужого игрока")]
    [Export] public bool NetOnFloor = true;

    [ExportSubgroup("Счётчик попаданий (заполняется по сети)")]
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
    [Signal] public delegate void AttackedEventHandler(int kind);

    private Godot.Node3D _head;
    private SpringArm3D _springArm;
    private Camera3D _camera;
    private Godot.Node3D _model;
    private PlayerAnimator _animator;
    private Label3D _nameplate;
    private Label _healthLabel;
    private Control _deathScreen;
    private Label _deathTitle;
    private Button _respawnButton;
    private PlayersRelay _relay;
    private EnemiesRelay _enemyRelay;
    private Game _game;
    private BoxShape3D _hitShape;

    private string _nickname = "";
    private int _health = 100;
    private bool _dead;
    private int _hitId;
    private bool _hostLeft;

    private float _gravity;
    private float _pitch;
    private CameraView _view;
    private float _tpsDistance;
    private float _currentLength;
    private Vector3 _spawnPosition;
    private float _attackLock;

    private bool _lunging;
    private float _lungeTime;
    private float _lungeDelay;
    private float _lungeDuration;
    private float _lungePeak;
    private float _lungeSpeedNow;
    private Vector3 _lungeDirection = Vector3.Forward;
    private float _fovKick;

    private Vector3 _knockback;
    private float _knockTimer;

    private bool _hitPending;
    private float _hitTimer;
    private int _hitKind;

    private double _sendTimer;
    private Vector3 _netPosition;
    private float _netYaw;
    private bool _hasNetState;

    public bool IsBuildMenuOpen { get; set; }
    public bool IsPlacingTower { get; set; }

    public bool IsThirdPerson { get { return _view == CameraView.ThirdPerson; } }
    public bool IsDead { get { return _dead; } }

    public override void _Ready()
    {
        AddToGroup("player");

        _head = GetNodeOrNull<Godot.Node3D>("Head");
        _springArm = GetNodeOrNull<SpringArm3D>("Head/SpringArm3D");
        _camera = GetNodeOrNull<Camera3D>("Head/SpringArm3D/Camera3D");
        _model = GetNodeOrNull<Godot.Node3D>("Model");
        _animator = GetNodeOrNull<PlayerAnimator>("Animator");
        _nameplate = GetNodeOrNull<Label3D>("Nameplate");
        _healthLabel = GetNodeOrNull<Label>("HUD/HealthLabel");
        _deathScreen = GetNodeOrNull<Control>("HUD/DeathScreen");
        _relay = GetParent() as PlayersRelay;
        _enemyRelay = GetTree().GetFirstNodeInGroup("enemies") as EnemiesRelay;
        _game = GetTree().GetFirstNodeInGroup("game") as Game;

        // Все мировые величины берём от собственного масштаба корня.
        float s = Scale.X;

        _slashLungeSpeed = 6.0f * s;
        _thrustLungeSpeed = 10.0f * s;
        _hitReach = 1.6f * s;
        _hitHeight = 1.0f * s;
        _hitKnockForce = HitKnockbackForce * s;
        _hitKnockTime = HitKnockbackTime;

        _hitShape = new BoxShape3D();
        // Коробка тянется от игрока до reach: центр ставим на полпути, глубина = reach.
        _hitShape.Size = new Vector3(1.6f * s, 1.4f * s, _hitReach);

        WalkSpeed *= s;
        SprintSpeed *= s;
        Acceleration *= s;
        JumpVelocity *= s;

        if (_deathScreen != null)
            _deathScreen.Visible = false;

        _respawnButton = GetNodeOrNull<Button>("HUD/DeathScreen/Panel/Respawn");
        if (_respawnButton != null)
            _respawnButton.Pressed += Respawn;

        _deathTitle = GetNodeOrNull<Label>("HUD/DeathScreen/Panel/Title");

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

        CanvasLayer hud = GetNodeOrNull<CanvasLayer>("HUD");
        if (hud != null)
            hud.Visible = mine;

        if (_camera != null)
        {
            _camera.Current = mine;
            _camera.Near = 0.05f;
        }

        if (mine)
            Input.MouseMode = Input.MouseModeEnum.Captured;

        if (_springArm != null)
            _springArm.AddExcludedObject(GetRid());

        if (mine)
        {
            Nickname = NetworkManager.Instance != null ? NetworkManager.Instance.LocalNickname : "Игрок";
            Health = MaxHealth;
        }

        if (NetworkManager.Instance != null)
            NetworkManager.Instance.HostLeft += OnHostLeft;

        // Гравитацию тоже масштабируем: иначе прыжок растёт как квадрат скорости.
        _gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle() * s;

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

        if (NetworkManager.Instance != null)
            NetworkManager.Instance.HostLeft -= OnHostLeft;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!IsMultiplayerAuthority())
            return;

        if (_dead || _hostLeft)
            return;

        if (_game != null && _game.IsMenuOpen)
            return;

        if (!IsPlacingTower)
        {
            if (@event.IsActionPressed("attack_slash"))
                Attack(0);

            if (@event.IsActionPressed("attack_thrust"))
                Attack(1);
        }

        // Временная проверка: K — получить 10 урона.
        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.K)
            TakeDamage(10);

        if (@event is InputEventMouseMotion motion &&
            Input.MouseMode == Input.MouseModeEnum.Captured &&
            !IsBuildMenuOpen)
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

        if (_attackLock > 0.0f)
            _attackLock -= dt;

        if (IsMultiplayerAuthority())
        {
            if (!_dead && !_hostLeft)
            {
                MovePlayer(dt);
                NetSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
                NetOnFloor = IsOnFloor();
                UpdateCamera(dt);
            }

            BroadcastState(dt);

            if (_hitPending)
            {
                _hitTimer -= dt;
                if (_hitTimer <= 0.0f)
                {
                    _hitPending = false;
                    ResolveHit();
                }
            }
        }
        else
        {
            FollowNetworkState(dt);
        }

        if (_animator != null)
            _animator.UpdateLocomotion(NetSpeed, NetOnFloor);
    }

    private void MovePlayer(float dt)
    {
        if (_hostLeft)
        {
            Velocity = new Vector3(0.0f, Velocity.Y, 0.0f);
            MoveAndSlide();
            return;
        }

        bool menuOpen = _game != null && _game.IsMenuOpen;

        Vector3 velocity = Velocity;

        if (!IsOnFloor())
            velocity.Y -= _gravity * dt;
        else if (velocity.Y < 0.0f)
            velocity.Y = -0.1f;

        if (IsOnFloor() && !menuOpen && Input.IsActionJustPressed("jump"))
            velocity.Y = JumpVelocity;

        bool useLunge = _lunging;
        float lungeSpeed = 0.0f;

        if (useLunge)
        {
            lungeSpeed = UpdateLunge(dt);
            useLunge = _lunging;
        }

        if (useLunge)
        {
            if (_lungeTime < _lungeDelay)
            {
                float brake = Mathf.Clamp(18.0f * dt, 0.0f, 1.0f);
                velocity.X = Mathf.Lerp(velocity.X, 0.0f, brake);
                velocity.Z = Mathf.Lerp(velocity.Z, 0.0f, brake);
            }
            else
            {
                velocity.X = _lungeDirection.X * lungeSpeed;
                velocity.Z = _lungeDirection.Z * lungeSpeed;
            }
        }
        else
        {
            Vector2 input = Vector2.Zero;
            if (_attackLock <= 0.0f && !menuOpen)
                input = Input.GetVector("move_left", "move_right", "move_forward", "move_back");

            Vector3 direction = (GlobalTransform.Basis * new Vector3(input.X, 0.0f, input.Y)).Normalized();
            float speed = Input.IsActionPressed("sprint") ? SprintSpeed : WalkSpeed;

            float weight = Mathf.Clamp(Acceleration * dt, 0.0f, 1.0f);
            velocity.X = Mathf.Lerp(velocity.X, direction.X * speed, weight);
            velocity.Z = Mathf.Lerp(velocity.Z, direction.Z * speed, weight);
        }

        // Отдача от полученного урона затухает линейно.
        if (_knockTimer > 0.0f && _hitKnockTime > 0.0f)
        {
            _knockTimer -= dt;
            float k = Mathf.Clamp(_knockTimer / _hitKnockTime, 0.0f, 1.0f);
            velocity.X += _knockback.X * k;
            velocity.Z += _knockback.Z * k;
        }

        Velocity = velocity;
        MoveAndSlide();

        if (_lunging && IsOnWall())
        {
            _lunging = false;
            _lungeSpeedNow = 0.0f;
        }
    }

    private float UpdateLunge(float dt)
    {
        _lungeTime += dt;

        if (_lungeTime < _lungeDelay)
        {
            _lungeSpeedNow = 0.0f;
            return 0.0f;
        }

        float k = (_lungeTime - _lungeDelay) / Mathf.Max(0.01f, _lungeDuration);

        if (k >= 1.0f)
        {
            _lunging = false;
            _lungeSpeedNow = 0.0f;
            return 0.0f;
        }

        float curve = k < 0.2f ? k / 0.2f : Mathf.Pow(1.0f - (k - 0.2f) / 0.8f, 1.6f);
        float scale = IsOnFloor() ? 1.0f : AirLungeScale;

        _lungeSpeedNow = _lungePeak * curve * scale;
        return _lungeSpeedNow;
    }

    private void UpdateCamera(float dt)
    {
        if (_springArm == null)
            return;

        float target = IsThirdPerson ? _tpsDistance : 0.0f;
        float weight = Mathf.Clamp(ViewSwitchSpeed * dt, 0.0f, 1.0f);
        _currentLength = Mathf.Lerp(_currentLength, target, weight);
        _springArm.SpringLength = _currentLength;

        float kickTarget = 0.0f;
        if (_lunging && _lungePeak > 0.01f)
            kickTarget = LungeFovKick * Mathf.Clamp(_lungeSpeedNow / _lungePeak, 0.0f, 1.0f);

        _fovKick = Mathf.Lerp(_fovKick, kickTarget, Mathf.Clamp(12.0f * dt, 0.0f, 1.0f));

        if (_camera != null)
        {
            float blend = Mathf.Clamp(_currentLength / Mathf.Max(0.01f, ThirdPersonDistance), 0.0f, 1.0f);
            _camera.Fov = Mathf.Lerp(FirstPersonFov, ThirdPersonFov, blend) + _fovKick;
        }
    }

    // ---------- атаки ----------

    public void Attack(int kind)
    {
        if (_dead || _hostLeft || _animator == null || _attackLock > 0.0f)
            return;

        if (_game != null && _game.IsMenuOpen)
            return;

        if (!_animator.HasAttack(kind))
            return;

        if (kind == 0)
        {
            _animator.PlaySlash();
            _attackLock = SlashLock;
            _lungePeak = _slashLungeSpeed;
            _lungeDelay = SlashLungeDelay;
            _lungeDuration = SlashLungeTime;
        }
        else
        {
            _animator.PlayThrust();
            _attackLock = ThrustLock;
            _lungePeak = _thrustLungeSpeed;
            _lungeDelay = ThrustLungeDelay;
            _lungeDuration = ThrustLungeTime;
        }

        Vector2 steer = Input.GetVector("move_left", "move_right", "move_forward", "move_back");
        Vector3 dir = steer.LengthSquared() > 0.01f
            ? GlobalTransform.Basis * new Vector3(steer.X, 0.0f, steer.Y)
            : -GlobalTransform.Basis.Z;

        dir.Y = 0.0f;
        _lungeDirection = dir.LengthSquared() > 0.0001f ? dir.Normalized() : -GlobalTransform.Basis.Z;

        _lungeTime = 0.0f;
        _lungeSpeedNow = 0.0f;
        _lunging = _lungePeak > 0.01f;

        _hitKind = kind;
        _hitTimer = kind == 0 ? HitDelaySlash : HitDelayThrust;
        _hitPending = true;

        EmitSignal(SignalName.Attacked, kind);

        if (_relay != null)
            _relay.Rpc("PushAttack", Multiplayer.GetUniqueId(), kind);
    }

    private void ResolveHit()
    {
        if (_enemyRelay == null || _dead)
            return;

        PhysicsDirectSpaceState3D space = GetWorld3D().DirectSpaceState;
        if (space == null)
            return;

        // Центр коробки на полпути до reach: покрывает и упор, и дальнюю границу.
        Vector3 origin = GlobalPosition
            + (-GlobalTransform.Basis.Z) * (_hitReach * 0.5f)
            + Vector3.Up * _hitHeight;

        PhysicsShapeQueryParameters3D query = new PhysicsShapeQueryParameters3D();
        query.Shape = _hitShape;
        query.Transform = new Transform3D(GlobalTransform.Basis, origin);
        query.CollisionMask = EnemyLayer;
        query.CollideWithBodies = true;
        query.CollideWithAreas = false;

        Godot.Collections.Array<Godot.Collections.Dictionary> hits = space.IntersectShape(query, 8);

        foreach (Godot.Collections.Dictionary hit in hits)
        {
            if (!hit.ContainsKey("collider"))
                continue;

            Enemy enemy = hit["collider"].AsGodotObject() as Enemy;
            if (enemy == null || enemy.IsDead)
                continue;

            _enemyRelay.Rpc(
                "RequestDamage",
                enemy.EnemyId,
                "sword_slash"
                );
        }
    }

    public void PlayNetworkAttack(int kind)
    {
        if (_animator == null)
            return;

        if (kind == 0)
            _animator.PlaySlash();
        else
            _animator.PlayThrust();
    }

    // ---------- здоровье, урон, смерть ----------

    /// <summary>Локальный урон (тесты). Без источника — без отталкивания.</summary>
    public void TakeDamage(int damage)
    {
        if (!IsMultiplayerAuthority())
            return;

        ApplyDamage(damage, Vector3.Zero);
    }

    /// <summary>Урон от сервера вместе с точкой источника для отдачи.</summary>
    public void ReceiveNetworkDamage(int damage, Vector3 attackerPos)
    {
        if (!IsMultiplayerAuthority())
            return;

        ApplyDamage(damage, attackerPos);
    }

    private void ApplyDamage(int damage, Vector3 attackerPos)
    {
        if (damage <= 0 || _dead || _hostLeft)
            return;

        Health -= damage;
        NetHitId += 1;
        EmitSignal(SignalName.HealthChanged, _health, MaxHealth);

        // Небольшое отталкивание от источника урона.
        if (attackerPos != Vector3.Zero)
        {
            Vector3 away = GlobalPosition - attackerPos;
            away.Y = 0.0f;

            if (away.LengthSquared() > 0.0001f)
            {
                _knockback = away.Normalized() * _hitKnockForce;
                _knockTimer = _hitKnockTime;
            }
        }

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

    public void Heal(int amount)
    {
        if (amount <= 0 || _health <= 0 || _dead || !IsMultiplayerAuthority())
            return;

        Health += amount;
        EmitSignal(SignalName.HealthChanged, _health, MaxHealth);
    }

    public void Respawn()
    {
        if (!IsMultiplayerAuthority() || _hostLeft)
            return;

        NetDead = false;
        Health = MaxHealth;
        GlobalPosition = _spawnPosition;
        Velocity = Vector3.Zero;
        _attackLock = 0.0f;
        _lunging = false;
        _lungeSpeedNow = 0.0f;
        _fovKick = 0.0f;
        _hitPending = false;
        _knockTimer = 0.0f;
        EmitSignal(SignalName.HealthChanged, _health, MaxHealth);
    }

    private void OnHostLeft()
    {
        if (_hostLeft)
            return;

        _hostLeft = true;
        _hitPending = false;
        _lunging = false;
        _lungeSpeedNow = 0.0f;
        _knockTimer = 0.0f;

        if (_deathTitle != null)
            _deathTitle.Text = "Хост вышел из игры";

        if (_respawnButton != null)
            _respawnButton.Visible = false;

        ShowDeathScreen(true);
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

    // ---------- сеть ----------

    private void BroadcastState(float dt)
    {
        if (_relay == null)
            return;

        _sendTimer += dt;
        if (_sendTimer < SendInterval)
            return;

        _sendTimer = 0.0;

        _relay.Rpc("PushState", Multiplayer.GetUniqueId(), GlobalPosition, Rotation,
            NetSpeed, NetOnFloor, Nickname, Health, NetDead, NetHitId);
    }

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

    private void FollowNetworkState(float dt)
    {
        if (!_hasNetState)
            return;

        float weight = 1.0f - Mathf.Exp(-FollowStiffness * dt);

        GlobalPosition = GlobalPosition.Lerp(_netPosition, weight);

        float yaw = Mathf.LerpAngle(Rotation.Y, _netYaw, weight);
        Rotation = new Vector3(0.0f, yaw, 0.0f);
    }

    // ---------- камера и внешний вид ----------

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
            bool fps = IsMultiplayerAuthority() && !IsThirdPerson;
            ApplyFirstPerson(_model, fps, false);
        }

        EmitSignal(SignalName.ViewChanged, IsThirdPerson);
    }

    /// <summary>
    /// В первом лице тело уходит в тень, руки и оружие (группа fps_parts) видимы.
    /// Тень сохраняет силуэт всего тела.
    /// </summary>
    private static void ApplyFirstPerson(Node node, bool fps, bool inheritedKeep)
    {
        bool keep = inheritedKeep || node.IsInGroup(FpsPartsGroup);

        if (node is MeshInstance3D mesh)
        {
            if (fps)
            {
                mesh.Visible = keep;
                mesh.CastShadow = keep
                    ? GeometryInstance3D.ShadowCastingSetting.On
                    : GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
            }
            else
            {
                mesh.Visible = true;
                mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
            }
        }

        foreach (Node child in node.GetChildren())
            ApplyFirstPerson(child, fps, keep);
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
}