using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// A small label beside something: what a button is, what a rating means. There's one, and it goes wherever it's wanted.
/// A mouse shows it by pointing, a finger by tapping. The guide for newcomers uses a white one with a point.
public class Tip : MonoBehaviour
{
    RectTransform box, point;
    TextMeshProUGUI words;
    Object from;
    float until;
    string shown = "";

    public bool Showing => gameObject.activeSelf;

    public static Tip Make(RectTransform on, bool white)
    {
        var g = new GameObject(white ? "Guide" : "Tip", typeof(RectTransform), typeof(Image)) { layer = on.gameObject.layer };
        g.transform.SetParent(on, false);
        var tip = g.AddComponent<Tip>();
        tip.box = (RectTransform)g.transform;
        var back = g.GetComponent<Image>(); back.raycastTarget = false; back.color = white ? Color.white : new Color(0, 0, 0, .9f);
        if (white)
        {
            var p = new GameObject("Point", typeof(RectTransform), typeof(CanvasRenderer)) { layer = on.gameObject.layer };
            p.transform.SetParent(g.transform, false);
            var arrow = p.AddComponent<TipPoint>(); arrow.raycastTarget = false;
            tip.point = (RectTransform)p.transform; tip.point.sizeDelta = new Vector2(16, 9);
        }
        tip.words = Layout.Line(g.transform, "Words", "");
        tip.words.color = white ? new Color32(20, 20, 20, 255) : Color.white;
        g.SetActive(false);
        return tip;
    }

    /// Beside something in the interface: under it near the top of the screen, over it near the bottom.
    public void Show(string say, RectTransform beside, Object owner = null, float seconds = 0)
    {
        if (string.IsNullOrWhiteSpace(say) || !beside) { Hide(); return; }
        var c = new Vector3[4]; beside.GetWorldCorners(c);
        float s = Layout.Instance.Scale;
        Put(say, new Rect(c[0].x / s, c[0].y / s, (c[2].x - c[0].x) / s, (c[2].y - c[0].y) / s));
        from = owner; until = seconds > 0 ? Time.unscaledTime + seconds : 0;
    }

    /// Over a spot on the screen, in screen pixels.
    public void Show(string say, Vector2 at, float room)
    {
        float s = Layout.Instance.Scale;
        Put(say, new Rect(at.x / s, at.y / s, 0, room), true);
        from = null; until = 0;
    }

    /// A white line round something, where a label would cover its neighbours.
    public void Ring(RectTransform round)
    {
        Hide();
        if (ring && ring.transform.parent == round) { ring.gameObject.SetActive(true); return; }
        if (!ring)
        {
            ring = new GameObject("Ring", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            ring.raycastTarget = false; ring.type = Image.Type.Sliced; ring.fillCenter = false; ring.pixelsPerUnitMultiplier = 1.6f;
        }
        ring.sprite = round.GetComponent<Image>().sprite; ring.color = Color.white;
        ring.transform.SetParent(round, false); ring.gameObject.SetActive(true);
        Layout.Fill(ring.rectTransform);
    }
    Image ring;

    public void Hide(Object owner = null)
    {
        if (owner && from != owner) return;
        if (ring) ring.gameObject.SetActive(false);
        from = null; if (gameObject.activeSelf) gameObject.SetActive(false);
    }

    void Update() { if (until > 0 && Time.unscaledTime > until) { until = 0; Hide(); } }

    void Put(string say, Rect o, bool over = false)
    {
        float s = Layout.Instance.Scale, W = Screen.width / s, H = Screen.height / s;
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        if (transform.GetSiblingIndex() != transform.parent.childCount - 1) transform.SetAsLastSibling();
        float size = point ? 15 : 14, widest = Mathf.Min(320, W - 40);
        if (shown != say)
        {
            shown = say;
            words.fontSize = size; words.enableAutoSizing = false; words.alignment = TextAlignmentOptions.Center;
        }
        words.textWrappingMode = TextWrappingModes.Normal;
        var want = words.GetPreferredValues(say, widest, 0);
        if (want.y < size * 2) words.textWrappingMode = TextWrappingModes.NoWrap;
        words.text = say;
        float w = Mathf.Min(want.x, widest) + 22, h = want.y + (point ? 14 : 12), gap = point ? 12 : 6;
        bool below = !over && o.center.y > H * .55f && o.yMin - gap - h > 4;
        float x = Mathf.Clamp(o.center.x - w / 2, 8, W - w - 8), y = below ? o.yMin - gap : o.yMax + gap + h;
        y = Mathf.Clamp(y, h + 6, H - 6);
        Layout.Box(box, x, H - y, w, h);
        Layout.Fill(words.rectTransform);
        if (!point) return;
        point.anchorMin = point.anchorMax = new Vector2(0, below ? 1 : 0); point.pivot = new Vector2(.5f, 0);
        point.anchoredPosition = new Vector2(Mathf.Clamp(o.center.x - x, 14, w - 14), below ? -1 : 1);
        point.localRotation = Quaternion.Euler(0, 0, below ? 0 : 180);
    }
}

/// The point on a label.
public class TipPoint : Graphic
{
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        var r = rectTransform.rect;
        vh.AddVert(new Vector3(r.xMin, r.yMin), color, Vector4.zero); vh.AddVert(new Vector3(r.center.x, r.yMax), color, Vector4.zero); vh.AddVert(new Vector3(r.xMax, r.yMin), color, Vector4.zero);
        vh.AddTriangle(0, 1, 2);
    }
}
