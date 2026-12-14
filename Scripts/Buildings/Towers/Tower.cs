using Godot;
using System.Collections.Generic;

public partial class Tower : StaticBody3D
{
    [ExportGroup("Target Selection")]
    [Export] public TargetPriority TargetSelection = TargetPriority.Nearest;

    public Enemy CurrentTarget => _currentTarget;

    private Godot.Area3D _detectionArea;
    private readonly List<Enemy> _enemies = new();
    private Enemy _currentTarget;

    public enum TargetPriority
    {
        Nearest,
        LowestHealth,
        HighestHealth
    }

    public override void _Ready()
    {
        if (!Multiplayer.IsServer()) return;

        _detectionArea = GetNode<Godot.Area3D>("Area3D");

        _detectionArea.BodyEntered += OnBodyEntered;
        _detectionArea.BodyExited += OnBodyExited;

        GD.Print($"Tower {Name}: Система поиска врагов запущена");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Multiplayer.IsServer()) return;

        UpdateEnemyList();
        SelectTarget();
    }

    private void OnBodyEntered(Godot.Node3D body)
    {
        if (!body.IsInGroup("enemy")) return;
        if (body is not Enemy enemy) return;
        if (enemy.IsDead) return;
        if (_enemies.Contains(enemy)) return;

        _enemies.Add(enemy);

        GD.Print($"Tower {Name}: обнаружен враг ID {enemy.EnemyId}");
    }

    private void OnBodyExited(Godot.Node3D body)
    {
        if (body is not Enemy enemy) return;

        _enemies.Remove(enemy);

        GD.Print($"Tower {Name}: враг ID {enemy.EnemyId} покинул зону");

        if (_currentTarget == enemy)
            _currentTarget = null;
    }

    private void UpdateEnemyList()
    {
        _enemies.RemoveAll(enemy =>
            !GodotObject.IsInstanceValid(enemy) ||
            enemy.IsQueuedForDeletion() ||
            enemy.IsDead
        );

        if (_currentTarget != null && 
            (!GodotObject.IsInstanceValid(_currentTarget) ||
            _currentTarget.IsQueuedForDeletion() ||
            _currentTarget.IsDead ||
            !_enemies.Contains(_currentTarget)))
        {
            _currentTarget = null;
        }
    }

    private void SelectTarget()
    {
        Enemy selectedEnemy = null;

        foreach (Enemy enemy in _enemies)
        {
            if (!GodotObject.IsInstanceValid(enemy))
                continue;

            if (enemy.IsQueuedForDeletion() || enemy.IsDead)
                continue;

            if (selectedEnemy == null)
            {
                selectedEnemy = enemy;
                continue;
            }

            bool shouldSelect = false;

            switch (TargetSelection)
            {
                case TargetPriority.Nearest:
                    {
                        float currentDistance =
                            GlobalPosition.DistanceSquaredTo(enemy.GlobalPosition);

                        float selectedDistance =
                            GlobalPosition.DistanceSquaredTo(selectedEnemy.GlobalPosition);

                        shouldSelect = currentDistance < selectedDistance;
                        break;
                    }

                case TargetPriority.LowestHealth:
                    {
                        shouldSelect = enemy.Health < selectedEnemy.Health;
                        break;
                    }

                case TargetPriority.HighestHealth:
                    {
                        shouldSelect = enemy.Health > selectedEnemy.Health;
                        break;
                    }
            }

            if (shouldSelect)
                selectedEnemy = enemy;
        }

        if (_currentTarget == selectedEnemy)
            return;

        _currentTarget = selectedEnemy;

        if (_currentTarget != null)
        {
            GD.Print(
                $"Tower {Name}: выбрана цель ID {_currentTarget.EnemyId}, " +
                $"HP: {_currentTarget.Health}"
            );
        }
        else
        {
            GD.Print($"Tower {Name}: цели отсутствуют.");
        }
    }

}
