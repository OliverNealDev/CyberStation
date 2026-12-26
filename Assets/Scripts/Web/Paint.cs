using System.Collections.Generic;
using UnityEngine;

/// One material for each colour something is painted, however many wear it. Every passenger, train and drop of water used to make its own,
/// and none of them were ever thrown away.
public static class Paint
{
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), OldColor = Shader.PropertyToID("_Color"), Glow = Shader.PropertyToID("_EmissionColor");
    private static readonly Dictionary<(Material, Color, bool), Material> Made = new Dictionary<(Material, Color, bool), Material>();
    private static readonly Dictionary<Material, Material> Unpainted = new Dictionary<Material, Material>();

    public static void All(Renderer renderer, Color color, bool glow = false)
    {
        if (renderer == null) return;
        Material[] materials = renderer.sharedMaterials;
        for (int i = 0; i < materials.Length; i++) materials[i] = Of(materials[i], color, glow);
        renderer.sharedMaterials = materials;
    }

    private static Material Of(Material from, Color color, bool glow)
    {
        if (from == null) return null;
        if (Unpainted.TryGetValue(from, out Material plain)) from = plain;
        if (Made.TryGetValue((from, color, glow), out Material made) && made != null) return made;
        made = new Material(from);
        if (made.HasProperty(BaseColor)) made.SetColor(BaseColor, color);
        if (made.HasProperty(OldColor)) made.SetColor(OldColor, color);
        if (glow && made.HasProperty(Glow)) made.SetColor(Glow, color);
        Made[(from, color, glow)] = made;
        Unpainted[made] = from;
        return made;
    }
}
