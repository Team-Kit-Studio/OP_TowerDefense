using Godot;

/// <summary>Простой спавнер для проверки боя: чередует мечника и лучника. Только сервер.</summary>
public partial class EnemySpawner : Node
{
    [ExportSubgroup("Пауза между спавнами, сек")]
    [Export(PropertyHint.Range, "0.5,20,0.5")]
    public float Interval = 4.0f;

    [ExportSubgroup("Максимум живых врагов")]
    [Export(PropertyHint.Range, "1,40,1")]
    public int MaxAlive = 8;

    [ExportSubgroup("Первая задержка, сек")]
    [Export(PropertyHint.Range, "0,20,0.5")]
    public float StartDelay = 3.0f;

    [ExportSubgroup("Узел с точками спавна")]
    [Export] public NodePath SpawnPointsPath = "../SpawnPoints";

    [ExportSubgroup("Спавнить сразу при старте")]
    [Export] public bool Enabled = true;

    private EnemiesRelay _relay;
    private Godot.Node3D _points;
    private float _timer;
    private int _nextType;

    public override void _Ready()
    {
        _relay = GetTree().GetFirstNodeInGroup("enemies") as EnemiesRelay;
        _points = GetNodeOrNull<Godot.Node3D>(SpawnPointsPath);
        _timer = StartDelay;

        if (_relay == null)
            GD.PushWarning("EnemySpawner: узел Enemies не найден в группе 'enemies'");
        if (_points == null)
            GD.PushWarning("EnemySpawner: не найден узел SpawnPoints");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Enabled || !Multiplayer.IsServer() || _relay == null || _points == null)
            return;

        if (_points.GetChildCount() == 0)
            return;

        _timer -= (float)delta;
        if (_timer > 0.0f)
            return;

        _timer = Interval;

        if (_relay.AliveCount >= MaxAlive)
            return;

        int index = (int)(GD.Randi() % (uint)_points.GetChildCount());
        Godot.Node3D point = _points.GetChild<Godot.Node3D>(index);

        _relay.SpawnEnemy(_nextType, point.GlobalPosition);
        _nextType = _nextType == 0 ? 1 : 0;
    }
}