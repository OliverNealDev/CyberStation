using UnityEngine;

[CreateAssetMenu(fileName = "Expansion", menuName = "Scriptable Objects/Expansion")]
public class Expansion : ScriptableObject
{
    public string name = "New Expansion";
    public int requiredTier = 1;
    [Min(0)] public int platformNumber = 0;
    [TextArea]
    public string description = "Description of the expansion.";
    public Sprite icon;
    
    public GameObject expansionPrefab;

    [Header("Economy")]
    public int upfrontCost = 100;

    /// What it looks like in the menus.
    public Sprite picture;

    public Sprite GetIcon() => picture != null ? picture : icon;
}
