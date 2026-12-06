using Godot;

public struct DamageInfo
{
    public DamageType Type { get; set; }
    public int Amount { get; set; }
    public Vector3 AttackerPosition { get; set; }

    public DamageInfo(
        DamageType type,
        int amount,
        Vector3 attackerPosition)
    {
        Type = type;
        Amount = amount;
        AttackerPosition = attackerPosition;
    }
}