using UnityEngine;

[CreateAssetMenu(fileName = "StaffMember", menuName = "Scriptable Objects/StaffMember")]
public class StaffMember : ScriptableObject
{
    public string staffName = "New StaffMember";
    public int requiredTier = 1;
    [TextArea]
    public string description = "Description of the staff.";
    public Sprite icon;
    
    public GameObject staffPrefab;

    public int hiringCost;
    public int salaryPerMinute;

    /// What it looks like in the menus.
    public Sprite picture;

    public Sprite GetIcon() => picture != null ? picture : icon;
}
