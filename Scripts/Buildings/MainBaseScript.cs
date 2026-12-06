using Godot;

/// <summary>Главная база. Урон наносит только сервер, состояние рассылается по RPC.</summary>
public partial class MainBaseScript : StaticBody3D
{
    [Signal] public delegate void BaseDestroyedEventHandler();

    [ExportSubgroup("Максимальное здоровье базы")]
    [Export] public int MaxHealth { get; set; } = 500;

    private int _currentHealth;
    private bool _isDestroyed;

    public bool IsDestroyed { get { return _isDestroyed; } }
    public int CurrentHealth { get { return _currentHealth; } }
    public int MaxHealthValue { get { return MaxHealth; } }

    [ExportGroup("Сеть — заполняет сервер")]

    [Export] public int SyncHealth;
    [Export] public bool SyncDestroyed;

    public override void _Ready()
    {
        AddToGroup("base");

        _currentHealth = MaxHealth;
        _isDestroyed = false;
        SyncHealth = _currentHealth;
        SyncDestroyed = false;
    }

    public void TakeDamage(int damage)
    {
        if (_isDestroyed || damage <= 0)
            return;

        if (!Multiplayer.IsServer())
            return;

        _currentHealth -= damage;

        if (_currentHealth <= 0)
        {
            _currentHealth = 0;
            _isDestroyed = true;
            EmitSignal(SignalName.BaseDestroyed);
        }

        SyncHealth = _currentHealth;
        SyncDestroyed = _isDestroyed;

        Rpc("SyncBaseState", _currentHealth, _isDestroyed);
    }

    /// <summary>Обновляем и экспорты, и внутренние поля — иначе клиент показывает старое HP.</summary>
    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SyncBaseState(int health, bool destroyed)
    {
        SyncHealth = health;
        SyncDestroyed = destroyed;
        _currentHealth = health;
        _isDestroyed = destroyed;
    }
}