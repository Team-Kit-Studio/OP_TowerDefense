using Godot;

/// <summary>
/// Обёртка над NavigationRegion3D уровня: перепекание навигации в рантайме,
/// чтобы враги обходили поставленные башни.
/// </summary>
public partial class LevelNavigation : NavigationRegion3D
{
    public override void _Ready()
    {
        AddToGroup("level_nav");
    }

    /// <summary>Перепекает навигацию всех регионов уровня. Вызывать после постройки.</summary>
    public static void RebakeAll(SceneTree tree)
    {
        if (tree == null)
            return;

        foreach (Node node in tree.GetNodesInGroup("level_nav"))
        {
            if (node is LevelNavigation region && region.NavigationMesh != null)
            {
                NavigationMeshSourceGeometryData3D data = new NavigationMeshSourceGeometryData3D();
                NavigationServer3D.ParseSourceGeometryData(region.NavigationMesh, data, region);
                NavigationServer3D.BakeFromSourceGeometryData(region.NavigationMesh, data);
            }
        }
    }
}