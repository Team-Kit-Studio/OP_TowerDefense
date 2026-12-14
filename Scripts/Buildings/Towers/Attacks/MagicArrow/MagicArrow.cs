using Godot;
public partial class MagicArrow : TowerAttack
{
	[ExportGroup("Projectile")]
	[Export] public PackedScene ProjectileScene { get; set; }
	[Export] public Node3D ProjectileSpawn { get; set; }

	private ProjectilePool _projectilePool;
	private AttackDefinition AttackData;

	public override void _Ready()
	{
		base._Ready();

		AttackData = GD.Load<AttackDefinition>(
            "res://Scripts/Combat/MagicArrowAttack.tres"
		);

		_projectilePool = GetParent().GetNode<ProjectilePool>("ProjectilePool");

		if (AttackData == null )
		{
			GD.PushError("MagicArrow: Не удалось загрузить MagicArrowAttack.tres!");
		}
	}

	protected override void Attack(Enemy target)
	{
		if (!Multiplayer.IsServer()) return;

		if (_projectilePool == null)
		{
			GD.PushError("MagicArrow: ProjectilePool не найден!");
			return;
		}

		if (!IsInstanceValid(target) || target.IsDead) return;

		Area3D pooledProjectile = _projectilePool.GetProjectile();

		if (pooledProjectile == null) return;

		if (pooledProjectile is not MagicArrowProjectile projectile)
		{
			GD.PushError("MagicArrow: получен снаряд неправильного типа!");
			return;
		}

		projectile.GlobalTransform = ProjectileSpawn.GlobalTransform;
		projectile.SetActive(true);
		projectile.Initialize(target, AttackData);
	}
}
