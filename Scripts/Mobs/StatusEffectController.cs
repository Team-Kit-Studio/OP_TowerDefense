
using Godot;

public partial class StatusEffectController : Node
{
	[Export] public int BurnDamagePerTick { get; set; } = 5;
	[Export] public float BurnTickInterval { get; set; } = 1.0f;
	[Export] public float BurnDuration { get; set; } = 4.0f;

	private Enemy _enemy;

	private float _burnTimeRemaining;
	private float _burnTickTimer;
	private bool _isBurning;

	public override void _Ready()
	{
		_enemy = GetParent<Enemy>();
	}

	public override void _Process(double delta)
	{
		if (!Multiplayer.IsServer())
			return;

		if (!_isBurning || !IsInstanceValid(_enemy) || _enemy.IsDead)
		{
			StopBurning();
			return;
		}

		float deltaTime = (float)delta;

		_burnTimeRemaining -= deltaTime;
		_burnTickTimer += deltaTime;

		while (_burnTickTimer >= BurnTickInterval &&
			   _burnTimeRemaining > 0.0f)
		{
			_burnTickTimer -= BurnTickInterval;

			DamageInfo damage = new DamageInfo(
				DamageType.Fire,
				BurnDamagePerTick,
				_enemy.GlobalPosition
			);

			_enemy.ApplyDamage(damage);

			if (_enemy.IsDead)
			{
				StopBurning();
				return;
			}
		}

		if (_burnTimeRemaining <= 0.0f)
			StopBurning();
	}

	public void ApplyBurning()
	{
		if (!Multiplayer.IsServer())
			return;

		if (!IsInstanceValid(_enemy) || _enemy.IsDead)
			return;

		if (BurnDamagePerTick <= 0 ||
			BurnTickInterval <= 0.0f ||
			BurnDuration <= 0.0f)
			return;

		_burnTimeRemaining = BurnDuration;
		_burnTickTimer = 0.0f;
		_isBurning = true;
	}

	private void StopBurning()
	{
		_isBurning = false;
		_burnTimeRemaining = 0.0f;
		_burnTickTimer = 0.0f;
	}
}
