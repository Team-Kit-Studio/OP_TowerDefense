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
    private int _nextArrowId = 1;
    private Node3D _arrows;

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

    /// <summary>Серверный запуск стрелы: направление фиксируется в момент выстрела.</summary>
    public void SpawnArrow(Vector3 from, Vector3 to, float speed, float scale,
                           long targetPeerId, int damage)
    {
        if (!Multiplayer.IsServer())
            return;

        int id = _nextArrowId++;
        Rpc("SpawnArrowRpc", id, from, to, speed, scale, targetPeerId, damage);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    public void SpawnArrowRpc(int id, Vector3 from, Vector3 to, float speed, float scale,
                              long targetPeerId, int damage)
    {
        if (ArrowScene == null)
            return;

        Arrow arrow = ArrowScene.Instantiate<Arrow>();
        arrow.Name = "Arrow_" + id;
        arrow.Scale = Vector3.One * scale;
        _arrows.AddChild(arrow);
        arrow.GlobalPosition = from;

        Vector3 dir = to - from;
        float distance = dir.Length();
        if (distance < 0.001f)
            dir = Vector3.Forward;
        else
            dir /= distance;

        arrow.Setup(id, dir, speed, 1.0f * scale, targetPeerId, damage);
    }

    /// <summary>Сервер говорит всем: стрела остановилась в этой точке.</summary>
    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    public void ArrowStickRpc(int id, Vector3 position)
    {
        Arrow arrow = _arrows.GetNodeOrNull<Arrow>("Arrow_" + id);
        if (arrow != null)
            arrow.Stick(position);
    }

    /// <summary>
    /// Урон от стрелы или клинка. attackerPos — точка, ОТ которой отталкивает игрока:
    /// для меча это позиция врага, для стрелы — точка позади вдоль полёта.
    /// </summary>
    public void ApplyArrowDamage(long targetPeerId, int damage, Vector3 attackerPos)
    {
        if (!Multiplayer.IsServer())
            return;

        if (targetPeerId < 0)
        {
            Node baseNode = GetTree().GetFirstNodeInGroup("base");
            if (baseNode is MainBaseScript baseScript)
                baseScript.TakeDamage(damage);

            return;
        }

        Rpc("PushPlayerDamage", targetPeerId, damage, attackerPos);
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

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true,
         TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    public void PushPlayerDamage(long peerId, int damage, Vector3 attackerPos)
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

        target.ReceiveNetworkDamage(damage, attackerPos);
    }

    /// <summary>
    /// Сервер рассылает новому клиенту всех живых врагов.
    /// Вызывается из Game.ReportReady после спавна игроков.
    /// </summary>
    public void SyncEnemiesTo(long peerId)
    {
        if (!Multiplayer.IsServer())
            return;

        foreach (Node child in GetChildren())
        {
            if (child is Enemy enemy)
            {
                RpcId(peerId, "SpawnEnemyRpc", enemy.EnemyId, enemy.EnemyType, enemy.GlobalPosition);
            }
        }
    }
}