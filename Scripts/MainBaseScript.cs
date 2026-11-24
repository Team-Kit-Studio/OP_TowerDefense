using Godot;

public partial class MainBaseScript : StaticBody3D
{
    [Signal] public delegate void BaseDestroyedEventHandler();

    [Export] public int MaxHealth { get; set; } = 100; //Изменить при необходимости балансировки

    private int _currentHealth;
    private bool _isDestroyed = false;

    public bool IsDestroyed => _isDestroyed;
    public int CurrentHealth => _currentHealth;
    public int MaxHealthValue => MaxHealth;

    public override void _Ready()
    {
        _currentHealth = MaxHealth;
        _isDestroyed = false;
    }

    public void TakeDamage(int  damage)
    {
        if (_isDestroyed) return;

        _currentHealth -= damage;
        GD.Print($"Base taken {damage} damage. Current HP: {_currentHealth}");

        if (_currentHealth <= 0 )
        {
            _currentHealth = 0;
            _isDestroyed= true;

            EmitSignal(SignalName.BaseDestroyed);
        }
    }
}
