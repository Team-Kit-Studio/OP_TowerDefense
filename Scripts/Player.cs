using Godot;

/// <summary>Режим камеры игрока.</summary>
public enum CameraView
{
    FirstPerson,
    ThirdPerson
}

/// <summary>
/// Игрок с двумя режимами камеры: от первого лица и от третьего.
/// V — переключение режима, колесо мыши — зум в третьем лице.
/// WASD — движение, Shift — спринт, Space — прыжок, Esc — курсор.
/// Анимациями управляет узел Animator (PlayerAnimator).
/// Установка башен пока отключена: нет ни сетки, ни самих башен.
/// </summary>
public partial class Player : CharacterBody3D
{
    [ExportGroup("Движение")]

    /// <summary>Скорость обычной ходьбы, м/с.</summary>
    [ExportSubgroup("Скорость ходьбы, м/с")]
    [Export(PropertyHint.Range, "1,10,0.1")]
    public float WalkSpeed = 4.5f;

    /// <summary>Скорость при зажатом Shift, м/с.</summary>
    [ExportSubgroup("Скорость спринта (Shift), м/с")]
    [Export(PropertyHint.Range, "2,15,0.1")]
    public float SprintSpeed = 7.0f;

    /// <summary>Резкость разгона и торможения.</summary>
    [ExportSubgroup("Разгон: 12 — резко, 3 — с инерцией")]
    [Export(PropertyHint.Range, "1,30,0.5")]
    public float Acceleration = 12.0f;

    /// <summary>Начальная вертикальная скорость прыжка.</summary>
    [ExportSubgroup("Прыжок: 4.5 — примерно 1 метр")]
    [Export(PropertyHint.Range, "2,10,0.1")]
    public float JumpVelocity = 4.5f;

    [ExportGroup("Камера")]

    /// <summary>В каком режиме игра начинается.</summary>
    [ExportSubgroup("Режим при старте")]
    [Export] public CameraView StartView = CameraView.FirstPerson;

    /// <summary>Радиан поворота на пиксель движения мыши.</summary>
    [ExportSubgroup("Мышь: меньше — плавнее обзор")]
    [Export(PropertyHint.Range, "0.0005,0.01,0.0001")]
    public float MouseSensitivity = 0.0025f;

    /// <summary>На сколько метров камера отводится назад в третьем лице.</summary>
    [ExportSubgroup("Отвод камеры в третьем лице, м")]
    [Export(PropertyHint.Range, "1,8,0.1")]
    public float ThirdPersonDistance = 3.5f;

    /// <summary>Ближний предел зума колесом мыши.</summary>
    [ExportSubgroup("Пределы зума колесом, м")]
    [Export(PropertyHint.Range, "0.5,8,0.1")]
    public float MinDistance = 1.5f;

    /// <summary>Дальний предел зума колесом мыши.</summary>
    [Export(PropertyHint.Range, "1,12,0.1")]
    public float MaxDistance = 7.0f;

    /// <summary>На сколько метров одно деление колеса меняет дистанцию.</summary>
    [ExportSubgroup("Шаг зума колесом, м")]
    [Export(PropertyHint.Range, "0.1,2,0.1")]
    public float ZoomStep = 0.5f;

    /// <summary>Как быстро камера перелетает между режимами. Больше — резче.</summary>
    [ExportSubgroup("Скорость перелёта между режимами")]
    [Export(PropertyHint.Range, "1,30,0.5")]
    public float ViewSwitchSpeed = 10.0f;

    /// <summary>Поле зрения в первом лице, градусы.</summary>
    [ExportSubgroup("Поле зрения: первое / третье лицо")]
    [Export(PropertyHint.Range, "50,110,1")]
    public float FirstPersonFov = 75.0f;

    /// <summary>Поле зрения в третьем лице, градусы.</summary>
    [Export(PropertyHint.Range, "50,110,1")]
    public float ThirdPersonFov = 70.0f;

    /// <summary>Режим камеры сменился. true — третье лицо. Пригодится для HUD.</summary>
    [Signal]
    public delegate void ViewChangedEventHandler(bool thirdPerson);

    private Node3D _head;              // точка обзора, крутится по тангажу
    private SpringArm3D _springArm;    // отводит камеру назад и не даёт войти в стену
    private Camera3D _camera;
    private Node3D _model;
    private PlayerAnimator _animator;
    private float _gravity;
    private float _pitch;              // накопленный наклон головы, радианы
    private CameraView _view;
    private float _tpsDistance;        // текущий зум третьего лица
    private float _currentLength;      // текущая длина пружины, плавно меняется

    /// <summary>Сейчас третье лицо? Удобно спрашивать из UI и других систем.</summary>
    public bool IsThirdPerson
    {
        get { return _view == CameraView.ThirdPerson; }
    }

    /// <summary>
    /// Находит ноды, настраивает пружину камеры и стартовый режим.
    /// </summary>
    public override void _Ready()
    {
        _head = GetNodeOrNull<Node3D>("Head");
        _springArm = GetNodeOrNull<SpringArm3D>("Head/SpringArm3D");
        _camera = GetNodeOrNull<Camera3D>("Head/SpringArm3D/Camera3D");
        _model = GetNodeOrNull<Node3D>("Model");
        _animator = GetNodeOrNull<PlayerAnimator>("Animator");

        if (_head == null)
            GD.PushWarning("Player: не найден узел Head");
        if (_springArm == null)
            GD.PushWarning("Player: не найден Head/SpringArm3D — режимы камеры работать не будут");
        if (_camera == null)
            GD.PushWarning("Player: не найден Head/SpringArm3D/Camera3D");
        if (_animator == null)
            GD.PushWarning("Player: на узле Animator нет скрипта PlayerAnimator");

        _gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
        Input.MouseMode = Input.MouseModeEnum.Captured;

        // Пружина камеры не должна цепляться за тело игрока.
        if (_springArm != null)
            _springArm.AddExcludedObject(GetRid());

        // Стартовый режим применяем мгновенно, без перелёта на первом кадре.
        _tpsDistance = ThirdPersonDistance;
        _view = StartView;
        _currentLength = _view == CameraView.FirstPerson ? 0.0f : _tpsDistance;

        if (_springArm != null)
            _springArm.SpringLength = _currentLength;

        ApplyView();
    }

    /// <summary>Возвращает курсор при удалении игрока.</summary>
    public override void _ExitTree()
    {
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    /// <summary>
    /// Обзор мышью, переключение режима по V, зум колесом, Esc — курсор.
    /// Рыскание крутит тело, тангаж — только Head, иначе персонаж завалится.
    /// </summary>
    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            RotateY(-motion.Relative.X * MouseSensitivity);

            float limit = Mathf.DegToRad(80.0f);
            _pitch = Mathf.Clamp(_pitch - motion.Relative.Y * MouseSensitivity, -limit, limit);

            if (_head != null)
                _head.Rotation = new Vector3(_pitch, 0.0f, 0.0f);
        }

        if (@event is InputEventMouseButton button && button.Pressed && IsThirdPerson)
        {
            if (button.ButtonIndex == MouseButton.WheelUp)
                _tpsDistance = Mathf.Clamp(_tpsDistance - ZoomStep, MinDistance, MaxDistance);
            else if (button.ButtonIndex == MouseButton.WheelDown)
                _tpsDistance = Mathf.Clamp(_tpsDistance + ZoomStep, MinDistance, MaxDistance);
        }

        if (@event.IsActionPressed("toggle_view"))
            ToggleView();

        if (@event.IsActionPressed("ui_cancel"))
        {
            Input.MouseMode = Input.MouseMode == Input.MouseModeEnum.Captured
                ? Input.MouseModeEnum.Visible
                : Input.MouseModeEnum.Captured;
        }
    }

    /// <summary>
    /// Основной цикл: гравитация → прыжок → ввод → разгон → MoveAndSlide
    /// → анимации → камера.
    /// </summary>
    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        Vector3 velocity = Velocity;

        if (!IsOnFloor())
            velocity.Y -= _gravity * dt;
        else if (velocity.Y < 0.0f)
            velocity.Y = -0.1f;

        if (IsOnFloor() && Input.IsActionJustPressed("jump"))
            velocity.Y = JumpVelocity;

        Vector2 input = Input.GetVector("move_left", "move_right", "move_forward", "move_back");
        Vector3 direction = (GlobalTransform.Basis * new Vector3(input.X, 0.0f, input.Y)).Normalized();
        float speed = Input.IsActionPressed("sprint") ? SprintSpeed : WalkSpeed;

        float weight = Mathf.Clamp(Acceleration * dt, 0.0f, 1.0f);
        velocity.X = Mathf.Lerp(velocity.X, direction.X * speed, weight);
        velocity.Z = Mathf.Lerp(velocity.Z, direction.Z * speed, weight);

        Velocity = velocity;
        MoveAndSlide();

        float horizontalSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
        if (_animator != null)
            _animator.UpdateLocomotion(horizontalSpeed, IsOnFloor());

        UpdateCamera(dt);
    }

    /// <summary>
    /// Плавно тянет длину пружины к целевой: 0 в первом лице, зум в третьем.
    /// Заодно подгоняет поле зрения под режим.
    /// </summary>
    private void UpdateCamera(float dt)
    {
        if (_springArm == null)
            return;

        float target = IsThirdPerson ? _tpsDistance : 0.0f;
        float weight = Mathf.Clamp(ViewSwitchSpeed * dt, 0.0f, 1.0f);
        _currentLength = Mathf.Lerp(_currentLength, target, weight);
        _springArm.SpringLength = _currentLength;

        if (_camera != null)
        {
            float blend = Mathf.Clamp(_currentLength / Mathf.Max(0.01f, ThirdPersonDistance), 0.0f, 1.0f);
            _camera.Fov = Mathf.Lerp(FirstPersonFov, ThirdPersonFov, blend);
        }
    }

    /// <summary>Переключает режим камеры на противоположный.</summary>
    public void ToggleView()
    {
        SetView(IsThirdPerson ? CameraView.FirstPerson : CameraView.ThirdPerson);
    }

    /// <summary>Задаёт режим камеры напрямую — можно звать из UI или кат-сцены.</summary>
    public void SetView(CameraView view)
    {
        if (_view == view)
            return;

        _view = view;
        ApplyView();
    }

    /// <summary>
    /// Применяет видимость тела под текущий режим и уведомляет подписчиков.
    /// В первом лице меш не рисуется, но продолжает отбрасывать тень.
    /// </summary>
    private void ApplyView()
    {
        if (_model != null)
            SetModelShadowOnly(_model, !IsThirdPerson);

        EmitSignal(SignalName.ViewChanged, IsThirdPerson);
    }

    /// <summary>
    /// Рекурсивно переключает меши модели между «только тень» и обычной отрисовкой.
    /// </summary>
    private static void SetModelShadowOnly(Node node, bool shadowOnly)
    {
        if (node is MeshInstance3D mesh)
        {
            mesh.CastShadow = shadowOnly
                ? GeometryInstance3D.ShadowCastingSetting.ShadowsOnly
                : GeometryInstance3D.ShadowCastingSetting.On;
        }

        foreach (Node child in node.GetChildren())
            SetModelShadowOnly(child, shadowOnly);
    }
}