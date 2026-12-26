using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// Run by WebBuild before it builds. Each step leaves the project alone once it has been done.
/// ProBuilder made every wall, train and machine again from its faces each time one was built or drove in.
/// Here they become ordinary shared meshes, with the parts of a machine that share a material made into one.
public static class WebBefore
{
    const string MeshFile = "Assets/Materials/Meshes.asset", MainScene = "Assets/Scenes/MainStation.unity", FontFile = "Assets/Fonts/Roboto-Bold SDF.asset";
    static readonly Dictionary<string, Mesh> made = new Dictionary<string, Mesh>();
    static Mesh store;

    public static void Run()
    {
        // For finding mistakes: every error is reported with where it happened. Slower and bigger, so never for the site.
        if (Environment.GetCommandLineArgs().Contains("-check"))
        {
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.FullWithStacktrace;
            PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Embedded;
        }
        Font(); Pictures(); Touch(); Outward(); Bodies();
        foreach (var m in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Materials" }).Select(id => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(id))))
            if (m && !m.enableInstancing) { m.enableInstancing = true; EditorUtility.SetDirty(m); }
        var paths = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" }).Select(AssetDatabase.GUIDToAssetPath).ToArray();
        if (paths.Append(MainScene).Any(p => File.ReadAllText(p).Contains("8233d90336aea43098adf6dbabd606a2")))
        {
            if (File.Exists(MeshFile))
                foreach (var m in AssetDatabase.LoadAllAssetsAtPath(MeshFile).OfType<Mesh>()) { store ??= AssetDatabase.LoadMainAssetAtPath(MeshFile) as Mesh; made[Key(m)] = m; }
            foreach (var path in paths)
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                still.Clear();
                int n = Bake(root.GetComponentsInChildren<Transform>(true));
                int j = root.GetComponent<MaterializeAnimator>() ? 0 : Join(root);
                int marked = path.Contains("/Buildables/") && !path.Contains("Ad1") ? Still(root) : 0;
                if (n + j + marked > 0) { PrefabUtility.SaveAsPrefabAsset(root, path); Debug.Log($"BAKE {path}: {n} meshes, {j} joined"); }
                PrefabUtility.UnloadPrefabContents(root);
            }
            var scene = EditorSceneManager.OpenScene(MainScene);
            foreach (var g in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).Where(t => t && t.name.StartsWith("RetailTycoon2UIReference")).Select(t => t.gameObject).ToArray()) Object.DestroyImmediate(g);
            foreach (var g in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true))) GameObjectUtility.RemoveMonoBehavioursWithMissingScript(g.gameObject);
            int s = Bake(scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)));
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"BAKE scene: {s} meshes, {made.Count} different ones in all");
        }
    }

    /// Icons are shown a finger wide at most, and the ones on machines not much more.
    static void Pictures()
    {
        foreach (var path in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Textures" }).Select(AssetDatabase.GUIDToAssetPath))
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter im) continue;
            im.GetSourceTextureWidthAndHeight(out int w, out int h);
            int most = path.Contains("/Star") || path.Contains("DropShadow") || path.Contains("ExpressionIcons") ? 128 : 256;
            if (Mathf.Max(w, h) <= most || im.maxTextureSize == most) continue;
            im.maxTextureSize = most; im.textureCompression = TextureImporterCompression.Compressed;
            im.SaveAndReimport();
        }
    }

    /// The newer input package and the interface system it brings along were a third of the scripts in the download. The older input does all this needs.
    static void Touch()
    {
        if (File.ReadAllText(MainScene).Contains("4f231c4fb786f3946a6b90b886c48677")) return;
        var scene = EditorSceneManager.OpenScene(MainScene);
        foreach (var e in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<UnityEngine.EventSystems.EventSystem>(true)))
        {
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(e.gameObject);
            if (!e.GetComponent<UnityEngine.EventSystems.BaseInputModule>()) e.gameObject.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
        }
        EditorSceneManager.SaveScene(scene);
        Debug.Log("BAKE input: the older module is in the scene");
    }

    /// The font drew its letters while the game ran, from the whole font file. They're all drawn here instead.
    static void Font()
    {
        var f = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontFile);
        if (f == null || f.atlasPopulationMode == AtlasPopulationMode.Static) return;
        string all = new string(Enumerable.Range(32, 95).Select(i => (char)i).ToArray()) + "\u00A0‘’“”–—…×•·£€°";
        f.TryAddCharacters(all, out string missing);
        Debug.Log($"BAKE font: {f.characterTable.Count} letters, couldn't add '{missing}', atlas {f.atlasTexture.width}x{f.atlasTexture.height}");
        if (f.characterTable.Count < 90) return;
        f.atlasPopulationMode = AtlasPopulationMode.Static;
        EditorUtility.SetDirty(f); EditorUtility.SetDirty(f.atlasTexture);
        AssetDatabase.SaveAssets();
    }

    static int Bake(IEnumerable<Transform> all)
    {
        int n = 0;
        foreach (var t in all.ToArray())
        {
            if (!t || PrefabUtility.IsPartOfPrefabInstance(t)) continue;
            var pb = t.GetComponents<MonoBehaviour>().FirstOrDefault(c => c && c.GetType().Name == "ProBuilderMesh");
            if (!pb) continue;
            var type = pb.GetType();
            foreach (var name in new[] { "ToMesh", "Refresh" })
            {
                var m = type.GetMethods().First(x => x.Name == name && x.GetParameters().Length == 1);
                m.Invoke(pb, new[] { m.GetParameters()[0].DefaultValue });
            }
            var mf = t.GetComponent<MeshFilter>();
            var mesh = mf ? mf.sharedMesh : null;
            if (!mesh || mesh.vertexCount == 0) { Debug.LogWarning("BAKE nothing in " + t.name); continue; }
            mesh = Keep(mesh, t.name);
            var shape = t.GetComponents<MonoBehaviour>().FirstOrDefault(c => c && c.GetType().Name == "ProBuilderShape");
            if (shape) Object.DestroyImmediate(shape);
            Object.DestroyImmediate(pb);
            mf = t.GetComponent<MeshFilter>(); if (!mf) mf = t.gameObject.AddComponent<MeshFilter>();
            mf.hideFlags = HideFlags.None; mf.sharedMesh = mesh;
            var mc = t.GetComponent<MeshCollider>(); if (mc) { mc.hideFlags = HideFlags.None; mc.sharedMesh = mesh; }
            EditorUtility.SetDirty(t.gameObject);
            n++;
        }
        return n;
    }

    static string Key(Mesh m)
    {
        var h = new Hash128();
        foreach (var v in m.vertices) h.Append(new Vector3(Mathf.Round(v.x * 1000), Mathf.Round(v.y * 1000), Mathf.Round(v.z * 1000)).ToString("F0"));
        foreach (var v in m.normals) h.Append(v.ToString("F2"));
        foreach (var v in m.uv) h.Append(v.ToString("F2"));
        for (int s = 0; s < m.subMeshCount; s++) h.Append(string.Join(",", m.GetTriangles(s)));
        return h.ToString();
    }

    static Mesh Keep(Mesh from, string name)
    {
        string key = Key(from);
        if (made.TryGetValue(key, out var old) && old) return old;
        var m = Object.Instantiate(from);
        m.name = name; m.hideFlags = HideFlags.None;
        m.colors32 = null; m.tangents = null; m.uv2 = null; m.uv3 = null; m.uv4 = null;
        m.RecalculateBounds();
        MeshUtility.Optimize(m);
        if (store == null) { AssetDatabase.CreateAsset(m, MeshFile); store = m; }
        else AssetDatabase.AddObjectToAsset(m, MeshFile);
        return made[key] = m;
    }

    /// Parts that never move apart and share a material are drawn together. Anything a script holds on to is left as it is,
    /// except the coloured parts of a train, which are always coloured as one.
    static int Join(GameObject root)
    {
        var held = new HashSet<Object>();
        foreach (var c in root.GetComponentsInChildren<Component>(true))
        {
            if (!(c is MonoBehaviour)) continue;
            var it = new SerializedObject(c).GetIterator();
            while (it.Next(true))
                if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue is Object o && !(o is MonoScript) && !it.propertyPath.StartsWith("accentRenderers") && !it.propertyPath.StartsWith("changeableMeshRenderers") && !(o is Collider)) held.Add(o);
        }
        var coloured = new HashSet<MeshRenderer>();
        foreach (var c in root.GetComponentsInChildren<MonoBehaviour>(true).Where(c => c is TrainController || c is GenericTrainCarriageData))
        {
            var list = new SerializedObject(c).FindProperty("changeableMeshRenderers");
            for (int i = 0; list != null && i < list.arraySize; i++) if (list.GetArrayElementAtIndex(i).objectReferenceValue is MeshRenderer r) coloured.Add(r);
        }
        bool Holds(Transform t) => t == root.transform || !t.gameObject.activeSelf || held.Contains(t) || held.Contains(t.gameObject);
        var groups = new Dictionary<(Transform, Material, int, bool), List<MeshRenderer>>();
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var t = r.transform; var f = r.GetComponent<MeshFilter>();
            if (!r.enabled || !f || !f.sharedMesh || f.sharedMesh.subMeshCount != 1 || r.sharedMaterials.Length != 1 || !r.sharedMaterial) continue;
            if (t.gameObject.tag != "Untagged") continue;      // floors change their picture while building, and are found by tag
            if (held.Contains(r) || held.Contains(f) || Holds(t) || t.childCount > 0 || PrefabUtility.IsPartOfPrefabInstance(t)) continue;
            var up = t.parent;
            while (!Holds(up) && up.GetComponents<Component>().Length == 1) up = up.parent;
            var key = (up, r.sharedMaterial, t.gameObject.layer, coloured.Contains(r));
            if (!groups.TryGetValue(key, out var g)) groups[key] = g = new List<MeshRenderer>();
            g.Add(r);
        }
        int joined = 0; still.Clear();
        foreach (var ((up, mat, layer, col), list) in groups)
        {
            if (up == root.transform) still.AddRange(list.Select(r => r.gameObject));
            if (list.Count < 2) continue;
            var bits = list.Select(r => new CombineInstance { mesh = Facing(r.GetComponent<MeshFilter>().sharedMesh, up.worldToLocalMatrix * r.localToWorldMatrix), transform = up.worldToLocalMatrix * r.localToWorldMatrix }).ToArray();
            var m = new Mesh(); m.CombineMeshes(bits, true, true);
            var g = new GameObject("Joined " + mat.name) { layer = layer };
            g.transform.SetParent(up, false);
            g.AddComponent<MeshFilter>().sharedMesh = Keep(m, root.name + " " + mat.name);
            var made = g.AddComponent<MeshRenderer>(); made.sharedMaterial = mat;
            made.shadowCastingMode = list[0].shadowCastingMode; made.receiveShadows = list[0].receiveShadows;
            foreach (var r in list) { var f = r.GetComponent<MeshFilter>(); Object.DestroyImmediate(r); Object.DestroyImmediate(f); }
            if (col)
                foreach (var c in root.GetComponentsInChildren<MonoBehaviour>(true).Where(c => c is TrainController || c is GenericTrainCarriageData))
                {
                    var so = new SerializedObject(c); var p = so.FindProperty("changeableMeshRenderers");
                    bool any = false;
                    for (int i = p.arraySize - 1; i >= 0; i--) if (!p.GetArrayElementAtIndex(i).objectReferenceValue) { p.GetArrayElementAtIndex(i).objectReferenceValue = null; p.DeleteArrayElementAtIndex(i); any = true; }
                    if (any && made.transform.IsChildOf(c.transform)) { p.arraySize++; p.GetArrayElementAtIndex(p.arraySize - 1).objectReferenceValue = made; }
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            joined += list.Count - 1;
            if (up == root.transform) still.Add(g);
        }
        return joined;
    }

    /// Glowing faces lie flush with the black ones behind them, and which won changed from one angle to the next. They're moved out by a hair.
    static void Outward()
    {
        foreach (var path in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" }).Select(AssetDatabase.GUIDToAssetPath))
            foreach (var r in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<MeshRenderer>(true))
            {
                var m = r.name.StartsWith("Joined ") && r.sharedMaterial && r.sharedMaterial.IsKeywordEnabled("_EMISSION") ? r.GetComponent<MeshFilter>().sharedMesh : null;
                if (!m || m.name.EndsWith(" outward") || path.Contains("Materializer")) continue;      // the pad's face is meant to hide most of its edge
                bool again = m.name.EndsWith(" out");       // done once with normals that joining had stretched, which moved some of them much too far
                var v = m.vertices; var n = m.normals;
                for (int i = 0; i < v.Length; i++) { if (again) v[i] -= n[i] * .006f; n[i] = n[i].normalized; v[i] += n[i] * .006f; }
                m.vertices = v; m.normals = n; m.RecalculateBounds(); m.name = (again ? m.name.Substring(0, m.name.Length - 4) : m.name) + " outward"; EditorUtility.SetDirty(m);
            }
        AssetDatabase.SaveAssets();
    }

    /// Nobody here is pushed or bumped into: they find their way by the map. Two hundred bodies were being moved through the physics world for nothing.
    static void Bodies()
    {
        foreach (var name in new[] { "Passenger", "Janitor", "SecurityGuard" })
        {
            string path = "Assets/Prefabs/" + name + ".prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            var all = root.GetComponentsInChildren<Component>(true).Where(c => c is Collider || c is Rigidbody).ToArray();
            foreach (var c in all) Object.DestroyImmediate(c);
            if (all.Length > 0) { PrefabUtility.SaveAsPrefabAsset(root, path); Debug.Log($"BAKE {name}: {all.Length} bodies out"); }
            PrefabUtility.UnloadPrefabContents(root);
        }
        foreach (var path in AssetDatabase.FindAssets("Ad1 t:Prefab", new[] { "Assets/Prefabs/Buildables" }).Select(AssetDatabase.GUIDToAssetPath))
        {
            var root = PrefabUtility.LoadPrefabContents(path);      // adverts float up and down
            var marks = root.GetComponentsInChildren<StillPart>(true);
            foreach (var m in marks) Object.DestroyImmediate(m);
            if (marks.Length > 0) PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static readonly List<GameObject> still = new List<GameObject>();

    /// Marks the parts of a building that never move or change, so that every one of a kind can be drawn at once.
    static int Still(GameObject root)
    {
        int n = 0;
        foreach (var g in still) if (g && g.GetComponent<MeshRenderer>() && !g.GetComponent<StillPart>()) { g.AddComponent<StillPart>(); n++; }
        return n;
    }

    /// A part turned inside out by a negative size has to have its faces turned back when it's joined.
    static Mesh Facing(Mesh m, Matrix4x4 by)
    {
        if (by.determinant >= 0) return m;
        var c = Object.Instantiate(m);
        var t = c.triangles; Array.Reverse(t); c.triangles = t;
        return c;
    }
}
