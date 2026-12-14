
using Godot;

public partial class Fireball : TowerAttack
{
    [ExportGroup("Снаряд")]
    [Export] public Node3D ProjectileSpawn { get; set; }

    private ProjectilePool _projectilePool;
    private AttackDefinition _attackData;

    public override void _Ready()
    {
        base._Ready();

        _attackData = GD.Load<AttackDefinition>(
            "res://Scripts/Combat/FireballAttack.tres"
        );

        _projectilePool = GetParent().GetNode<ProjectilePool>(
            "ProjectilePool"
        );

        if (_attackData == null)
            GD.PushError("FireballAttack: AttackDefinition не найден!");

        if (_projectilePool == null)
            GD.PushError("FireballAttack: ProjectilePool не найден!");

        if (ProjectileSpawn == null)
            GD.PushError("FireballAttack: ProjectileSpawn не назначен!");
    }

    protected override void Attack(Enemy target)
    {
        if (!Multiplayer.IsServer())
            return;

        if (_projectilePool == null ||
            _attackData == null ||
            ProjectileSpawn == null)
            return;

        if (!IsInstanceValid(target) || target.IsDead)
            return;

        Area3D pooledProjectile = _projectilePool.GetProjectile();

        if (pooledProjectile == null)
            return;

        if (pooledProjectile is not FireballProjectile projectile)
        {
            GD.PushError(
                "Fireball: В пуле находится не FireballProjectile!"
            );

            return;
        }

        projectile.GlobalTransform = ProjectileSpawn.GlobalTransform;
        projectile.SetActive(true);
        projectile.Initialize(target, _attackData);
    }
}
