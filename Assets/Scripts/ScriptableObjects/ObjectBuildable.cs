using UnityEngine;

[CreateAssetMenu(fileName = "ObjectBuildable", menuName = "Scriptable Objects/ObjectBuildable")]
public class ObjectBuildable : ScriptableObject
{
    public string objectName = "New Buildable Object";
    public int requiredTier = 1;
    [TextArea]
    public string description = "Description of the buildable object.";
    public Sprite icon;
    public GameObject prefab;
    public int cost;
    
    // Changed to Vector2Int so it plays perfectly with our GridManager!
    public Vector2Int size = Vector2Int.one; 
    [Min(0f)] public float decorationStrength = 0f;

    /// What it looks like in the menus.
    public Sprite picture;

    public Sprite GetIcon() => picture != null ? picture : icon;
}

public interface IPreviewInitializable
{
    void InitializePreviewVisuals();
}

public interface IRenderPreviewInitializable
{
    void InitializeRenderPreviewVisuals();
}
