using Godot;

/// <summary>
/// Приёмник и спавнер врагов и стрел. Живёт на узле Enemies, который есть у всех
/// с момента загрузки сцены. Спавнит и удаляет только сервер.
/// </summary>
public partial class EnemiesRelay : Godot.Node3D
{
    [ExportSubgroup("Сцена мечника")]
    [Export] public PackedScene SwordsmanScene;

    [ExportSubgroup("Сцена лучника")]
    [Export] public PackedScene ArcherScene;

    [ExportSubgroup("Сцена стрелы")]
    [Export] public PackedScene ArrowScene;

    private AttackDefinition PlayerSwordSlash;
    private int _nextId = 1;
    private Godot.Node3D _arrows;

    public int AliveCount
    {
        get
        {
            int count = 0;
            foreach (Node child in GetChildren())
            {
                if (child is Enemy)
                    count++;
            }
            return count;
        }
    }

    public override void _Ready()
    {
        _arrows = new Godot.Node3D();
        _arrows.Name = "Arrows";
        AddChild(_arrows);

        PlayerSwordSlash = GD.Load<AttackDefinition>(
            "res://Scripts/Combat/SwordSlash.tres");
    }

    public void SpawnEnemy(int type, Vector3 position)
    {
        if (!Multiplayer.IsServer())
            return;

        int id = _nextId++;
        Rpc("SpawnEnemyRpc", id, type, position);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SpawnEnemyRpc(int id, int type, Vector3 position)
    {
        if (HasNode("Enemy_" + id))
            return;

        PackedScene scene = type == 0 ? SwordsmanScene : ArcherScene;
        if (scene == null)
        {
            GD.PushError("EnemiesRelay: не назначена сцена врага типа " + type);
            return;
        }

        Enemy enemy = scene.Instantiate<Enemy>();
        enemy.Name = "Enemy_" + id;
        enemy.EnemyId = id;
        enemy.EnemyType = type;

        AddChild(enemy);
        enemy.GlobalPosition = position;
    }

    public void RemoveEnemy(int id)
    {
        if (!Multiplayer.IsServer())
            return;

        Rpc("RemoveEnemyRpc", id);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RemoveEnemyRpc(int id)
    {
        Node enemy = GetNodeOrNull("Enemy_" + id);
        if (enemy != null)
            enemy.QueueFree();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    public void SpawnArrowRpc(Vector3 from, Vector3 to, float speed)
    {
        if (ArrowScene == null)
            return;

        Arrow arrow = ArrowScene.Instantiate<Arrow>();
        _arrows.AddChild(arrow);
        arrow.GlobalPosition = from;
        arrow.Launch(to, speed);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false,
         TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    public void PushEnemyState(int id, Vector3 position, float yaw, float speed, int health,
                               bool dead, int hitId, int lastDamage, int lastCrit)
    {
        if (Multiplayer.GetRemoteSenderId() != 1)
            return;

        Enemy enemy = GetNodeOrNull<Enemy>("Enemy_" + id);
        if (enemy == null)
            return;

        enemy.ApplyNetworkState(position, yaw, speed, health, dead, hitId, lastDamage, lastCrit);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    public void PushEnemyAttack(int id)
    {
        Enemy enemy = GetNodeOrNull<Enemy>("Enemy_" + id);
        if (enemy != null)
            enemy.PlayNetworkAttack();
    }

    private Player GetPlayerByPeerId(long peerId)
    {
        foreach (Node node in GetTree().GetNodesInGroup("player"))
        {
            Player player = node as Player;

            if (player != null &&
                player.GetMultiplayerAuthority() == peerId)
                return player;
        }

        return null;
    }

    /// <summary>Игрок просит нанести урон врагу и передаёт свою позицию для отталкивания.</summary>
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    public void RequestDamage(int id, string attackId)
    {
        if (!Multiplayer.IsServer())
            return;

        long senderId = Multiplayer.GetRemoteSenderId();

        if (senderId == 0)
            senderId = Multiplayer.GetUniqueId();

        Player attacker = GetPlayerByPeerId(senderId);

        if (attacker == null || attacker.IsDead)
            return;

        if (PlayerSwordSlash == null ||
            attackId != PlayerSwordSlash.AttackId)
            return;

        Enemy enemy = GetNodeOrNull<Enemy>("Enemy_" + id);
        if (enemy == null || enemy.IsDead)
            return;

        if (attacker.GlobalPosition.DistanceSquaredTo(enemy.GlobalPosition) > 16.0f)
            return;

        DamageInfo damage = new DamageInfo(
            PlayerSwordSlash.DamageType,
            PlayerSwordSlash.BaseDamage,
            attacker.GlobalPosition
        );

        enemy.ApplyDamage(damage);
    }

    /// <summary>Урон по игроку от врага. Ищем через группу, а не по пути.</summary>
    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    public void PushPlayerDamage(long peerId, int damage)
    {
        Player target = null;
        foreach (Node node in GetTree().GetNodesInGroup("player"))
        {
            Player player = node as Player;
            if (player != null && player.GetMultiplayerAuthority() == peerId)
            {
                target = player;
                break;
            }
        }

        if (target == null)
            return;

        target.ReceiveNetworkDamage(damage);
    }
}