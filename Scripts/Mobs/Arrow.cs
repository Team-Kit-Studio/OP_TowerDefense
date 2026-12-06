using Godot;

/// <summary>
/// Стрела: летит по прямой, зафиксированной при выстреле, пока не встретит коллизию
/// или не пройдёт LifeTime секунд. Урон наносит касание цели, а не таймер.
/// Сервер проверяет попадание сферой и лучом; клиенты летят визуально и получают
/// точку остановки по RPC.
/// </summary>
public partial class Arrow : Node3D
{
    [ExportSubgroup("Сколько торчит в цели, сек")]
    [Export(PropertyHint.Range, "0,3,0.1")]
    public float StickTime = 1.0f;

    [ExportSubgroup("Максимальное время полёта, сек")]
    [Export(PropertyHint.Range, "1,60,1")]
    public float LifeTime = 30.0f;

    private Vector3 _dir = Vector3.Forward;
    private float _speed;
    private float _hitRadius = 1.0f;
    private long _targetPeerId = -1;
    private int _damage;
    private int _arrowId;
    private EnemiesRelay _relay;

    private bool _stuck;
    private float _stickTimer;
    private float _life;

    /// <summary>Задаёт полёт. Вызывается сразу после создания стрелы.</summary>
    public void Setup(int id, Vector3 direction, float speed, float hitRadius,
                      long targetPeerId, int damage)
    {
        _arrowId = id;
        _dir = direction;
        _speed = speed;
        _hitRadius = hitRadius;
        _targetPeerId = targetPeerId;
        _damage = damage;
        _relay = GetTree().GetFirstNodeInGroup("enemies") as EnemiesRelay;

        LookAt(GlobalPosition + _dir, Vector3.Up);
    }

    /// <summary>Останавливает стрелу в точке (попадание или столкновение с миром).</summary>
    public void Stick(Vector3 position)
    {
        GlobalPosition = position;
        _stuck = true;
        _stickTimer = StickTime;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        _life += dt;
        if (_life > LifeTime)
        {
            QueueFree();
            return;
        }

        if (_stuck)
        {
            _stickTimer -= dt;
            if (_stickTimer <= 0.0f)
                QueueFree();

            return;
        }

        Vector3 from = GlobalPosition;
        GlobalPosition = from + _dir * (_speed * dt);

        // Попадания и столкновения считает только сервер.
        if (!Multiplayer.IsServer())
            return;

        // Сфера по цели: честное касание даже на больших шагах.
        if (_targetPeerId >= 0)
        {
            Player target = FindPlayer(_targetPeerId);
            if (target != null && !target.IsDead)
            {
                Vector3 center = target.GlobalPosition + Vector3.Up * (1.0f * target.Scale.X);
                if ((GlobalPosition - center).Length() <= _hitRadius)
                {
                    Hit();
                    return;
                }
            }
        }
        else
        {
            Node baseNode = GetTree().GetFirstNodeInGroup("base");
            if (baseNode is Node3D base3d)
            {
                Vector3 center = base3d.GlobalPosition + Vector3.Up;
                if ((GlobalPosition - center).Length() <= _hitRadius)
                {
                    Hit();
                    return;
                }
            }
        }

        // Луч по сегменту полёта: любая коллизия мира останавливает стрелу.
        PhysicsDirectSpaceState3D space = GetWorld3D().DirectSpaceState;
        if (space == null)
            return;

        PhysicsRayQueryParameters3D query = new PhysicsRayQueryParameters3D();
        query.From = from;
        query.To = GlobalPosition;

        Godot.Collections.Dictionary result = space.IntersectRay(query);
        if (result.Count == 0)
            return;

        Node collider = result["collider"].AsGodotObject() as Node;

        if (collider is Player player && player.GetMultiplayerAuthority() == _targetPeerId)
        {
            Hit();
            return;
        }

        if (collider is MainBaseScript)
        {
            Hit();
            return;
        }

        Vector3 point = result["position"].AsVector3();

        if (_relay != null)
            _relay.Rpc("ArrowStickRpc", _arrowId, point);

        Stick(point);
    }

    private void Hit()
    {
        if (_relay != null)
        {
            // Точка отдачи — позади стрелы вдоль полёта: игрока толкает по направлению стрелы.
            Vector3 knockFrom = GlobalPosition - _dir * 5.0f;

            _relay.ApplyArrowDamage(_targetPeerId, _damage, knockFrom);
            _relay.Rpc("ArrowStickRpc", _arrowId, GlobalPosition);
        }

        Stick(GlobalPosition);
    }

    private Player FindPlayer(long peerId)
    {
        foreach (Node node in GetTree().GetNodesInGroup("player"))
        {
            Player player = node as Player;
            if (player != null && player.GetMultiplayerAuthority() == peerId)
                return player;
        }
        return null;
    }
}