using Godot;

public partial class TowersRelay : Node3D
{
    [Export] public PackedScene MagicArrowTowerScene;

    private int _nextId = 1;

    public void SpawnTower(Vector3 position)
    {
        if (!Multiplayer.IsServer()) return;

        int id = _nextId++;
        Rpc(nameof(SpawnTowerRpc), id, position);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SpawnTowerRpc(int id, Vector3 position)
    {
        if (HasNode("Tower_" + id))
            return;

        if (MagicArrowTowerScene == null)
        {
            GD.PushError("TowerRelay: не назначена сцена башни");
            return;
        }

        Node3D tower = MagicArrowTowerScene.Instantiate<Node3D>();
        tower.Name = "Tower_" + id;

        AddChild(tower);
        tower.GlobalPosition = position;
    }
}

