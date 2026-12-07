using Godot;
public partial class MagicArrow : TowerAttack
{
	[ExportGroup("Projectile")]
	[Export] public PackedScene ProjectileScene { get; set; }
	[Export] public Node3D ProjectileSpawn { get; set; }

	private ArrowPool _arrowPool;
	private AttackDefinition AttackData;

	public override void _Ready()
	{
		base._Ready();

		AttackData = GD.Load<AttackDefinition>(
            "res://Scripts/Combat/MagicArrowAttack.tres"
		);

		_arrowPool = GetParent().GetNode<ArrowPool>("ArrowPool");

		if (AttackData == null )
		{
			GD.PushError("MagicArrow: Не удалось загрузить MagicArrowAttack.tres!");
		}
	}

	protected override void Attack(Enemy target)
	{
		if (!Multiplayer.IsServer()) return;

		if (_arrowPool == null)
		{
			GD.PushError("MagicArrow: ArrowPool не найден!");
			return;
		}

		if (!IsInstanceValid(target) || target.IsDead) return;

		MagicArrowProjectile projectile = _arrowPool.GetProjectile();

		if (projectile == null) return;

		projectile.GlobalTransform = ProjectileSpawn.GlobalTransform;
		projectile.SetActive(true);
		projectile.Initialize(target, AttackData);
	}
}
