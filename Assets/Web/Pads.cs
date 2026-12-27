using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// Thumb controls, drawn in the game so they move with its frames. Sizes are in CSS pixels: the same under a thumb on any screen.
public static class Pads
{
    static Canvas canvas;
    /// The game's own typeface, for the labels. Set it before adding any controls.
    public static TMPro.TMP_FontAsset Font;

    /// The layer the controls sit on. Made when first asked for; hidden while a keyboard or mouse is in use.
    public static RectTransform Layer
    {
        get
        {
            if (canvas) return (RectTransform)canvas.transform;
            var g = new GameObject("Pads", typeof(Canvas), typeof(GraphicRaycaster));
            canvas = g.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            canvas.gameObject.AddComponent<PadsLayer>();
            return (RectTransform)g.transform;
        }
    }

    /// A stick that appears where the thumb lands, anywhere in this part of the screen (0 to 1 each way).
    /// label: what it does, shown inside the ring until the first move.
    public static Stick AddStick(Rect part, Vector2 rest, string label = "") => Make<Stick>("Stick", s => { s.part = part; s.rest = rest; s.label = label; });

    /// Small white words in the game's own typeface.
    public static TMPro.TextMeshProUGUI Words(Transform on, string text)
    {
        var g = new GameObject("Label", typeof(RectTransform));
        g.transform.SetParent(on, false);
        var t = g.AddComponent<TMPro.TextMeshProUGUI>();
        if (Font) t.font = Font;
        t.text = text; t.alignment = TMPro.TextAlignmentOptions.Center; t.raycastTarget = false; t.color = Color.white;
        t.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
        return t;
    }

    /// A round button. at: distance in CSS pixels from the right and bottom edges (from the left if negative).
    public static Pad AddPad(string label, Vector2 at, float size = 72) => Make<Pad>(label, p => { p.at = at; p.size = size; p.label = label; });

    static T Make<T>(string name, Action<T> set) where T : Component
    {
        var g = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
        g.transform.SetParent(Layer, false);
        var t = g.AddComponent<T>();
        set(t);
        return t;
    }

    /// A ring or a disc with soft edges, added to a mesh.
    public static void Ring(VertexHelper vh, Vector2 c, float inner, float outer, Color32 col, float soft, float part = 1)
    {
        const int n = 48;
        Color32 clear = new Color32(col.r, col.g, col.b, 0);
        float[] r = { Mathf.Max(0, inner - soft), inner, outer, outer + soft };
        Color32[] k = { inner <= 0 ? col : clear, col, col, clear };
        int at = vh.currentVertCount;
        for (int i = 0; i <= n; i++)
        {
            float a = Mathf.PI / 2 - i * Mathf.PI * 2 * part / n;
            var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            for (int j = 0; j < 4; j++) vh.AddVert(c + d * r[j], k[j], Vector4.zero);
            if (i == n) break;
            for (int j = 0; j < 3; j++)
            {
                int p = at + i * 4 + j;
                vh.AddTriangle(p, p + 1, p + 5);
                vh.AddTriangle(p, p + 5, p + 4);
            }
        }
    }
}

/// Shows the controls to fingers only, and makes sure something is listening for them.
public class PadsLayer : MonoBehaviour
{
    void Start()
    {
        var there = FindAnyObjectByType<EventSystem>();
        if (!there || !there.GetComponent<BaseInputModule>())
        {
            var e = there ? there.gameObject : new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            e.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
            e.AddComponent<StandaloneInputModule>();
#endif
        }
        Web.TouchChanged += Show;
        Show(Web.Touch);
    }
    void OnDestroy() => Web.TouchChanged -= Show;
    bool shown = true;
    // Put away behind the page's cards. Hiding them also lets go of whatever was held: the finger's lifting is never heard under a card.
    void Update() { if (shown != (Web.Touch && !Web.Stopped)) Show(Web.Touch); }
    void Show(bool touch)
    {
        shown = touch && !Web.Stopped;
        GetComponent<Canvas>().enabled = GetComponent<GraphicRaycaster>().enabled = shown;
        if (shown) return;
        foreach (var s in GetComponentsInChildren<Stick>()) s.Drop();
        foreach (var p in GetComponentsInChildren<Pad>()) p.Drop();
    }
}

/// A thumb stick. Value runs from nothing to 1; Far is true when it's pushed well past its edge.
public class Stick : Graphic, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    public Rect part;
    public Vector2 rest;            // where the faint ring waits, in CSS pixels from the part's left (or right, if negative) and bottom
    public float radius = 52, dead = .14f;
    /// How high the ring may go, in CSS pixels from the bottom, so it never runs under a button above it. A thumb that lands higher is pushing up.
    public float ceiling = 9999;
    public Vector2 Value { get; private set; }
    public bool Held => finger != None;
    public bool Far { get; private set; }

    const int None = int.MinValue;
    int finger = None;
    Vector2 from, now;              // screen pixels
    Vector2 drawnAt; int wide; float drawnPx;
    public string label; TMPro.TextMeshProUGUI words; bool named;

    protected override void Start() { base.Start(); if (Application.isPlaying && !string.IsNullOrEmpty(label)) words = Pads.Words(transform, label); }

    public override bool Raycast(Vector2 sp, Camera cam) => true;

    void Update()
    {
        float px = Web.Px;
        var r = rectTransform;
        r.anchorMin = part.min; r.anchorMax = part.max; r.offsetMin = r.offsetMax = Vector2.zero;
        if (wide != 0 && wide != Screen.width) Drop();   // the phone was turned
        if (finger == None)
        {
            var i = Web.Inset;
            float x = rest.x >= 0 ? part.xMin * Screen.width + i.x + rest.x * px : part.xMax * Screen.width - i.z + rest.x * px;
            from = now = new Vector2(x, part.yMin * Screen.height + i.w + rest.y * px);
        }
        if (words) { words.enabled = Web.Waiting; words.fontSize = 14 * px; words.rectTransform.position = from; }
        if (named != Web.Waiting) { named = Web.Waiting; SetVerticesDirty(); }
        if (drawnAt != now || wide != Screen.width || drawnPx != px) { drawnAt = now; wide = Screen.width; drawnPx = px; SetVerticesDirty(); }
    }

    public void OnPointerDown(PointerEventData e)
    {
        if (finger != None) return;
        if (e.position.x < 20 * Web.Px || e.position.x > Screen.width - 20 * Web.Px) return;   // a phone's own swipe for going back starts here
        finger = e.pointerId; from = now = e.position; Below(); Set();
        Web.Go();
    }
    public void OnDrag(PointerEventData e)
    {
        if (e.pointerId != finger) return;
        now = e.position;
        // The base follows a thumb that wanders, so turning back is always one short move.
        float max = radius * Web.Px * 1.35f;
        var d = now - from;
        if (d.magnitude > max) { from = now - d.normalized * max; Below(); }
        Set();
    }
    void Below() => from.y = Mathf.Min(from.y, Web.Inset.w + ceiling * Web.Px);
    public void OnPointerUp(PointerEventData e) { if (e.pointerId == finger) Drop(); }
    protected override void OnDisable() { base.OnDisable(); Drop(); }
    void OnApplicationFocus(bool on) { if (!on) Drop(); }
    public void Drop() { finger = None; Value = Vector2.zero; Far = false; SetVerticesDirty(); }

    void Set()
    {
        var d = (now - from) / (radius * Web.Px);
        float m = d.magnitude;
        Far = m > 1.12f;
        Value = m < dead ? Vector2.zero : d / m * Mathf.Clamp01((m - dead) / (1 - dead));
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        float px = Web.Px, s = 1.2f * px;
        Vector2 o = (Vector2)rectTransform.rect.center - RectTransformUtility.WorldToScreenPoint(null, rectTransform.TransformPoint(rectTransform.rect.center));
        bool on = finger != None;
        Vector2 a = from + o, d = Vector2.ClampMagnitude(now - from, radius * px), b = a + d;
        byte line = (byte)(on ? 200 : 170), fill = (byte)(on ? 220 : 120);
        Pads.Ring(vh, a, 0, radius * px, new Color32(0, 0, 0, (byte)(Web.Waiting ? 175 : on ? 105 : 90)), s);   // darker while there's a word in it to read
        Pads.Ring(vh, a, (radius - 2) * px, radius * px, new Color32(255, 255, 255, line), s);
        if (!words || !Web.Waiting) Pads.Ring(vh, b, 0, 22 * px, new Color32(255, 255, 255, fill), s);   // until the first move its name is there instead
    }
}

/// A round button that can be held.
public class Pad : Graphic, IPointerDownHandler, IPointerUpHandler
{
    public Vector2 at; public float size = 72; public string label;
    public bool Held { get; private set; }
    /// Went down this frame.
    public bool Down => frame == Time.frameCount;
    public Action Pressed;
    /// Stays lit: the one that's chosen, out of a few side by side.
    public bool On;
    /// How much of something the button spends is left, drawn round its edge. Below 0: nothing is drawn.
    public float Fill { get => fill; set { if (Mathf.Abs(fill - value) > .004f) { fill = value; SetVerticesDirty(); } } }
    public Color32 FillColour = new Color32(190, 90, 255, 255);
    int frame = -1; float drawnPx, lit, fill = -1; TMPro.TextMeshProUGUI text;

    public string Label { get => label; set { label = value; if (text) text.text = value; } }

    protected override void Start()
    {
        base.Start();
        if (!Application.isPlaying) return;
        text = Pads.Words(transform, label);
        var r = text.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
    }

    void Update()
    {
        float px = Web.Px; var i = Web.Inset; var r = rectTransform;
        bool left = at.x < 0;
        r.anchorMin = r.anchorMax = new Vector2(left ? 0 : 1, 0); r.pivot = new Vector2(.5f, .5f);
        r.sizeDelta = Vector2.one * size * px;
        r.anchoredPosition = new Vector2(left ? i.x - at.x * px : -i.z - at.x * px, i.w + at.y * px);
        if (text) { text.fontSize = 14 * px; text.color = Color.Lerp(Color.white, new Color(.05f, .05f, .055f), lit); }
        if (drawnPx != px) { drawnPx = px; SetVerticesDirty(); }
        float to = Held || On ? 1 : 0;
        if (lit != to) { lit = Mathf.MoveTowards(lit, to, Time.unscaledDeltaTime * 12); SetVerticesDirty(); }
    }

    public override bool Raycast(Vector2 sp, Camera cam) =>
        Vector2.Distance(sp, RectTransformUtility.WorldToScreenPoint(null, transform.position)) < (size / 2 + 10) * Web.Px;

    // The finger that pressed it is the one that lets go of it; others come and go.
    int finger = int.MinValue;
    public void OnPointerDown(PointerEventData e) { if (Held) return; finger = e.pointerId; Held = true; frame = Time.frameCount; Web.Go(); Pressed?.Invoke(); }
    public void OnPointerUp(PointerEventData e) { if (e.pointerId == finger) Held = false; }
    public void Drop() { Held = false; finger = int.MinValue; }
    protected override void OnDisable() { base.OnDisable(); Drop(); }
    void OnApplicationFocus(bool on) { if (!on) Drop(); }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        float px = Web.Px, R = size / 2 * px, s = 1.2f * px;
        Pads.Ring(vh, Vector2.zero, 0, R, new Color32(0, 0, 0, 175), s);   // dark enough to read the label on a white floor
        if (lit > 0) Pads.Ring(vh, Vector2.zero, 0, R, new Color32(255, 255, 255, (byte)(215 * lit)), s);
        float edge = (fill >= 0 ? 5 : 2) * px;
        Pads.Ring(vh, Vector2.zero, R - edge, R, new Color32(255, 255, 255, (byte)(fill >= 0 ? 70 : 190)), s);
        if (fill > 0) Pads.Ring(vh, Vector2.zero, R - edge, R, FillColour, s, fill);
    }
}
