using Godot;

public partial class TowerPlacementController : Godot.Node3D
{
	[Export] private float _maxHeightDifference { get; set; } = 0.3f;
	[Export] private float _groundOffset = 0.05f;

	[ExportGroup("Материалы предпросмотра")]
	[Export] private StandardMaterial3D _previewValidMaterial;
	[Export] private StandardMaterial3D _previewInvalidMaterial;

	private PackedScene _currentTowerScene;
	private Godot.Node3D _preview;
	private RayCast3D _placementRay;
	private float _towerRadius;
	private CylinderShape3D _towerCollisionShape;
	private Transform3D _towerCollisionLocalTransform;
	private const float MaxSlopeAngle = 10.0f;
	private const uint BuildSurfaceMask = 1u << 4;
	private bool? _lastCanBuild;
	private Player _player;
	private TowersRelay _towerRelay;

	public override void _Ready()
	{
		_placementRay = GetNode<RayCast3D>("../Head/SpringArm3D/Camera3D/PlacementRay");
		_placementRay.CollisionMask = BuildSurfaceMask;

		_player = GetParent<Player>();
		_towerRelay = GetTree().Root.GetNode<TowersRelay>("Main/TowersRelay");

		GD.Print("TowerPlacementController: PlacementRay найден!");
	}

	public override void _PhysicsProcess(double delta)
	{
		if (_preview == null || !IsInstanceValid(_preview)) return;

		_placementRay.ForceRaycastUpdate();

		if (!_placementRay.IsColliding())
		{
			_preview.Visible = false;
			return;
		}

		Vector3 hitPoint = _placementRay.GetCollisionPoint();

		bool canBuild = CheckGroundAround(
			hitPoint,
			_towerRadius,
			out float maxSlope,
			out float placementHeight,
			out float heightDifference
		);

		float targetY = canBuild
			? placementHeight
			: hitPoint.Y;

		Vector3 targetPosition = new Vector3(
			hitPoint.X,
			targetY - _groundOffset,
			hitPoint.Z
		);

		bool isBlocked = IsPlacementBlocked(targetPosition);

		canBuild = canBuild && !isBlocked;
		
		_preview.GlobalPosition = targetPosition;

		if (_lastCanBuild != canBuild)
		{
			_lastCanBuild = canBuild;
			SetPreviewMaterial(canBuild);
		}

		if (!_preview.Visible)
			_preview.ResetPhysicsInterpolation();
		
		_preview.Visible = true;
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (_preview == null || !IsInstanceValid(_preview)) return;

		if (@event is not InputEventMouseButton mouseButton ||
			!mouseButton.Pressed)
			return;

		if (mouseButton.ButtonIndex == MouseButton.Left)
		{
			if (!_preview.Visible || _lastCanBuild != true)
				return;

			TowersRelay.TowerType towerType =
				_currentTowerScene.ResourcePath.Contains("fireball_tower")
				? TowersRelay.TowerType.Fireball
				: TowersRelay.TowerType.MagicArrow;

			_towerRelay.SpawnTower(_preview.GlobalPosition, towerType);

			CancelPlacement();
			GetViewport().SetInputAsHandled();
		}
		else if (mouseButton.ButtonIndex == MouseButton.Right)
		{
			CancelPlacement();
			GetViewport().SetInputAsHandled();
		}
	}

	public void StartPlacement(PackedScene towerScene)
	{
		if (_player != null)
			_player.IsPlacingTower = true;

		if (_preview != null && IsInstanceValid(_preview))
		{
			_preview.QueueFree();
			_preview = null;
		}

		_currentTowerScene = towerScene;

		_towerRadius = GetTowerRadius(towerScene);

		_preview = towerScene.Instantiate<Godot.Node3D>();
		GetTree().Root.AddChild( _preview );

		_lastCanBuild = null;

		_preview.ProcessMode = Node.ProcessModeEnum.Disabled;
		_preview.PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Inherit;

		DisableTowerPhysics(_preview);
		SetPreviewMaterial(true);
		_preview.Visible = false;
	}

	public void CancelPlacement()
	{
		if (_player != null)
			_player.IsPlacingTower = false;

		if (_preview != null && IsInstanceValid(_preview))
		{
			_preview.QueueFree();
			_preview = null;
		}
	}

	private float GetTowerRadius(PackedScene towerScene)
	{
		if (towerScene == null)
		{
			GD.PrintErr("Сцена башни не назначена!");
			return -1f;
		}

		Node tower = towerScene.Instantiate();

		CollisionShape3D collisioShape = tower.GetNode<CollisionShape3D>("CollisionShape3D");

		if (collisioShape.Shape is not CylinderShape3D cylinder)
		{
			GD.PrintErr("Коллайдер башни не яввляется CylinderShape3D!");
			tower.Free();
			return -1f;
		}

		_towerCollisionShape = cylinder;
		_towerCollisionLocalTransform = collisioShape.Transform;

		float radius = cylinder.Radius;

		tower.Free();

		return radius;
	}

	private bool IsPlacementBlocked(Vector3 position)
	{
		if (_towerCollisionShape == null)
			return true;

		PhysicsShapeQueryParameters3D query = new PhysicsShapeQueryParameters3D();

		query.Shape = _towerCollisionShape; ;
		query.Transform = new Transform3D(
			_towerCollisionLocalTransform.Basis,
			position + _towerCollisionLocalTransform.Origin
		);

		query.CollideWithBodies = true;
		query.CollideWithAreas = false;
		query.CollisionMask = 1u << 1;

		var results = GetWorld3D().DirectSpaceState.IntersectShape(query, 1);

		return results.Count > 0;
	}

	private bool CheckGroundAround(
		Vector3 center,
		float radius,
		out float maxSlope,
		out float placementHeight,
		out float heightDifference)
	{
		maxSlope = 0f;

		float minHeight = float.MaxValue;
		float maxHeight = float.MinValue;

		placementHeight = 0f;
		heightDifference = 0f;

		float diagonal = radius * 0.70710678f;

		Vector2[] offsets =
		{
			new Vector2(0, 0),

			new Vector2(radius, 0),
			new Vector2(-radius, 0),
			new Vector2(0, radius),
			new Vector2(0, -radius),

			new Vector2(diagonal, diagonal),
			new Vector2(-diagonal, diagonal),
			new Vector2(diagonal, -diagonal),
			new Vector2(-diagonal, -diagonal),
		};

		var spaceState = GetWorld3D().DirectSpaceState;

		foreach (Vector2 offset in offsets)
		{
			Vector3 samplePoint = center + new Vector3(
				offset.X,
				0,
				offset.Y
			);

			Vector3 from = samplePoint + Vector3.Up * 20.0f;
			Vector3 to = samplePoint - Vector3.Up * 20.0f;

			var query = PhysicsRayQueryParameters3D.Create(
				from,
				to,
				BuildSurfaceMask
			);

			query.CollideWithBodies = true;
			query.CollideWithAreas = false;

			var result = spaceState.IntersectRay( query );

			if (result.Count == 0) return false;

			Vector3 normal = result["normal"].AsVector3();
			float slope = Mathf.RadToDeg(normal.AngleTo(Vector3.Up));

			Vector3 groundPoint = result["position"].AsVector3();

			minHeight = Mathf.Min(minHeight, groundPoint.Y);
			maxHeight = Mathf.Max(maxHeight, groundPoint.Y);

			maxSlope = Mathf.Max(maxSlope, slope);

			if (slope > MaxSlopeAngle) return false;
		}

		placementHeight = minHeight;
		heightDifference = maxHeight - minHeight;

		if (heightDifference > _maxHeightDifference) return false;
		
		return true;
	}

	private void DisableTowerPhysics(Node node)
	{
		if (node is CollisionObject3D collisionObject)
		{
			collisionObject.CollisionLayer = 0;
			collisionObject.CollisionMask = 0;
		}

		foreach (Node child in node.GetChildren())
		{
			if (child is CollisionShape3D collisionShape)
				collisionShape.Disabled = true;

			if (child is Godot.Area3D area)
			{
				area.Monitoring = false;
				area.Monitorable = false;
			}

			DisableTowerPhysics(child);
		}
	}

	private void SetPreviewMaterial(bool canBuild)
	{
		Material material = canBuild
			? _previewValidMaterial
			: _previewInvalidMaterial;

		SetMaterialRecursive(_preview, material);
	}

	private void SetMaterialRecursive(Node node, Material material)
	{
		if (node is MeshInstance3D meshInstance)
			meshInstance.MaterialOverride = material;

		foreach(Node child in node.GetChildren())
			SetMaterialRecursive(child, material);
	}
}
