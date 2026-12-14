using Godot;

public partial class FireballProjectile : Area3D, IProjectile
{
	[ExportGroup("Параметры полёта")]
	[Export] public float Speed { get; set; } = 10f;
	[Export] public float TurnSpeed { get; set; } = 5f;

	[ExportGroup("Появление снаряда")]
	[Export] public float GrowDuration { get; set; } = 0.5f;
	[Export] public float StartScale { get; set; } = 0.05f;
	[Export] public float HoverDuration { get; set; } = 0.5f;

	private ProjectilePool _projectilePool;
	private Enemy _target;
	private AttackDefinition _attackData;

	private Vector3 _direction = Vector3.Forward;
	private Vector3 _baseScale;

	private float _growTimer;
	private float _hoverTimer;

	private bool _initialized;
	private bool _isGrowing;
	private bool _isHovering;
	private bool _hasHit;

	public override void _Ready()
	{
		BodyEntered += OnBodyEntered;

		_projectilePool = GetParent<ProjectilePool>();
		_baseScale = Scale;

		SetActive(false);
	}

	public override void _PhysicsProcess(double delta)
	{
		if (!Multiplayer.IsServer())
			return;

		if (!_initialized || _hasHit)
			return;

		if (!IsInstanceValid(_target) || _target.IsDead)
		{
			ReturnToPool();
			return;
		}

		float dt = (float)delta;

		if (_isGrowing)
		{
			ProcessGrowing(dt);
			return;
		}

		if (_isHovering)
		{
			ProcessHovering(dt);
			return;
		}

		ProcessHoming(dt);
	}

	private void ProcessGrowing(float delta)
	{
		_growTimer += delta;

		float progress = Mathf.Clamp(
			_growTimer / GrowDuration,
			0f,
			1f
		);

		float easedProgress = Mathf.SmoothStep(
			0f,
			1f,
			progress
		);

		float scaleFactor = Mathf.Lerp(
			StartScale,
			1f,
			easedProgress
		);

		Scale = _baseScale * scaleFactor;

		if (progress >= 1f)
		{
			Scale = _baseScale;

			_isGrowing = false;
			_isHovering = true;
			_hoverTimer = 0f;

			Monitoring = false;
		}
	}

	private void ProcessHovering(float delta)
	{
		_hoverTimer += delta;

		if (_hoverTimer >= HoverDuration)
		{
			_isHovering = false;
			Monitoring = true;
		}
	}

	private void ProcessHoming(float delta)
	{
		Vector3 targetPosition =
			_target.GlobalPosition + Vector3.Up * 0.5f;

		Vector3 toTarget = targetPosition - GlobalPosition;

		if (toTarget.LengthSquared() < 0.01f)
			return;

		Vector3 desiredDirection = toTarget.Normalized();

		float turnAmount = Mathf.Clamp(
			TurnSpeed * delta,
			0f,
			1f
		);

		_direction = _direction
			.Slerp(desiredDirection, turnAmount)
			.Normalized();

		GlobalPosition += _direction * Speed * delta;

		LookAt(
			GlobalPosition + _direction,
			Vector3.Up
		);
	}

	private void OnBodyEntered(Node3D body)
	{
		if (!Multiplayer.IsServer() || _hasHit)
			return;

		if (body != _target)
			return;

		if (!IsInstanceValid(_target) || _target.IsDead)
			return;

		if (_attackData == null)
			return;

		_hasHit = true;

		DamageInfo damageInfo = new DamageInfo(
			_attackData.DamageType,
			_attackData.BaseDamage,
			GlobalPosition
		);

		_target.ApplyDamage(damageInfo);

		if (!_target.IsDead)
		{
			StatusEffectController statusController =
				_target.GetNodeOrNull<StatusEffectController>(
                    "StatusEffectController"
				);

			if (statusController != null)
			{
				statusController.ApplyBurning();
			}
			else
			{
				GD.PushWarning(
                    "FireballProjectile: StatusEffectController не найден!"
				);
			}
		}

		ReturnToPool();
	}

	public void Initialize(
		Enemy target,
		AttackDefinition attackData)
	{
		if (!IsInstanceValid(target) || target.IsDead)
		{
			ReturnToPool();
			return;
		}

		if (attackData == null)
		{
			GD.PushError(
                "FireballProjectile: AttackDefinition не назначен!"
			);

			ReturnToPool();
			return;
		}

		_target = target;
		_attackData = attackData;

		_initialized = true;
		_hasHit = false;

		_growTimer = 0f;
		_hoverTimer = 0f;

		_isGrowing = true;
		_isHovering = false;

		Vector3 targetPosition =
			_target.GlobalPosition + Vector3.Up * 0.5f;

		_direction = (targetPosition - GlobalPosition).Normalized();

		Scale = _baseScale * StartScale;

		Monitoring = false;
	}

	private void ReturnToPoolDeferred()
	{
		_projectilePool.ReturnProjectile(this);
	}

	private void ReturnToPool()
	{
		if (_projectilePool == null)
		{
			GD.PushError(
                "FireballProjectile: ProjectilePool не найден!"
			);

			SetActive(false);
			return;
		}

		CallDeferred(nameof(ReturnToPoolDeferred));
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
		_attackData = null;

		_initialized = false;
		_isGrowing = false;
		_isHovering = false;
		_hasHit = false;

		_growTimer = 0f;
		_hoverTimer = 0f;

		_direction = Vector3.Forward;

		Scale = _baseScale;

		SetActive(false);
	}
}
