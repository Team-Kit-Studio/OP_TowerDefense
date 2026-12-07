using Godot;
using System.Collections.Generic;

public partial class ArrowPool : Node3D
{
    [Export] public PackedScene ProjectileScene { get; set; }
    [Export] public int InitialSize { get; set; } = 5;

    private readonly Queue<MagicArrowProjectile> _projectiles = new();

    public override void _Ready()
    {
        if(!Multiplayer.IsServer()) return;

        if (ProjectileScene == null)
        {
            GD.PushError("ArrowPool: ProjectileScene не назначена!");
            return;
        }

        for (int i = 0; i < InitialSize; i++)
        {
            _projectiles.Enqueue(CreateProjectile());
        }

        GD.Print($"ArrowPool: создано стрел — {_projectiles.Count}");
    }

    private MagicArrowProjectile CreateProjectile()
    {
        MagicArrowProjectile projectile = ProjectileScene.Instantiate<MagicArrowProjectile>();

        AddChild(projectile);
        projectile.SetActive(false);

        return projectile;
    }

    public MagicArrowProjectile GetProjectile()
    {
        if (!Multiplayer.IsServer()) return null;

        if (_projectiles.Count == 0)
        {
            GD.Print("ArrowPool: очередь пуста, создаём новую стрелу");
            return CreateProjectile();
        }

        return _projectiles.Dequeue();
    }

    public void ReturnProjectile(MagicArrowProjectile projectile)
    {
        if (!Multiplayer.IsServer() || projectile == null) return;

        projectile.ResetProjectile();
        _projectiles.Enqueue(projectile);
    }
}
