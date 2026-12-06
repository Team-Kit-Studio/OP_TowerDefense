using Godot;
using System;

[GlobalClass]
public partial class AttackDefinition : Resource
{
    [ExportGroup("Идентификатор")]
    [Export] public string AttackId { get; set; } = "";

    [ExportGroup("Урон")]
    [Export] public DamageType DamageType { get; set; } = DamageType.Physical;
    [Export(PropertyHint.Range, "1, 500, 1")] public int BaseDamage { get; set; } = 10;
}
