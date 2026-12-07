using Godot;

public abstract partial class TowerAttack : Node
{
    [Export] public float AttackCooldown { get; set; } = 1.0f;

    protected Tower Tower { get; private set; }

    private float _cooldownTimer;

    public override void _Ready()
    {
        Tower = GetParent<Tower>();

        if (Tower == null)
        {
            GD.PushError($"{Name}: TowerAttack должен быть дочерним узлом Tower");
        }
    }

    public override void _Process(double delta)
    {
        if (!Multiplayer.IsServer() || Tower == null) return;

        if (_cooldownTimer > 0f)
        {
            _cooldownTimer -= (float)delta;
            return;
        }

        Enemy target = Tower.CurrentTarget;

        if (!CanAttack(target))
            return;

        Attack(target);
        _cooldownTimer = AttackCooldown;
    }

    protected virtual bool CanAttack(Enemy target)
    {
        return IsInstanceValid(target) && !target.IsDead;
    }

    protected abstract void Attack(Enemy target);
}
