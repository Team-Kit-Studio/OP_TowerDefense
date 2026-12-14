using Godot;

/// <summary>Стрела: летит по прямой в цель, носом по курсу, торчит и исчезает. Визуал для всех.</summary>
public partial class Arrow : Godot.Node3D
{
    [ExportSubgroup("Скорость полёта, м/с")]
    [Export(PropertyHint.Range, "5,60,1")]
    public float Speed = 18.0f;

    [ExportSubgroup("Сколько торчит в цели, сек")]
    [Export(PropertyHint.Range, "0,3,0.1")]
    public float StickTime = 1.0f;

    [ExportSubgroup("Страховка от вечного полёта, сек")]
    [Export] public float LifeTime = 5.0f;

    private Vector3 _target;
    private bool _stuck;
    private float _stickTimer;
    private float _life;

    public void Launch(Vector3 target, float speed)
    {
        _target = target;
        Speed = speed;

        Vector3 dir = _target - GlobalPosition;
        if (dir.LengthSquared() > 0.0001f)
            LookAt(_target, Vector3.Up);
    }

    public override void _Process(double delta)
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

        Vector3 to = _target - GlobalPosition;
        float distance = to.Length();
        float step = Speed * dt;

        if (distance <= step || distance < 0.001f)
        {
            GlobalPosition = _target;
            _stuck = true;
            _stickTimer = StickTime;
            return;
        }

        GlobalPosition += to / distance * step;
        LookAt(_target, Vector3.Up);
    }
}