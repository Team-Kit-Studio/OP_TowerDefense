using Godot;
using System.Collections.Generic;

public partial class ProjectilePool : Node3D
{
	[Export] public PackedScene ProjectileScene { get; set; }
	[Export] public int InitialSize { get; set; } = 5;

	private readonly Queue<Area3D> _projectiles = new();

	public override void _Ready()
	{
		if(!Multiplayer.IsServer()) return;

		if (ProjectileScene == null)
		{
			GD.PushError("ProjectilePool: ProjectileScene не назначена!");
			return;
		}

		for (int i = 0; i < InitialSize; i++)
		{
			Area3D projectile = CreateProjectile();

			if (projectile != null) 
				_projectiles.Enqueue(projectile);
		}

		GD.Print($"ProjectilePool: создано стрел — {_projectiles.Count}");
	}

	private Area3D CreateProjectile()
	{
		Area3D projectile = ProjectileScene.Instantiate<Area3D>();
		
		if (projectile is not IProjectile projectilelogic)
		{
			GD.PushError("ProjectilePool: снаряд не реализует IProjectile!");
			projectile.Free();
			return null;
		}

		AddChild(projectile);
		projectilelogic.SetActive(false);

		return projectile;
	}

	public Area3D GetProjectile()
	{
		if (!Multiplayer.IsServer()) return null;

		if (_projectiles.Count == 0)
		{
			GD.Print("ProjectilePool: очередь пуста, создаём новую стрелу");
			return CreateProjectile();
		}

		return _projectiles.Dequeue();
	}

	public void ReturnProjectile(Area3D projectile)
	{
		if (!Multiplayer.IsServer() || projectile == null) return;

		if (projectile is not IProjectile projectilelogic)
		{
			GD.PushError("ProjectilePool: возвращаемый объект не раелизует IProjectile!");
			return;
		}

		projectilelogic.ResetProjectile();
		_projectiles.Enqueue(projectile);
	}
}
