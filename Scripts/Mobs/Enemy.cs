using Godot;

/// <summary>
/// Враг: идёт к базе по линии, привязанной к его точке спавна, преследует подошедшего
/// игрока и атакует его, возвращается на линию после отрыва.
/// Мечник бьёт только касанием оружия (Area3D HitBox) и не доворачивается во время удара.
/// Лучник стреляет по прямой — от стрелы можно увернуться, лучник может поворачиваться во время стрельбы.
/// Все мировые величины умножаются на Scale корня сцены. Урон считает только сервер.
/// Звуки удара/смерти добавляются в анимации через AnimationPlayer.
/// </summary>
public partial class Enemy : CharacterBody3D
{
    public const int KindSlash = 0;
    public const int KindThrust = 1;

    private const int SlashDamage = 25;
    private const int ThrustDamage = 18;

    private const float SendInterval = 0.05f;
    private const float CorpseDelay = 2.0f;

    [ExportGroup("Тип")]

    [ExportSubgroup("0 — мечник, 1 — лучник")]
    [Export] public int EnemyType;

    [ExportSubgroup("Id выдаёт спавнер, руками не трогать")]
    [Export] public int EnemyId;

    [ExportGroup("Здоровье")]

    [ExportSubgroup("Максимальное здоровье")]
    [Export] public int MaxHealth = 60;

    [ExportGroup("Путь и преследование")]

    [ExportSubgroup("Радиус агро: заметил игрока, м")]
    [Export(PropertyHint.Range, "1,30,0.5")]
    public float AggroRadius = 6.0f;

    [ExportSubgroup("Радиус отрыва: бросил преследование, м")]
    [Export(PropertyHint.Range, "2,40,0.5")]
    public float BreakRadius = 10.0f;

    [ExportSubgroup("Дистанция засчёта точки пути, м")]
    [Export(PropertyHint.Range, "0.3,4,0.1")]
    public float WaypointReach = 1.0f;

    [ExportGroup("Атака по базе")]

    [ExportSubgroup("Урон базе за удар")]
    [Export] public int BaseDamage = 8;

    [ExportSubgroup("Дистанция атаки базы, м")]
    [Export(PropertyHint.Range, "1,20,0.5")]
    public float AttackRange = 2.2f;

    [ExportSubgroup("Пауза между ударами, сек")]
    [Export(PropertyHint.Range, "0.3,5,0.1")]
    public float AttackInterval = 1.5f;

    [ExportSubgroup("Мечник: задержка урона под анимацию, сек")]
    [Export(PropertyHint.Range, "0,1,0.05")]
    public float AttackAnimDelay = 0.3f;

    [ExportGroup("Атака по игроку")]

    [ExportSubgroup("Дистанция атаки игрока, м")]
    [Export(PropertyHint.Range, "1,20,0.5")]
    public float PlayerAttackRange = 2.0f;

    [ExportSubgroup("Урон игроку за удар")]
    [Export] public int PlayerDamage = 10;

    [ExportSubgroup("Окно касания оружия, сек")]
    [Export(PropertyHint.Range, "0.05,1,0.05")]
    public float MeleeHitWindow = 0.25f;

    [ExportGroup("Выстрел лучника")]

    [ExportSubgroup("Момент спуска в клипе, сек")]
    [Export(PropertyHint.Range, "0,3,0.05")]
    public float ShotReleaseDelay = 1.65f;

    [ExportSubgroup("Скорость стрелы, м/с")]
    [Export(PropertyHint.Range, "5,60,1")]
    public float ArrowSpeed = 18.0f;

    [ExportGroup("Отталкивание")]

    [ExportSubgroup("Сила отталкивания, м/с")]
    [Export(PropertyHint.Range, "0,12,0.5")]
    public float KnockbackForce = 4.0f;

    [ExportSubgroup("Длительность отталкивания, сек")]
    [Export(PropertyHint.Range, "0.05,1,0.05")]
    public float KnockbackTime = 0.25f;

    [ExportSubgroup("Сколько смотреть на атакующего, сек")]
    [Export(PropertyHint.Range, "0,2,0.1")]
    public float FaceAttackerTime = 0.6f;

    [ExportGroup("Движение")]

    [ExportSubgroup("Скорость, м/с")]
    [Export(PropertyHint.Range, "0.5,8,0.1")]
    public float MoveSpeed = 2.2f;

    [ExportSubgroup("Резкость поворота")]
    [Export(PropertyHint.Range, "1,20,0.5")]
    public float TurnSpeed = 8.0f;

    [ExportGroup("Криты")]

    [ExportSubgroup("Какой удар эффективен: 0 рубящий, 1 колющий")]
    [Export] public int WeakToKind = 1;

    [ExportSubgroup("Множитель эффективного удара")]
    [Export(PropertyHint.Range, "1,4,0.1")]
    public float CritMultiplier = 2.0f;

    [ExportSubgroup("Множитель неэффективного удара")]
    [Export(PropertyHint.Range, "0.1,1,0.05")]
    public float ResistMultiplier = 0.5f;

    [ExportSubgroup("Жёсткость догона на клиенте")]
    [Export(PropertyHint.Range, "4,40,1")]
    public float FollowStiffness = 22.0f;

    [Signal] public delegate void DiedEventHandler(int enemyId);

    private PlayerAnimator _animator;
    private Label3D _healthLabel;
    private EnemiesRelay _relay;
    private NavigationAgent3D _agent;
    private CollisionShape3D _shape;
    private Node3D _base;
    private MainBaseScript _baseScript;
    private Node3D _muzzle;
    private AnimationPlayer _holdPlayer;
    private Area3D _hitArea;

    private float _muzzleUp = 1.3f;
    private float _muzzleForward = 0.6f;

    private bool _hitAreaActive;
    private float _hitAreaTimer;
    private bool _meleeHitDone;
    private bool _faceLocked;

    private Vector3[] _waypoints;
    private int _waypointIndex;
    private bool _pathReady;
    private bool _aggroed;
    private Player _chaseTarget;
    private Vector3 _navTarget;
    private bool _hasNavTarget;

    private Player _pendingPlayer;
    private bool _pendingPlayerDamage;
    private long _pendingOwner;

    private int _health;
    private bool _dead;
    private int _hitId;
    private int _lastDamage;
    private int _lastCrit;
    private float _attackTimer;
    private float _corpseTimer;
    private double _sendTimer;
    private float _gravity;

    private bool _shotPending;
    private float _shotTimer;
    private bool _damagePending;
    private float _damageTimer;

    private Vector3 _knockback;
    private float _knockTimer;
    private float _faceTimer;
    private float _faceYaw;

    private Vector3 _netPosition;
    private float _netYaw;
    private bool _hasNetState;
    private float _netSpeed;

    public bool IsDead { get { return _dead; } }
    public int Health { get { return _health; } }

    public override void _Ready()
    {
        _animator = GetNodeOrNull<PlayerAnimator>("Animator");
        _shape = FindNamed(this, "CollisionShape3D") as CollisionShape3D;
        _agent = GetNodeOrNull<NavigationAgent3D>("NavigationAgent3D");
        _relay = GetParent() as EnemiesRelay;
        _muzzle = FindNamed(this, "Muzzle");
        _holdPlayer = GetNodeOrNull<AnimationPlayer>("HoldPlayer");

        _hitArea = FindNamed(this, "HitBox") as Area3D;
        if (_hitArea != null)
        {
            _hitArea.Monitoring = false;
            _hitArea.BodyEntered += OnHitAreaBodyEntered;
        }

        _healthLabel = GetNodeOrNull<Label3D>("HealthLabel");
        if (_healthLabel == null)
            _healthLabel = GetNodeOrNull<Label3D>("Label3D");

        _health = MaxHealth;

        // Все мировые величины берём от собственного масштаба корня.
        float s = Scale.X;

        AggroRadius *= s;
        BreakRadius *= s;
        WaypointReach *= s;
        AttackRange *= s;
        PlayerAttackRange *= s;
        MoveSpeed *= s;
        KnockbackForce *= s;
        ArrowSpeed *= s;

        _muzzleUp = 1.3f * s;
        _muzzleForward = 0.6f * s;

        _gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle() * s;

        Node baseNode = GetTree().GetFirstNodeInGroup("base");
        _base = baseNode as Node3D;

        if (baseNode != null)
            _baseScript = FindBaseScript(baseNode);

        if (_base == null)
            GD.PushWarning("Enemy: база не найдена. Добавь узел базы в группу 'base'.");
        else if (_baseScript == null)
            GD.PushWarning("Enemy: в группе 'base' нет узла со скриптом MainBaseScript — урон не пройдёт.");

        UpdateHealthLabel();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        if (Multiplayer.IsServer())
        {
            if (_dead)
            {
                _corpseTimer -= dt;
                if (_corpseTimer <= 0.0f && _relay != null)
                    _relay.RemoveEnemy(EnemyId);
            }
            else
            {
                if (!_pathReady)
                {
                    PickPath();
                    _pathReady = true;
                }

                Simulate(dt);
            }

            BroadcastState(dt);
        }
        else
        {
            FollowNetworkState(dt);
        }

        float speed = Multiplayer.IsServer()
            ? new Vector2(Velocity.X, Velocity.Z).Length()
            : _netSpeed;

        if (_animator != null)
            _animator.UpdateLocomotion(speed, true);

        if (_holdPlayer != null && _animator != null)
            _holdPlayer.ProcessMode = _animator.IsBusy
                ? ProcessModeEnum.Disabled
                : ProcessModeEnum.Inherit;
    }

    /// <summary>
    /// Берёт линию, чей ближайший конец лежит у точки спавна врага,
    /// и разворачивает её так, чтобы идти от спавна к базе.
    /// </summary>
    private void PickPath()
    {
        Godot.Collections.Array<Node> paths = GetTree().GetNodesInGroup("enemy_path");
        if (paths.Count == 0)
            return;

        Vector3[] best = null;
        float bestDist = float.MaxValue;

        foreach (Node node in paths)
        {
            if (node is Path3D path3d && path3d.Curve != null)
            {
                Vector3[] baked = path3d.Curve.GetBakedPoints();
                if (baked.Length < 2)
                    continue;

                Vector3 first = path3d.ToGlobal(baked[0]);
                Vector3 last = path3d.ToGlobal(baked[baked.Length - 1]);

                float dFirst = (first - GlobalPosition).LengthSquared();
                float dLast = (last - GlobalPosition).LengthSquared();
                float d = Mathf.Min(dFirst, dLast);

                if (d < bestDist)
                {
                    bestDist = d;

                    if (dLast < dFirst)
                        System.Array.Reverse(baked);

                    best = new Vector3[baked.Length];
                    for (int i = 0; i < baked.Length; i++)
                        best[i] = path3d.ToGlobal(baked[i]);
                }
            }
        }

        if (best != null)
        {
            _waypoints = best;
            return;
        }

        // Запасной вариант: контейнер с маркерами, случайный.
        Node chosen = paths[(int)(GD.Randi() % (uint)paths.Count)];
        Node3D container = chosen as Node3D;
        if (container == null)
            return;

        Godot.Collections.Array<Node3D> points = new Godot.Collections.Array<Node3D>();
        foreach (Node child in container.GetChildren())
        {
            if (child is Node3D marker)
                points.Add(marker);
        }

        if (points.Count == 0)
            return;

        _waypoints = new Vector3[points.Count];
        for (int i = 0; i < points.Count; i++)
            _waypoints[i] = points[i].GlobalPosition;
    }

    private void Simulate(float dt)
    {
        Vector3 velocity = Velocity;

        if (!IsOnFloor())
            velocity.Y -= _gravity * dt;
        else if (velocity.Y < 0.0f)
            velocity.Y = -0.1f;

        if (_base == null)
        {
            Velocity = velocity;
            MoveAndSlide();
            return;
        }

        UpdateAggro();

        Vector3 targetPoint;
        bool standAndAttack = false;

        if (_aggroed && _chaseTarget != null)
        {
            targetPoint = _chaseTarget.GlobalPosition;

            if ((targetPoint - GlobalPosition).Length() <= PlayerAttackRange)
                standAndAttack = true;
        }
        else if (_waypoints != null && _waypointIndex < _waypoints.Length)
        {
            targetPoint = _waypoints[_waypointIndex];

            if ((GlobalPosition - targetPoint).Length() < WaypointReach)
            {
                _waypointIndex++;
                targetPoint = _waypointIndex < _waypoints.Length
                    ? _waypoints[_waypointIndex]
                    : _base.GlobalPosition;
            }
        }
        else
        {
            targetPoint = _base.GlobalPosition;
        }

        float baseDist = (_base.GlobalPosition - GlobalPosition).Length();
        bool atBase = !_aggroed && baseDist <= AttackRange;

        if (standAndAttack || atBase)
        {
            velocity.X = 0.0f;
            velocity.Z = 0.0f;

            // Во время атаки взгляд заморожен для мечника, но лучник может поворачиваться.
            if (!_faceLocked || EnemyType == 1)
            {
                Vector3 face = (standAndAttack && _chaseTarget != null
                    ? _chaseTarget.GlobalPosition
                    : _base.GlobalPosition) - GlobalPosition;
                face.Y = 0.0f;

                if (face.LengthSquared() > 0.0001f)
                {
                    float targetYaw = Mathf.Atan2(-face.X, -face.Z);
                    float yaw = Mathf.LerpAngle(Rotation.Y, targetYaw, Mathf.Clamp(TurnSpeed * dt, 0.0f, 1.0f));
                    Rotation = new Vector3(0.0f, yaw, 0.0f);
                }
            }

            _attackTimer -= dt;
            if (_attackTimer <= 0.0f)
            {
                _attackTimer = AttackInterval;

                _faceLocked = true;

                if (_pendingPlayer == null && !_pendingPlayerDamage)
                    _pendingPlayer = standAndAttack ? _chaseTarget : null;

                if (_animator != null)
                    _animator.PlayAction("attack");

                if (_relay != null)
                    _relay.Rpc("PushEnemyAttack", EnemyId);

                _shotPending = true;
                _shotTimer = EnemyType == 1 ? ShotReleaseDelay : AttackAnimDelay;
            }
        }
        else
        {
            Vector3 dir = ChooseDirection(targetPoint);

            velocity.X = dir.X * MoveSpeed;
            velocity.Z = dir.Z * MoveSpeed;

            if (dir.LengthSquared() > 0.0001f)
            {
                float targetYaw = Mathf.Atan2(-dir.X, -dir.Z);
                float yaw = Mathf.LerpAngle(Rotation.Y, targetYaw, Mathf.Clamp(TurnSpeed * dt, 0.0f, 1.0f));
                Rotation = new Vector3(0.0f, yaw, 0.0f);
            }

            if (!_shotPending && !_damagePending)
                _attackTimer = 0.0f;
        }

        if (_faceTimer > 0.0f)
        {
            _faceTimer -= dt;
            float faceYaw = Mathf.LerpAngle(Rotation.Y, _faceYaw, Mathf.Clamp(TurnSpeed * 2.0f * dt, 0.0f, 1.0f));
            Rotation = new Vector3(0.0f, faceYaw, 0.0f);
        }

        if (_knockTimer > 0.0f)
        {
            _knockTimer -= dt;
            float k = Mathf.Clamp(_knockTimer / KnockbackTime, 0.0f, 1.0f);
            velocity.X += _knockback.X * k;
            velocity.Z += _knockback.Z * k;
        }

        // Окно касания оружия: выключилось по таймеру — атака завершена.
        if (_hitAreaActive)
        {
            _hitAreaTimer -= dt;
            if (_hitAreaTimer <= 0.0f)
            {
                SetHitAreaActive(false);
                _faceLocked = false;
            }
        }

        if (_shotPending)
        {
            _shotTimer -= dt;
            if (_shotTimer <= 0.0f)
            {
                _shotPending = false;
                ReleaseAttack();
            }
        }

        if (_damagePending)
        {
            _damageTimer -= dt;
            if (_damageTimer <= 0.0f)
            {
                _damagePending = false;

                if (_pendingPlayerDamage)
                {
                    if (_relay != null)
                        _relay.Rpc("PushPlayerDamage", _pendingOwner, PlayerDamage, GlobalPosition);
                }
                else if (_baseScript != null)
                {
                    _baseScript.TakeDamage(BaseDamage);
                }
                else
                {
                    GD.PushWarning("Enemy: нет MainBaseScript — урон по базе не проходит");
                }

                _pendingPlayer = null;
                _pendingPlayerDamage = false;
            }
        }

        Velocity = velocity;
        MoveAndSlide();
    }

    private void UpdateAggro()
    {
        Player nearest = null;
        float nearestDist = float.MaxValue;

        foreach (Node node in GetTree().GetNodesInGroup("player"))
        {
            Player player = node as Player;
            if (player == null || player.IsDead)
                continue;

            float d = (player.GlobalPosition - GlobalPosition).Length();
            if (d < nearestDist)
            {
                nearestDist = d;
                nearest = player;
            }
        }

        if (_aggroed)
        {
            bool targetGone = _chaseTarget == null || !IsInstanceValid(_chaseTarget) || _chaseTarget.IsDead;
            if (targetGone || nearestDist > BreakRadius)
            {
                _aggroed = false;
                _chaseTarget = null;
                _hasNavTarget = false;
            }
        }
        else if (nearestDist <= AggroRadius)
        {
            _aggroed = true;
            _chaseTarget = nearest;
        }
    }

    private Vector3 ChooseDirection(Vector3 targetPoint)
    {
        Vector3 direct = targetPoint - GlobalPosition;
        direct.Y = 0.0f;

        if (_agent == null)
            return direct.LengthSquared() > 0.0001f ? direct.Normalized() : Vector3.Zero;

        if (!_hasNavTarget || (_navTarget - targetPoint).LengthSquared() > 0.09f)
        {
            _navTarget = targetPoint;
            _hasNavTarget = true;
            _agent.TargetPosition = targetPoint;
        }

        Vector3 next = _agent.GetNextPathPosition() - GlobalPosition;
        next.Y = 0.0f;

        if (next.LengthSquared() > 0.0001f)
            return next.Normalized();

        return direct.LengthSquared() > 0.0001f ? direct.Normalized() : Vector3.Zero;
    }

    private void SetHitAreaActive(bool active)
    {
        _hitAreaActive = active;

        if (_hitArea != null)
            _hitArea.SetDeferred("monitoring", active);
    }

    /// <summary>Клинок коснулся игрока в активном окне удара — урон один раз.</summary>
    private void OnHitAreaBodyEntered(Node body)
    {
        if (!Multiplayer.IsServer() || !_hitAreaActive || _meleeHitDone)
            return;

        Player player = body as Player;
        if (player == null || player.IsDead)
            return;

        _meleeHitDone = true;
        SetHitAreaActive(false);
        _faceLocked = false;

        if (_relay != null)
            _relay.Rpc("PushPlayerDamage", player.GetMultiplayerAuthority(), PlayerDamage, GlobalPosition);
    }

    /// <summary>
    /// Мечник: урон только от касания оружия (Area3D на клинке).
    /// Лучник: стрела летит по прямой, урон принесёт она.
    /// База: не уворачивается, попадание программное.
    /// </summary>
    private void ReleaseAttack()
    {
        Vector3 from = _muzzle != null
            ? _muzzle.GlobalPosition
            : GlobalPosition + Vector3.Up * _muzzleUp + (-GlobalTransform.Basis.Z) * _muzzleForward;

        // Удар по игроку.
        if (_pendingPlayer != null && IsInstanceValid(_pendingPlayer) && !_pendingPlayer.IsDead)
        {
            if (EnemyType == 1)
            {
                Vector3 to = _pendingPlayer.GlobalPosition + Vector3.Up * (1.0f * _pendingPlayer.Scale.X);

                if (_relay != null)
                    _relay.SpawnArrow(from, to, ArrowSpeed, Scale.X,
                        _pendingPlayer.GetMultiplayerAuthority(), PlayerDamage);

                _faceLocked = false;
                return;
            }

            if (_hitArea != null)
            {
                _meleeHitDone = false;
                SetHitAreaActive(true);
                _hitAreaTimer = MeleeHitWindow;
            }
            else
            {
                // Фолбэк: в сцене нет HitBox — старый программный урон.
                _pendingOwner = _pendingPlayer.GetMultiplayerAuthority();
                _pendingPlayerDamage = true;
                _damagePending = true;
                _damageTimer = 0.0f;
                _faceLocked = false;
            }

            return;
        }

        // Удар по базе.
        _pendingPlayerDamage = false;
        _faceLocked = false;

        if (EnemyType == 1)
        {
            Vector3 toBase = _base.GlobalPosition + Vector3.Up * 1.0f;

            if (_relay != null)
                _relay.SpawnArrow(from, toBase, ArrowSpeed, Scale.X, -1, BaseDamage);

            return;
        }

        _damagePending = true;
        _damageTimer = 0.0f;
    }

    public void ReceiveHit(int attackKind, Vector3 attackerPos)
    {
        if (!Multiplayer.IsServer() || _dead)
            return;

        Vector3 away = GlobalPosition - attackerPos;
        away.Y = 0.0f;

        if (away.LengthSquared() > 0.0001f)
        {
            _knockback = away.Normalized() * KnockbackForce;
            _knockTimer = KnockbackTime;

            Vector3 toAttacker = -away.Normalized();
            _faceYaw = Mathf.Atan2(-toAttacker.X, -toAttacker.Z);
            _faceTimer = FaceAttackerTime;
        }

        int raw = attackKind == KindSlash ? SlashDamage : ThrustDamage;
        bool effective = attackKind == WeakToKind;

        _lastCrit = effective ? 1 : 2;
        float mult = effective ? CritMultiplier : ResistMultiplier;
        _lastDamage = Mathf.Max(1, Mathf.RoundToInt(raw * mult));

        _health -= _lastDamage;
        _hitId++;

        if (_health <= 0)
        {
            _health = 0;
            _dead = true;
            _shotPending = false;
            _damagePending = false;
            _knockTimer = 0.0f;
            _faceTimer = 0.0f;
            _aggroed = false;
            _chaseTarget = null;
            _pendingPlayer = null;
            _pendingPlayerDamage = false;
            _corpseTimer = CorpseDelay;

            SetHitAreaActive(false);

            if (_shape != null)
                _shape.Disabled = true;

            if (_animator != null)
                _animator.PlayDeath();

            EmitSignal(SignalName.Died, EnemyId);
        }
        else if (_animator != null)
        {
            _animator.PlayHit();
        }

        ShowDamage(_lastDamage, _lastCrit);
        UpdateHealthLabel();
        BroadcastNow();
    }

    public void PlayNetworkAttack()
    {
        if (_animator != null && !_dead)
            _animator.PlayAction("attack");
    }

    private void BroadcastState(float dt)
    {
        if (_relay == null)
            return;

        _sendTimer += dt;
        if (_sendTimer < SendInterval)
            return;

        _sendTimer = 0.0;
        BroadcastNow();
    }

    private void BroadcastNow()
    {
        if (_relay == null)
            return;

        float speed = new Vector2(Velocity.X, Velocity.Z).Length();

        _relay.Rpc("PushEnemyState", EnemyId, GlobalPosition, Rotation.Y, speed,
            _health, _dead, _hitId, _lastDamage, _lastCrit);
    }

    public void ApplyNetworkState(Vector3 position, float yaw, float speed, int health,
                                  bool dead, int hitId, int lastDamage, int lastCrit)
    {
        _netPosition = position;
        _netYaw = yaw;
        _netSpeed = speed;
        _hasNetState = true;

        bool wasDead = _dead;
        _health = health;
        _dead = dead;

        if (hitId != _hitId)
        {
            _hitId = hitId;
            ShowDamage(lastDamage, lastCrit);

            if (_dead && !wasDead)
            {
                if (_shape != null)
                    _shape.Disabled = true;

                if (_animator != null)
                    _animator.PlayDeath();
            }
            else if (!_dead && _animator != null)
            {
                _animator.PlayHit();
            }
        }

        UpdateHealthLabel();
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

    private void UpdateHealthLabel()
    {
        if (_healthLabel == null)
            return;

        _healthLabel.Text = _dead ? "" : _health + " / " + MaxHealth;
    }

    private void ShowDamage(int damage, int crit)
    {
        if (damage <= 0)
            return;

        Label3D label = new Label3D();
        label.Text = crit == 1 ? damage + "!" : damage.ToString();
        label.FontSize = crit == 1 ? 64 : 44;
        label.PixelSize = 0.01f;
        label.Billboard = BaseMaterial3D.BillboardModeEnum.Enabled;
        label.OutlineSize = 8;
        label.Modulate = crit == 1
            ? new Color(1.0f, 0.85f, 0.2f)
            : new Color(0.75f, 0.75f, 0.75f);
        label.Position = new Vector3(0.0f, 2.5f, 0.0f);
        AddChild(label);

        Tween tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(label, "position", new Vector3(0.0f, 3.4f, 0.0f), 0.8f);
        tween.TweenProperty(label, "modulate:a", 0.0f, 0.8f);
        tween.SetParallel(false);
        tween.TweenCallback(Callable.From(label.QueueFree));
    }

    private static MainBaseScript FindBaseScript(Node node)
    {
        if (node is MainBaseScript self)
            return self;

        foreach (Node child in node.GetChildren())
        {
            MainBaseScript found = FindBaseScript(child);
            if (found != null)
                return found;
        }

        Node parent = node.GetParent();
        if (parent is MainBaseScript parentScript)
            return parentScript;

        return null;
    }

    private static Node3D FindNamed(Node root, string name)
    {
        if (root is Node3D node3d && root.Name.ToString() == name)
            return node3d;

        foreach (Node child in root.GetChildren())
        {
            Node3D found = FindNamed(child, name);
            if (found != null)
                return found;
        }

        return null;
    }
}