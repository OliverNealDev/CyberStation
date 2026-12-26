using System.Collections.Generic;
using UnityEngine;

/// On the web each thing drawn is lit by four lamps at most, and a platform was one thing 160 units long: past the fourth lamp the rest
/// lit nothing. Drawn in pieces, every lamp has its pool of light again. What people walk on is left whole.
public static class Floor
{
    const float Piece = 16f;
    const string Name = "Floor piece";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Begin() => ExpansionManager.OnExpansionBuilt += Cut;

    public static void Cut()
    {
        foreach (var g in GameObject.FindGameObjectsWithTag("BuildableFlooring"))
        {
            if (g.name == Name || !g.TryGetComponent(out MeshFilter f) || !g.TryGetComponent(out MeshRenderer r) || !r.enabled || !f.sharedMesh) continue;
            var b = f.sharedMesh.bounds;
            if (b.size.y > .05f || Mathf.Max(b.size.x, b.size.z) < Piece * 1.5f || !Uv(f.sharedMesh, out var o, out var ux, out var uz)) continue;
            int nx = Mathf.Max(1, Mathf.RoundToInt(b.size.x / Piece)), nz = Mathf.Max(1, Mathf.RoundToInt(b.size.z / Piece));
            float w = b.size.x / nx, d = b.size.z / nz;
            for (int i = 0; i < nx * nz; i++)
            {
                var from = new Vector3(b.min.x + i % nx * w, b.max.y, b.min.z + i / nx * d);
                var v = new[] { from, from + new Vector3(0, 0, d), from + new Vector3(w, 0, d), from + new Vector3(w, 0, 0) };
                var uv = new Vector2[4];
                for (int n = 0; n < 4; n++) uv[n] = o + ux * v[n].x + uz * v[n].z;
                var m = new Mesh { name = Name, vertices = v, uv = uv, triangles = new[] { 0, 1, 2, 0, 2, 3 } };
                m.RecalculateNormals(); m.RecalculateBounds();
                var p = new GameObject(Name, typeof(MeshFilter), typeof(MeshRenderer)) { layer = g.layer, tag = g.tag };
                p.transform.SetParent(g.transform, false);
                p.GetComponent<MeshFilter>().sharedMesh = m;
                var pr = p.GetComponent<MeshRenderer>(); pr.sharedMaterial = r.sharedMaterial;
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            r.enabled = false;
        }
        if (BuildController.Instance) BuildController.Instance.RefreshFloor();
    }

    /// How the picture on the floor is laid across it, read from one of its triangles.
    static bool Uv(Mesh m, out Vector2 at0, out Vector2 perX, out Vector2 perZ)
    {
        at0 = perX = perZ = Vector2.zero;
        var v = new List<Vector3>(); var u = new List<Vector2>(); m.GetVertices(v); m.GetUVs(0, u);
        if (u.Count != v.Count) return true;
        var t = m.triangles;
        for (int i = 0; i < t.Length; i += 3)
        {
            Vector3 a = v[t[i]], b = v[t[i + 1]] - a, c = v[t[i + 2]] - a;
            float det = b.x * c.z - c.x * b.z;
            if (Mathf.Abs(det) < .01f) continue;
            Vector2 ua = u[t[i]], ub = u[t[i + 1]] - ua, uc = u[t[i + 2]] - ua;
            perX = (ub * c.z - uc * b.z) / det; perZ = (uc * b.x - ub * c.x) / det;
            at0 = ua - perX * a.x - perZ * a.z;
            return true;
        }
        return false;
    }
}
