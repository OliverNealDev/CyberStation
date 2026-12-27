using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// Draws everything that looks the same in one go. In a browser each thing drawn costs far more than what it's made of, and a full station
/// is two hundred people of four parts each and a hundred machines of four more.
[DefaultExecutionOrder(1000)]
public class Together : MonoBehaviour
{
    public class Many
    {
        public Mesh mesh; public Material material; public Bounds around;
        public Matrix4x4[] at = new Matrix4x4[32]; public int count;
        public void Add(in Matrix4x4 m) { if (count == at.Length) System.Array.Resize(ref at, count * 2); at[count++] = m; }
    }

    /// One part of a person, and the many it's drawn with.
    public class Part { public Transform at; public MeshRenderer look; public Mesh mesh; public Material material; public Many with; }

    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly Bounds Everywhere = new Bounds(new Vector3(80, 0, 90), new Vector3(400, 60, 400));
    const float Patch = 16;
    static Together instance;
    readonly Dictionary<(Mesh, Material), Many> people = new Dictionary<(Mesh, Material), Many>();
    readonly Dictionary<(Mesh, Material, int, int), Many> things = new Dictionary<(Mesh, Material, int, int), Many>();
    readonly List<Many> peopleList = new List<Many>(), thingList = new List<Many>();
    readonly List<StillPart> parts = new List<StillPart>();
    int changed = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Begin()
    {
        if (!SystemInfo.supportsInstancing) return;
        var g = new GameObject("Together");
        DontDestroyOnLoad(g);
        instance = g.AddComponent<Together>();
        // Starting over makes the scene again, empty.
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (scene, how) => { instance.passing.Clear(); Changed(); };
    }

    /// Something was built or taken down.
    public static void Changed() { if (instance) instance.changed = Time.frameCount; }

    /// Someone is drawn with the rest from now on.
    public static void Join(Person p) => p.drawn = Take(p);

    public static Part[] Take(Component p)
    {
        if (!instance) return null;
        var all = p.GetComponentsInChildren<MeshRenderer>(true);
        var drawn = new Part[all.Length];
        for (int i = 0; i < all.Length; i++)
        {
            drawn[i] = new Part { at = all[i].transform, look = all[i], mesh = all[i].GetComponent<MeshFilter>().sharedMesh, material = all[i].sharedMaterial };
            all[i].forceRenderingOff = true;
        }
        return drawn;
    }

    /// Something that won't be here long, like a drop of water, or that comes and goes, like a train.
    public static void Pass(Component p) { if (instance) instance.passing.Add((p, Take(p))); }
    readonly List<(Component who, Part[] drawn)> passing = new List<(Component, Part[])>();

    void LateUpdate()
    {
        if (changed >= 0 && Time.frameCount > changed) { changed = -1; Things(); }
        People();
        foreach (var m in thingList) Draw(m);
    }

    /// Black and glowing parts look the same wherever the lamps are, so all of a kind go together. Others go with their neighbours, who share their lamps.
    static bool SameUnderAnyLamp(Material m) => m.IsKeywordEnabled("_EMISSION") || m.HasProperty(BaseColor) && m.GetColor(BaseColor).maxColorComponent < .03f;

    void Things()
    {
        things.Clear(); thingList.Clear();
        foreach (var b in FindObjectsByType<PlacedBuildable>(FindObjectsSortMode.None))
        {
            if (!b.IsRuntimePlaced) continue;
            b.GetComponentsInChildren(parts);
            foreach (var p in parts)
            {
                if (!p.TryGetComponent(out MeshRenderer r) || !r.enabled || !r.sharedMaterial) continue;
                r.forceRenderingOff = true;
                var mesh = p.GetComponent<MeshFilter>().sharedMesh; var at = p.transform.localToWorldMatrix;
                bool any = SameUnderAnyLamp(r.sharedMaterial);
                var key = (mesh, r.sharedMaterial, any ? 0 : 1 + Mathf.FloorToInt(at.m03 / Patch), any ? 0 : 1 + Mathf.FloorToInt(at.m23 / Patch));
                if (!things.TryGetValue(key, out var m))
                {
                    things[key] = m = new Many { mesh = mesh, material = r.sharedMaterial, around = any ? Everywhere : r.bounds };
                    thingList.Add(m);
                }
                else if (!any) m.around.Encapsulate(r.bounds);
                m.Add(at);
            }
        }
    }

    void People()
    {
        var cam = Camera.main;
        if (!cam || !PassengerManager.Instance) return;
        foreach (var m in peopleList) m.count = 0;

        // Only the ones that can be seen.
        Vector3 from = cam.transform.position, right = cam.transform.right, up = cam.transform.up;
        float high = cam.orthographicSize + 4, wide = cam.orthographicSize * cam.aspect + 3;
        foreach (var p in PassengerManager.Instance.activePassengers)
        {
            if (!p || p.drawn == null) continue;
            var d = p.transform.position - from;
            if (Mathf.Abs(Vector3.Dot(d, right)) > wide || Mathf.Abs(Vector3.Dot(d, up)) > high) continue;
            foreach (var part in p.drawn) (part.with ??= With(part)).Add(part.at.localToWorldMatrix);
        }

        if (JanitorCoordinator.Instance)
            foreach (var l in JanitorCoordinator.Instance.allLitter)
                if (l && l.drawn != null) foreach (var part in l.drawn) (part.with ??= With(part)).Add(part.at.localToWorldMatrix);

        for (int i = passing.Count - 1; i >= 0; i--)
        {
            if (!passing[i].who) { passing[i] = passing[passing.Count - 1]; passing.RemoveAt(passing.Count - 1); continue; }
            foreach (var part in passing[i].drawn)
            {
                if (!part.at || !part.look.enabled) continue;
                var d = part.at.position - from;       // a carriage is long, so it's seen from further off
                if (Mathf.Abs(Vector3.Dot(d, right)) > wide + 24 || Mathf.Abs(Vector3.Dot(d, up)) > high + 24) continue;
                (part.with ??= With(part)).Add(part.at.localToWorldMatrix);
            }
        }

        // Androids change their lights and switch their beams on and off as they work.
        if (StaffManager.Instance)
            foreach (var s in StaffManager.Instance.hiredStaff)
            {
                if (!s || s.drawn == null) continue;
                foreach (var part in s.drawn)
                {
                    if (!part.look.enabled || !part.look.gameObject.activeInHierarchy) continue;
                    var now = part.look.sharedMaterial;
                    if (now != part.material) { part.material = now; part.with = null; }
                    (part.with ??= With(part)).Add(part.at.localToWorldMatrix);
                }
            }
        foreach (var m in peopleList) Draw(m);
    }

    Many With(Part p)
    {
        if (people.TryGetValue((p.mesh, p.material), out var m)) return m;
        people[(p.mesh, p.material)] = m = new Many { mesh = p.mesh, material = p.material, around = Everywhere };
        peopleList.Add(m);
        return m;
    }

    static void Draw(Many m)
    {
        if (m.count == 0 || !m.material) return;
        var how = new RenderParams(m.material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, worldBounds = m.around };
        for (int from = 0; from < m.count; from += 500) Graphics.RenderMeshInstanced(how, m.mesh, 0, m.at, Mathf.Min(500, m.count - from), from);
    }
}
