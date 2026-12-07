using Godot;
using System.Reflection.Metadata.Ecma335;

public partial class MagicArrowProjectile : Area3D
{
	private enum ArrowState
	{
		Spawn,
		BezierFlight,
		Hovering,
		Homing
	}

	[ExportGroup("Праметры снаряда")]
	[Export] public float Speed { get; set; } = 12f;
	[Export] public float Duration { get; set; } = 0.4f;
	[Export] public float TurnSpeed { get; set; } = 8f;

	[ExportGroup("Параметры движения по кривой Безье")]
	[Export] public float BezierSideDistance { get; set; } = 0.8f;
	[Export] public float BezierHeight { get; set; } = 1.2f;
	[Export] public float BezierDuration { get; set; } = 0.8f;
	[Export] public float BezierCurveDepth { get; set; } = 0.8f;

	[ExportGroup("Парметры зависания сраняда")]
	[Export] public float HoverDuration { get; set; } = 0.4f;
	[Export] public float HoverAmplitude { get; set; } = 0.15f;
	[Export] public float HoverFrequency { get; set; } = 2.5f;
	[Export] public float HoverTurnSpeed { get; set; } = 5f;

	private ArrowState _state = ArrowState.Spawn;

	private ArrowPool _arrowPool;
	private Enemy _target;
	private AttackDefinition _attackData;

	private float _stateTimer;

	private bool _initialized;
	private bool _hasHit;

	private Vector3 _bezierStart;
	private Vector3 _bezierControl;
	private Vector3 _bezierEnd;

	private Vector3 _hoverPosition;

	private Vector3 _direction = Vector3.Forward;

	public override void _Ready()
	{
		BodyEntered += OnBodyEntered;
		_arrowPool = GetParent<ArrowPool>();

		SetActive(false);
	}

	public override void _PhysicsProcess(double delta)
	{
		if (!Multiplayer.IsServer()) return;
		
		if (!_initialized || _hasHit) return;

		if (!IsInstanceValid(_target) || _target.IsDead)
		{
			ReturnToPool();
			return;
		}

		float dt = (float)delta;

		switch (_state)
		{
			case ArrowState.Spawn:
				ProcessSpawn();
				break;

			case ArrowState.BezierFlight:
				ProcessBezierFlight(dt);
				break;

			case ArrowState.Hovering:
				ProcessHovering(dt);
				break;

			case ArrowState.Homing:
				ProcessHoming(dt);
				break;
		}
	}
	// ——–—— Движение по кривой Безье —————
    private Vector3 CalculateBezierPoint(float t)
    {
        float oneMinusT = 1f - t;
        return
            oneMinusT * oneMinusT * _bezierStart +
            2f * oneMinusT * t * _bezierControl +
            t * t * _bezierEnd;
    }

    private void CalculateBezierPath()
    {
        Vector3 targetDirection = (_target.GlobalPosition - _bezierStart).Normalized();

		_bezierEnd = new Vector3(
			_bezierStart.X + targetDirection.X * BezierSideDistance,
			_bezierStart.Y + BezierHeight,
			_bezierStart.Z + targetDirection.Z * BezierSideDistance
		);

		_bezierControl =
			(_bezierStart + _bezierEnd) * 0.5f
			+ Vector3.Up * BezierCurveDepth;
    }

    private void ProcessBezierFlight(float delta)
    {
        _stateTimer += delta;

        float progress = Mathf.Clamp(
            _stateTimer / BezierDuration,
            0f,
            1f
        );

        float easedProgress = Mathf.SmoothStep(0f, 1f, progress);

        GlobalPosition = CalculateBezierPoint(easedProgress);

        Vector3 nextPoint = CalculateBezierPoint(Mathf.Min(easedProgress + 0.01f, 1f));

        Vector3 direction = (nextPoint - GlobalPosition).Normalized();

        if (direction.LengthSquared() > 0.001f)
        {
            _direction = direction;
            LookAt(GlobalPosition + _direction, Vector3.Up);
        }

        if (progress >= 1f)
        {
            GlobalPosition = _bezierEnd;
            _hoverPosition = _bezierEnd;

            _state = ArrowState.Hovering;
            _stateTimer = 0f;
        }
    }

	// ----- Спавн стрелы -----
    private void ProcessSpawn()
	{
		_state = ArrowState.BezierFlight;
		_stateTimer = 0f;
	}
	
	// ----- Зависание стрелы -----
	private void ProcessHovering(float delta)
	{
		_stateTimer += delta;

		float hoverOffset =
			Mathf.Sin(_stateTimer * HoverFrequency * Mathf.Tau) * HoverAmplitude;

		GlobalPosition = _hoverPosition + Vector3.Up * hoverOffset;

		Vector3 targetDirection = _target.GlobalPosition - GlobalPosition;

		if (targetDirection.LengthSquared() > 0.001f)
		{
			targetDirection = targetDirection.Normalized();

			Basis targetBasis = Basis.LookingAt(
				targetDirection,
				Vector3.Up
			);

			Quaternion currentRotation = GlobalBasis.GetRotationQuaternion();
			Quaternion targetRotation = targetBasis.GetRotationQuaternion();

			GlobalBasis = new Basis(
				currentRotation.Slerp(
					targetRotation, Mathf.Clamp(
						HoverTurnSpeed * delta,
						0f,
						1f)
				)
			);
		}

		if (_stateTimer >= HoverDuration)
		{
			_direction = -GlobalBasis.Z.Normalized();

			_state = ArrowState.Homing;
			_stateTimer = 0f;
		}
	}

	// ----- Полёт стрелы -----
	private void ProcessHoming(float delta)
	{
		Vector3 targetPosition = _target.GlobalPosition
			+ Vector3.Up * 0.5f;

		Vector3 toTarget = targetPosition - GlobalPosition;

		if (toTarget.LengthSquared() < 0.01f)
		{
			ReturnToPool();
			return;
		}

		Vector3 desiredDirection = toTarget.Normalized();

		float turnAmount = Mathf.Clamp(
			TurnSpeed * delta,
			0f,
			1f
		);

		_direction = _direction.Slerp( desiredDirection, turnAmount ).Normalized();

		GlobalPosition += _direction * Speed * delta;

		if (_direction.LengthSquared() > 0.001f)
		{
			LookAt(GlobalPosition + _direction, Vector3.Up);
		}
	}

	private void ReturnToPoolDeferred()
	{
		_arrowPool.ReturnProjectile(this);
	}

	private void ReturnToPool()
	{
		if (_arrowPool == null)
		{
			GD.PushError("MagicArrowProjectile: ArrowPool не найден!");
			SetActive(false);
			return;
		}

		CallDeferred(nameof(ReturnToPoolDeferred));
	}

	private void OnBodyEntered(Node3D body)
	{
		if (!Multiplayer.IsServer() || _hasHit) return;
		if (body is not Enemy enemy) return;
		if (!IsInstanceValid(enemy) || enemy.IsDead) return;
		if (_attackData == null) return;

		_hasHit = true;

		DamageInfo damageInfo = new DamageInfo(
			_attackData.DamageType,
			_attackData.BaseDamage,
			GlobalPosition
		);

		enemy.ApplyDamage(damageInfo);

		ReturnToPool();
	}

    public void Initialize(Enemy target, AttackDefinition attackData)
    {
        if (!IsInstanceValid(target) || target.IsDead)
        {
            ReturnToPool();
            return;
        }

		if (attackData == null)
		{
			GD.PushError("MagicArrowProjectile: AttackDefenition не назначен!");
			ReturnToPool();
			return;
		}

		_attackData = attackData;

        _target = target;

        _bezierStart = GlobalPosition;

        CalculateBezierPath();

        _hoverPosition = _bezierEnd;

        _state = ArrowState.Spawn;
        _stateTimer = 0f;

        _direction = Vector3.Up;

        _initialized = true;
    }

    public void SetActive(bool active)
	{
		Visible = active;
		SetPhysicsProcess(active);
		SetProcess(active);
		Monitoring = active;
		Monitorable = active;
	}

    public void ResetProjectile()
    {
        _target = null;

        _state = ArrowState.Spawn;
        _stateTimer = 0f;

        _initialized = false;
        _hasHit = false;
		_attackData = null;

        _bezierStart = Vector3.Zero;
        _bezierControl = Vector3.Zero;
        _bezierEnd = Vector3.Zero;
        _hoverPosition = Vector3.Zero;

        _direction = Vector3.Up;

        SetActive(false);
    }
}
