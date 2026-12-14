
using Godot;

public partial class TowersRelay : Godot.Node3D
{
    public enum TowerType
    {
        MagicArrow,
        Fireball
    }

    [Export] public PackedScene MagicArrowTowerScene;
    [Export] public PackedScene FireballTowerScene;

    private int _nextId = 1;

    public void SpawnTower(Vector3 position, TowerType towerType)
    {
        if (!Multiplayer.IsServer())
            return;

        int id = _nextId++;

        Rpc(nameof(SpawnTowerRpc), id, position, (int)towerType);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SpawnTowerRpc(int id, Vector3 position, int towerType)
    {
        if (HasNode("Tower_" + id))
            return;

        PackedScene towerScene = towerType switch
        {
            (int)TowerType.MagicArrow => MagicArrowTowerScene,
            (int)TowerType.Fireball => FireballTowerScene,
            _ => null
        };

        if (towerScene == null)
        {
            GD.PushError("TowersRelay: сцена башни не назначена или тип неизвестен!");
            return;
        }

        Godot.Node3D tower = towerScene.Instantiate<Godot.Node3D>();
        tower.Name = "Tower_" + id;

        AddChild(tower);
        tower.GlobalPosition = position;
    }
}
