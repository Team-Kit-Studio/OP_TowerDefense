using Godot;

/// <summary>
/// Главная база. Урон наносит только сервер, остальным состояние приходит по RPC.
/// </summary>
public partial class MainBaseScript : StaticBody3D
{
    [Signal] public delegate void BaseDestroyedEventHandler();

    [Export] public int MaxHealth { get; set; } = 100;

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

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SyncBaseState(int health, bool destroyed)
    {
        SyncHealth = health;
        SyncDestroyed = destroyed;
    }
}