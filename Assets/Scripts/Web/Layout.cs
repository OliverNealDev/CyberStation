using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Puts the interface where it fits the screen it's on. Everything is measured in the pixels a finger or an eye sees (CSS pixels), a little
/// larger on a big monitor, so a row is as tall on a phone as on a desk. Sideways the panels sit in the middle under the bar, as they always
/// did. Upright they're sheets the width of the phone, and the bar's buttons move to the bottom.
public class Layout : MonoBehaviour
{
    public static Layout Instance { get; private set; }

    /// The hold-to-clean bar was drawn for a bigger picture than this.
    public static float PromptScale => Instance ? (Instance.touch ? .8f : .68f) : 1f;

    static readonly Color Dark = new Color32(33, 33, 33, 255), Grey = new Color32(58, 58, 58, 255), Soft = new Color32(178, 178, 178, 255);

    UIController ui;
    BuildController build;
    RectTransform top;                  // the whole canvas
    CanvasScaler scaler;
    float W, H, L, T, R, B, k, bar, foot, toolsWide;
    bool touch, tall, low;
    string shape = "";

    RectTransform strip, turnLeft, turnRight, tabs;
    Button stop, rotate, go;
    TextMeshProUGUI stripName;
    Tip tip;

    /// The middle of the station as it's seen between the bars, in screen pixels.
    public Vector2 Middle => new Vector2(L + (W - L - R) / 2, H - (bar + (H - bar - foot) / 2)) * Scale;
    public float Scale => Web.Px * k;
    public Tip Tips => tip;
    public bool Tall => tall;

    public void Begin(UIController owner, BuildController controller)
    {
        Instance = this; ui = owner; build = controller;
        top = (RectTransform)transform;
        scaler = GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        foreach (string path in new[] { "InGameUI", "InGameUI/TopBar", "InGameUI/TopBar/Buttons", "InGameUI/TopBar/Buttons/LeftButtons", "InGameUI/TopBar/Buttons/RightButtons", "InGameUI/Panels", "InGameUI/BillFeedAnchor", "InteractablePrompts" })
            if (Find(path) is RectTransform t) Fill(t);
        foreach (var group in Find("InGameUI/TopBar").GetComponentsInChildren<HorizontalLayoutGroup>(true)) group.enabled = false;
        Make();
        Web.TouchChanged += OnTouchChanged;
        Arrange();
    }

    void OnDestroy() => Web.TouchChanged -= OnTouchChanged;
    void OnTouchChanged(bool on) => shape = "";

    float ask; int wide, high;
    void Update()
    {
        // Asking the page takes time, so it's only asked now and then, or when the picture has changed size.
        if (Time.unscaledTime > ask || wide != Screen.width || high != Screen.height || shape == "")
        {
            ask = Time.unscaledTime + .25f; wide = Screen.width; high = Screen.height;
            var i = Web.Inset;
            string now = $"{wide} {high} {Web.Px} {Web.Touch} {i.x} {i.y} {i.z} {i.w} {Web.Tools.x}";
            if (now != shape) { shape = now; Arrange(); }
        }
        Strip();
    }

    // ---------- the pieces ----------

    RectTransform Find(string path) => transform.Find(path) as RectTransform;
    static RectTransform In(Component root, string path) => root.transform.Find(path) as RectTransform;
    static RectTransform In(GameObject root, string path) => root.transform.Find(path) as RectTransform;

    /// Places something by its top left corner, measured from its parent's.
    public static void Box(RectTransform r, float x, float y, float w, float h)
    {
        if (!r) return;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
        r.anchoredPosition = new Vector2(x, -y);
        r.sizeDelta = new Vector2(w, h);
        r.localScale = Vector3.one;
    }

    public static void Fill(RectTransform r, float margin = 0)
    {
        if (!r) return;
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.pivot = new Vector2(.5f, .5f);
        r.offsetMin = Vector2.one * margin; r.offsetMax = Vector2.one * -margin;
        r.localScale = Vector3.one;
    }

    static void Write(TMP_Text t, float size, TextAlignmentOptions at, bool wrap = false, Color? colour = null)
    {
        if (!t) return;
        t.enableAutoSizing = true; t.fontSizeMax = size; t.fontSizeMin = Mathf.Min(size, 12f); t.fontSize = size;
        t.alignment = at; t.margin = Vector4.zero; t.raycastTarget = false;
        t.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        t.overflowMode = wrap ? TextOverflowModes.Truncate : TextOverflowModes.Overflow;
        if (colour is Color c) t.color = c;
    }
    static TMP_Text Text(Component c) => c ? c.GetComponentInChildren<TMP_Text>(true) : null;

    /// A line of text on something that has none yet.
    public static TextMeshProUGUI Line(Transform on, string name, string say)
    {
        if (on.Find(name) is Transform old) { var o = old.GetComponent<TextMeshProUGUI>(); o.text = say; return o; }
        var g = new GameObject(name, typeof(RectTransform)) { layer = on.gameObject.layer };
        g.transform.SetParent(on, false);
        var t = g.AddComponent<TextMeshProUGUI>();
        t.text = say; t.raycastTarget = false; t.color = Color.white;
        return t;
    }

    Button Copy(Button from, Transform to, string name, string say, Color? back, Color? ink, Action press)
    {
        var b = Instantiate(from, to);
        b.name = name; b.gameObject.SetActive(true); b.interactable = true;
        foreach (var old in b.GetComponents<UIButtonSoundHook>()) DestroyImmediate(old);
        b.onClick = new Button.ButtonClickedEvent();
        b.onClick.AddListener(() => press());
        SoundEffectController.Hook(b.transform);
        var t = Text(b);
        if (t) { t.text = say; if (ink is Color i) t.color = i; }
        if (back is Color c) b.image.color = c;
        return b;
    }

    static void PutText(Button b, float size) { var t = Text(b); if (!t) return; Fill(t.rectTransform, 4); Write(t, size, TextAlignmentOptions.Center); }

    void Make()
    {
        var trains = ui.trainPanel.GetComponent<TrainMenuController>();
        var plain = trains.buyServiceButton; var red = trains.endServiceButton;

        var g = new GameObject("Strip", typeof(RectTransform), typeof(Image)) { layer = gameObject.layer };
        strip = (RectTransform)g.transform; strip.SetParent(Find("InGameUI"), false);
        g.GetComponent<Image>().color = new Color(0, 0, 0, .92f);
        stop = Copy(plain, strip, "Stop", "Stop", Grey, Color.white, () => build.ExitBuildModes());
        rotate = Copy(plain, strip, "Rotate", "Rotate", Grey, Color.white, () => build.Rotate());
        go = Copy(plain, strip, "Go", "Place", null, null, () => { if (build.isDemolishMode) build.Demolish(); else build.Place(); });
        stripName = Line(strip, "Name", "");
        strip.gameObject.SetActive(false);

        turnLeft = Turner("TurnLeft", 45, false); turnRight = Turner("TurnRight", -45, true);

        tabs = (RectTransform)new GameObject("Tabs", typeof(RectTransform), typeof(Image)).transform;
        tabs.SetParent(Find("InGameUI/TopBar"), false); tabs.SetAsFirstSibling();
        tabs.GetComponent<Image>().color = new Color(0, 0, 0, .92f);

        // [Q] and [E] beside the camera can be pressed too.
        var eye = Find("InGameUI/TopBar/Image");
        Turnable(In(eye, "Text (TMP)"), 45); Turnable(In(eye, "Text (TMP) (1)"), -45);

        tip = Tip.Make(top, false);
        SoundEffectController.Hook(transform);
    }

    RectTransform Turner(string name, float angle, bool right)
    {
        var g = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button)) { layer = gameObject.layer };
        g.transform.SetParent(Find("InGameUI/TopBar"), false);
        g.GetComponent<Image>().color = new Color(0, 0, 0, .7f);
        g.GetComponent<Button>().onClick.AddListener(() => OrthographicCameraController.Instance.Turn(angle));
        var a = new GameObject("Arrow", typeof(RectTransform), typeof(CanvasRenderer)); a.transform.SetParent(g.transform, false);
        var arrow = a.AddComponent<TurnArrow>(); arrow.right = right; arrow.raycastTarget = false;
        Fill((RectTransform)a.transform);
        return (RectTransform)g.transform;
    }

    static void Turnable(RectTransform label, float angle)
    {
        if (!label) return;
        var t = label.GetComponent<TMP_Text>(); t.raycastTarget = true;
        var b = label.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None;
        b.onClick.AddListener(() => OrthographicCameraController.Instance.Turn(angle));
    }

    // ---------- the whole screen ----------

    /// Called whenever the screen changes shape, a panel opens, or what's in one changes.
    public void Arrange()
    {
        if (!ui || busy) return;
        busy = true;
        try { ArrangeAll(); } finally { busy = false; }
    }
    bool busy;

    void ArrangeAll()
    {
        float px = Web.Px, cw = Screen.width / px, ch = Screen.height / px;
        touch = Web.Touch;
        tall = ch > cw && cw < 700;
        low = ch < 500;
        k = touch || Mathf.Min(cw, ch) < 600 ? 1 : Mathf.Clamp(Mathf.Min(cw / 1440, ch / 810), .85f, 1.5f);
        scaler.scaleFactor = px * k;
        var i = Web.Inset / (px * k);
        W = cw / k; H = ch / k; L = i.x; T = i.y; R = i.z; B = i.w;
        toolsWide = Web.Tools.x / (px * k);
        bar = tall ? Mathf.Max(T, 52 / k) : T + 52 / k;
        foot = tall ? 56 + B : 0;

        TopBar();
        if (ui.settingsPanel.activeSelf) Settings(ui.settingsPanel);
        if (ui.trainPanel.activeSelf) List(ui.trainPanel, "Trains", "BuyServiceButton", "EndServiceButton", 3);
        if (ui.staffPanel.activeSelf) List(ui.staffPanel, "Androids", "HireStaffButton", "FireStaffButton", 3);
        if (ui.expansionPanel.activeSelf) List(ui.expansionPanel, "Expansions", "BuyExpansionButton", null, 3);
        if (ui.platformPanel.activeSelf) Platforms(ui.platformPanel);
        if (ui.ratingsPanel.activeSelf) Ratings(ui.ratingsPanel);
        if (ui.progressionPanel.activeSelf) Progression(ui.progressionPanel);
        if (ui.buildPanel.activeSelf) Build(ui.buildPanel);
        Strip();
    }

    bool AnyPanel => ui.settingsPanel.activeSelf || ui.trainPanel.activeSelf || ui.staffPanel.activeSelf || ui.expansionPanel.activeSelf || ui.platformPanel.activeSelf || ui.ratingsPanel.activeSelf || ui.progressionPanel.activeSelf || touch && ui.buildPanel.activeSelf;

    void TopBar()
    {
        var b = Find("InGameUI/TopBar");
        float row = 52 / k, mid = bar - row / 2;            // the middle of the line the page's own buttons are on
        Box(In(b, "Panel"), 0, 0, W, bar); In(b, "Panel").GetComponent<Image>().color = new Color(0, 0, 0, .92f);

        var left = new[] { ui.progressionMenuButton, ui.ratingsMenuButton, ui.trainMenuButton };
        var right = new[] { ui.buildMenuButton, ui.platformMenuButton, ui.expansionMenuButton, ui.staffMenuButton };
        var money = ui.moneyText;
        var tier = In(b, "ProgressionTopBarUI"); Fill(tier);
        float tx, ty, tw;

        // Four arrows are the page's own full-screen button on a phone, so there it's a piece of floor with a plus.
        arrows ??= ui.expansionMenuButton.image.sprite; tile ??= Resources.Load<Sprite>("ExpandTile");
        ui.expansionMenuButton.image.sprite = touch && tile ? tile : arrows;
        var shown = new List<Button>();
        foreach (var x in left) if (x.gameObject.activeSelf) shown.Add(x);
        int lefts = shown.Count;
        foreach (var x in right) if (x.gameObject.activeSelf) shown.Add(x);
        shown.Add(ui.settingsButton);
        if (!touch) foreach (var x in shown) if (In(x, "Word")) In(x, "Word").gameObject.SetActive(false);

        if (tall)
        {
            Box(tabs, 0, H - foot, W, foot);
            if (touch)
            {
                var slots = Share(shown, W - L - R - 4, 26, out float size, out _);
                float x = L + (W - L - R) / 2; foreach (float s in slots) x -= s / 2;
                for (int n = 0; n < shown.Count; n++) { Named(shown[n], x + slots[n] / 2, H - foot, 56, slots[n], size); x += slots[n]; }
            }
            else
            {
                float step = Mathf.Min(64, (W - L - R - 8) / shown.Count), from = L + (W - L - R - step * shown.Count) / 2 + step / 2;
                for (int n = 0; n < shown.Count; n++) Icon(shown[n], from + n * step, H - foot + 28, 26, Mathf.Min(step, 56));
            }
            tx = L + 12; ty = mid - 22; tw = 92;
            float room = W - toolsWide - (tx + tw + 6);
            Box(money.rectTransform, tx + tw + 6, mid - 16, room, 32); Write(money, 21, TextAlignmentOptions.Center);
        }
        else if (touch)
        {
            // The money is in the middle, or as near it as the page's buttons allow.
            float edge = Mathf.Max(toolsWide, R), half = 56, size, rights = 0, x; float[] slots;
            for (; ; half -= 10) { slots = Share(shown, W - edge - L - 8 - half * 2, 18, out size, out bool fits); if (fits && size >= 10 || half <= 36) break; }
            int last = slots.Length - 1; for (int n = lefts; n < last; n++) rights += slots[n];
            float settings = W - edge - 4 - slots[last] / 2;
            float middle = Mathf.Min(W / 2, settings - slots[last] / 2 - rights - half);
            Box(money.rectTransform, middle - half, mid - 17, half * 2, 34); Write(money, 23, TextAlignmentOptions.Center);
            x = middle - half; for (int n = lefts - 1; n >= 0; n--) { x -= slots[n]; Named(shown[n], x + slots[n] / 2, mid - 26, 52, slots[n], size); }
            x = middle + half; for (int n = lefts; n < last; n++) { Named(shown[n], x + slots[n] / 2, mid - 26, 52, slots[n], size); x += slots[n]; }
            Named(ui.settingsButton, settings, mid - 26, 52, slots[last], size);
            tx = L + 14; ty = bar + 10; tw = low ? 110 : 150;
        }
        else
        {
            // On the narrowest phones they stand a little closer, or the first would be off the edge.
            float edge = Mathf.Max(toolsWide, R), half = W < 600 ? 48 : 56, step = Mathf.Min(44, (W - edge - L - half * 2 - 4) / 8);
            float settings = W - edge - step / 2 - 2;
            float x = Mathf.Min(W / 2, settings - step / 2 - half - right.Length * step);
            Box(money.rectTransform, x - half, mid - 17, half * 2, 34); Write(money, 23, TextAlignmentOptions.Center);
            float at = x - half - step / 2;
            for (int n = left.Length - 1; n >= 0; n--) if (left[n].gameObject.activeSelf) { Icon(left[n], at, mid, 26, step); at -= step; }
            at = x + half + step / 2;
            foreach (var each in right) if (each.gameObject.activeSelf) { Icon(each, at, mid, 26, step); at += step; }
            Icon(ui.settingsButton, settings, mid, 26, step);
            tx = L + 14; ty = bar + 10; tw = low ? 110 : 150;
        }
        money.raycastTarget = true;

        float line = tall ? 14 : low ? 15 : 17;
        Box(In(tier, "Tier Text"), tx, ty, tw, line + 3); Write(In(tier, "Tier Text").GetComponent<TMP_Text>(), line, TextAlignmentOptions.Left);
        var slider = In(tier, "Slider"); Box(slider, tx, ty + line + 5, tw, tall ? 6 : 9);
        slider.GetComponent<Slider>().interactable = false;
        Fill(In(slider, "Background")); Fill(In(slider, "Fill Area")); if (In(slider, "Handle Slide Area")) In(slider, "Handle Slide Area").gameObject.SetActive(false);
        var fill = In(slider, "Fill Area/Fill"); if (fill) { fill.sizeDelta = Vector2.zero; fill.anchoredPosition = Vector2.zero; }
        Box(In(tier, "XPText"), tx, ty + line + (tall ? 13 : 17), tw, 16); Write(In(tier, "XPText").GetComponent<TMP_Text>(), tall ? 13 : low ? 13 : 15, TextAlignmentOptions.Left);
        foreach (var g in tier.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;

        var eye = In(b, "Image"); eye.gameObject.SetActive(!touch && !tall);
        if (!touch && !tall)
        {
            Box(eye, L + 50, mid - 13, 26, 26);
            Box(In(eye, "Text (TMP)"), -42, -9, 40, 44); Write(In(eye, "Text (TMP)").GetComponent<TMP_Text>(), 15, TextAlignmentOptions.Center);
            Box(In(eye, "Text (TMP) (1)"), 28, -9, 40, 44); Write(In(eye, "Text (TMP) (1)").GetComponent<TMP_Text>(), 15, TextAlignmentOptions.Center);
            foreach (var t in eye.GetComponentsInChildren<TMP_Text>(true)) t.raycastTarget = true;
        }

        Box(turnLeft, L + 12, H - foot - (tall ? 0 : B) - 60, 48, 48);
        Box(turnRight, W - R - 60, H - foot - (tall ? 0 : B) - 60, 48, 48);

        tier.gameObject.SetActive(!(low && AnyPanel));
        ui.PlaceBills(new Vector2(money.rectTransform.anchoredPosition.x + money.rectTransform.sizeDelta.x / 2, -bar - 6));
    }

    Sprite arrows, tile;

    /// What a button is called: the words a mouse shows by pointing.
    static string Called(Button b) => b.TryGetComponent(out HoverShowChild h) && h.childObject ? Text(h.childObject.transform)?.text ?? "" : "";

    /// How much of a row each button gets. A name takes what it needs, so none is ever cut, and what's left over is shared out between them.
    float[] Share(List<Button> all, float room, float most, out float size, out bool fits)
    {
        var font = ui.moneyText.font; var slots = new float[all.Count];
        foreach (var (s, least) in new[] { (11f, 6f), (10.5f, 6f), (10f, 4f), (9.5f, 4f), (9f, 3f) })
            for (float gap = most; gap >= least; gap -= .5f)
            {
                float sum = 0;
                for (int i = 0; i < slots.Length; i++)
                {
                    float w = 0;
                    foreach (char c in Called(all[i])) if (font.characterLookupTable.TryGetValue(c, out var letter)) w += letter.glyph.metrics.horizontalAdvance;
                    slots[i] = Mathf.Max(w * s / font.faceInfo.pointSize + gap, Mathf.Min(29 + gap, 52)); sum += slots[i];
                }
                size = s; fits = true;
                if (sum <= room) return slots;
            }
        size = 9; fits = false;
        return slots;
    }

    /// A button with its name under it. All of its slot in the row can be pressed.
    void Named(Button b, float x, float y, float high, float slot, float size)
    {
        const float icon = 24; float at = y + (high - 40) / 2;       // the icon, a little air, and the name
        Box((RectTransform)b.transform, x - icon / 2, at, icon, icon);
        b.image.preserveAspect = true;
        b.image.raycastPadding = new Vector4((icon - slot) / 2, at + icon - y - high, (icon - slot) / 2, y - at);
        var word = Line(b.transform, "Word", Called(b)); word.gameObject.SetActive(true);
        Box(word.rectTransform, (icon - slot) / 2, icon + 2, slot, 14); Write(word, size, TextAlignmentOptions.Center, false, new Color(.88f, .88f, .88f));
    }

    static void Icon(Button b, float x, float y, float size, float reach)
    {
        Box((RectTransform)b.transform, x - size / 2, y - size / 2, size, size);
        b.image.raycastPadding = Vector4.one * -(reach - size) / 2;
        b.image.preserveAspect = true;
    }

    // ---------- while something is being placed, taken down or looked over by finger ----------

    int lastCost = int.MinValue; string lastState = "";
    void Strip()
    {
        bool on = build && build.IsAnyBuildModeActive && !ui.buildPanel.activeSelf;
        if (strip.gameObject.activeSelf != on) { strip.gameObject.SetActive(on); lastState = ""; }
        bool menu = UIController.IsCameraInputBlockedByMenu;
        if (turnLeft.gameObject.activeSelf != (touch && !menu)) { turnLeft.gameObject.SetActive(touch && !menu); turnRight.gameObject.SetActive(touch && !menu); }
        var buttons = Find("InGameUI/TopBar/Buttons").gameObject; bool show = !(on && tall);
        if (buttons.activeSelf != show) buttons.SetActive(show);
        if (tabs.gameObject.activeSelf != (tall && show)) tabs.gameObject.SetActive(tall && show);
        if (!on) return;

        bool placing = build.isBuildingMode, wrecking = build.isDemolishMode;
        bool can = placing ? build.CanPlace && build.CanAfford : build.HasDemolishTarget;
        int cost = placing ? build.PlacingCost : build.DemolishRefund;
        string state = $"{placing}{wrecking}{can}{W}{H}";
        if (state == lastState && cost == lastCost) return;
        lastState = state; lastCost = cost;

        rotate.gameObject.SetActive(placing); go.gameObject.SetActive(placing || wrecking);
        stripName.gameObject.SetActive(!placing && !wrecking); stripName.text = "Decoration";
        float h = 56, pad = 8, wide = tall ? W - L - R : 404, y = H - B - h - pad * 2;
        Box(strip, tall ? 0 : L + (W - L - R - wide) / 2, tall ? y : y - 6, tall ? W : wide, tall ? h + pad * 2 + B : h + pad * 2);
        float x = pad + (tall ? L : 0), small = tall ? 92 : 100, rest = wide - pad * 2;
        Box((RectTransform)stop.transform, x, pad, small, h); x += small + pad; rest -= small + pad;
        if (placing) { Box((RectTransform)rotate.transform, x, pad, small, h); x += small + pad; rest -= small + pad; }
        Box((RectTransform)go.transform, x, pad, rest, h); Box(stripName.rectTransform, x, pad, rest, h);
        PutText(stop, 16); PutText(rotate, 16); PutText(go, 18); Write(stripName, 16, TextAlignmentOptions.Center);
        Text(go).text = placing ? $"Place ${cost}" : can ? $"Demolish +${cost}" : "Demolish";
        go.interactable = can;
        go.image.color = wrecking ? new Color32(220, 60, 60, 255) : Color.white;
        Text(go).color = wrecking ? Color.white : new Color32(25, 25, 25, 255);
    }

    // ---------- panels ----------

    /// A panel's frame: black behind, its name across the top and a way out. Returns what's left for the inside.
    Rect Sheet(GameObject panel, string name, float wide, float high)
    {
        float x, y, w, h;
        if (tall) { w = W; h = Mathf.Min(high, H - bar - foot - 68); x = 0; y = H - foot - h; }
        else
        {
            w = Mathf.Min(wide, W - L - R - 16); h = Mathf.Min(high, H - bar - B - 12);
            x = L + (W - L - R - w) / 2; y = bar + Mathf.Max(4, (H - bar - B - h) / 2 * .8f);
        }
        Box((RectTransform)panel.transform, x, y, w, h);
        var back = In(panel, "Panel"); Box(back, 0, 0, w, h); back.SetAsFirstSibling();
        var shade = back.GetComponent<Image>(); shade.color = new Color(0, 0, 0, .9f); shade.raycastTarget = true;

        float head = low ? 44 : 52;
        var title = In(panel, "Text (TMP)") && panel != ui.buildPanel ? In(panel, "Text (TMP)").GetComponent<TMP_Text>() : Line(panel.transform, "Title", name);
        Box(title.rectTransform, 16, 0, w - 32 - (head + 4) * (tall ? 1 : 2) + (tall ? 0 : head), head);
        if (!tall) Box(title.rectTransform, head + 8, 0, w - 2 * (head + 8), head);
        Write(title, low || tall ? 20 : 28, tall ? TextAlignmentOptions.Left : TextAlignmentOptions.Center);

        var shut = In(panel, "Close");
        if (!shut)
        {
            var from = ui.trainSelectionPopup.GetComponent<TrainSelectionPopupController>().closeButton;
            shut = (RectTransform)Copy(from, panel.transform, "Close", "X", null, null, () => ui.Back()).transform;
        }
        CloseAt(shut, w, head);
        return new Rect(6, head, w - 12, h - head - 6);
    }

    /// Held sideways, a panel starts just under the page's own buttons, and the X up there closes the whole game. So the panel's X, and
    /// anything else in its header, stands at the left end instead.
    bool Aside => touch && !tall;

    void CloseAt(RectTransform shut, float w, float head)
    {
        float s = head - 12;
        Box(shut, Aside ? 6 : w - s - 6, 6, s, s);
        shut.GetComponent<Image>().raycastPadding = Vector4.one * -8;
        PutText(shut.GetComponent<Button>(), 20);
        shut.SetAsLastSibling();
    }

    /// A list that scrolls: this many across, each this tall, or each row as tall as it's told.
    float Grid(ScrollRect s, Rect at, int across, float tallness, float gap, Color? back = null, float[] rowsTall = null)
    {
        Box((RectTransform)s.transform, at.x, at.y, at.width, at.height);
        if (back is Color c && s.TryGetComponent(out Image im)) im.color = c;
        s.horizontal = false; s.scrollSensitivity = 30; s.decelerationRate = .12f;
        if (s.horizontalScrollbar) { s.horizontalScrollbar.gameObject.SetActive(false); s.horizontalScrollbar = null; }
        var slide = s.verticalScrollbar; if (slide) { slide.gameObject.SetActive(false); s.verticalScrollbar = null; }
        Fill(s.viewport, 0);
        var list = s.content;
        var grid = list.GetComponent<GridLayoutGroup>();
        float wide = (at.width - gap * (across + 1)) / across;
        int n = list.childCount;
        if (grid)
        {
            grid.enabled = rowsTall == null;
            grid.startCorner = GridLayoutGroup.Corner.UpperLeft; grid.startAxis = GridLayoutGroup.Axis.Horizontal; grid.childAlignment = TextAnchor.UpperLeft;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = across;
            grid.cellSize = new Vector2(wide, tallness); grid.spacing = Vector2.one * gap;
            grid.padding = new RectOffset(Mathf.RoundToInt(gap), Mathf.RoundToInt(gap), Mathf.RoundToInt(gap), Mathf.RoundToInt(gap));
        }
        if (list.TryGetComponent(out ContentSizeFitter f)) f.enabled = false;
        int rows = (n + across - 1) / across;
        float high = gap + rows * (tallness + gap);
        if (rowsTall != null)
        {
            high = gap;
            for (int i = 0; i < n; i++)
            {
                Box((RectTransform)list.GetChild(i), gap + i % across * (wide + gap), high, wide, rowsTall[i / across]);
                if (i % across == across - 1 || i == n - 1) high += rowsTall[i / across] + gap;
            }
        }
        float from = list.anchoredPosition.y;
        list.anchorMin = new Vector2(0, 1); list.anchorMax = new Vector2(1, 1); list.pivot = new Vector2(.5f, 1); list.localScale = Vector3.one;
        list.sizeDelta = new Vector2(0, high);
        list.anchoredPosition = new Vector2(0, Mathf.Clamp(from, 0, Mathf.Max(0, high - at.height)));
        s.vertical = high > at.height + 1;
        return wide;
    }

    static void Middle_(RectTransform r, float w, float h, float y = 0)
    {
        if (!r) return;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f); r.anchoredPosition = new Vector2(0, y); r.sizeDelta = new Vector2(w, h); r.localScale = Vector3.one;
    }

    /// Trains, androids and expansions: pictures to choose from, and one of them in detail beside or below.
    void List(GameObject panel, string name, string buy, string end, int across)
    {
        var s = panel.GetComponentInChildren<ScrollRect>(true);
        bool people = panel == ui.staffPanel;
        Rect r; Rect list, side;
        if (tall)
        {
            across = people ? 2 : 3;
            float each = people ? (W - 12 - 4 * (across + 1)) / across * .8f : 112, d = 220;
            r = Sheet(panel, name, 0, 52 + 10 + d + Mathf.Max(1, (s.content.childCount + across - 1) / across) * (each + 4) + 4);
            list = new Rect(r.x, r.y, r.width, r.height - d - 4); side = new Rect(r.x, r.yMax - d, r.width, d);
        }
        else
        {
            float d = low ? 270 : 240, each = people ? 200 : 194;
            r = Sheet(panel, name, low ? 800 : 824, low ? 400 : Mathf.Max(520, 66 + (s.content.childCount + 2) / 3 * each));
            list = new Rect(r.x, r.y, r.width - d - 4, r.height); side = new Rect(r.xMax - d, r.y, d, r.height);
            if (low) across = people ? 3 : 4;
        }
        float cell = (list.width - 4 * (across + 1)) / across, tallness = people ? cell * (tall ? .8f : low ? .95f : 1.05f) : Mathf.Min(cell, tall ? 112 : 190);
        cell = Grid(s, list, across, tallness, 4, Grey);
        foreach (RectTransform item in s.content)
        {
            if (item.TryGetComponent(out Image im)) im.preserveAspect = false;
            float icon = Mathf.Min(cell, tallness) - (people ? 56 : 14);
            Middle_(In(item, "Icon"), icon, icon);
            if (!people) continue;
            var a = In(item, "Name"); a.anchorMin = new Vector2(0, 1); a.anchorMax = Vector2.one; a.pivot = new Vector2(.5f, 1); a.anchoredPosition = new Vector2(0, -5); a.sizeDelta = new Vector2(-8, 22); a.localScale = Vector3.one;
            Write(a.GetComponent<TMP_Text>(), low || tall ? 15 : 18, TextAlignmentOptions.Center);
            var n = In(item, "AmountHired"); n.anchorMin = Vector2.zero; n.anchorMax = new Vector2(1, 0); n.pivot = new Vector2(.5f, 0); n.anchoredPosition = new Vector2(0, 5); n.sizeDelta = new Vector2(-8, 22); n.localScale = Vector3.one;
            Write(n.GetComponent<TMP_Text>(), low || tall ? 15 : 18, TextAlignmentOptions.Center);
        }

        var v = In(panel, "DetailView"); Box(v, side.x, side.y, side.width, side.height);
        Box(In(v, "Panel"), 0, 0, side.width, side.height); In(v, "Panel").GetComponent<Image>().color = Dark;
        var picture = In(v, "Icon"); var name_ = In(v, "Name"); var words = In(v, "Description"); var cost = In(v, "CostPerMinute");
        var b = In(v, buy); var e = end == null ? null : In(v, end);
        Fill(picture);
        bool brief = side.height < 250 && !tall;
        float w = side.width, h = side.height, p = brief ? 8 : 10;
        if (tall || low)
        {
            float pic = brief ? 44 : 64, top = p + (pic - 54) / 2;      // on a short screen the picture gives way to the words
            Box(In(picture, "IconBackgroundPanel"), p, p, pic, pic); Box(In(picture, "Icon"), p + 2, p + 2, pic - 4, pic - 4);
            Box(name_, p * 2 + pic, top, w - pic - p * 3, 26); Write(name_.GetComponent<TMP_Text>(), 19, TextAlignmentOptions.Left);
            if (cost) { Box(cost, p * 2 + pic, top + 28, w - pic - p * 3, 20); Write(cost.GetComponent<TMP_Text>(), 15, TextAlignmentOptions.Left, false, Soft); }
            float end_ = e ? 104 : 0;
            Box(words, p, p + pic + 8, w - p * 2, h - pic - 48 - p * 3 - 8); Write(words.GetComponent<TMP_Text>(), 14, TextAlignmentOptions.TopLeft, true, Soft); words.GetComponent<TMP_Text>().fontSizeMin = 13;
            if (e) Box(e, p, h - 48 - p, end_ - 6, 48);
            Box(b, p + end_, h - 48 - p, w - p * 2 - end_, 48);
        }
        else
        {
            float pic = Mathf.Clamp(h - 272, 60, 150), y = p;
            Box(In(picture, "IconBackgroundPanel"), (w - pic) / 2, y, pic, pic); Box(In(picture, "Icon"), (w - pic) / 2 + 4, y + 4, pic - 8, pic - 8); y += pic + 8;
            Box(name_, p, y, w - p * 2, 28); Write(name_.GetComponent<TMP_Text>(), 22, TextAlignmentOptions.Center); y += 34;
            if (e) { Box(e, p + 30, y, w - p * 2 - 60, 36); y += 46; }
            Box(words, p, y, w - p * 2, h - y - 104); Write(words.GetComponent<TMP_Text>(), 15, TextAlignmentOptions.Top, true, Soft);
            if (cost) { Box(cost, p, h - 96, w - p * 2, 24); Write(cost.GetComponent<TMP_Text>(), 18, TextAlignmentOptions.Center, false, Color.white); }
            Box(b, p, h - 62, w - p * 2, 52);
        }
        PutText(b.GetComponent<Button>(), low || tall ? 20 : 24);
        if (e) PutText(e.GetComponent<Button>(), 16);
    }

    void Platforms(GameObject panel)
    {
        var s = In(panel, "Scroll View").GetComponent<ScrollRect>();
        float row = low || tall ? 92 : 132;
        bool choosing = ui.trainSelectionPopup.activeSelf;
        var ps = ui.trainSelectionPopup.GetComponentInChildren<ScrollRect>(true);
        int across = tall ? 3 : 4; float each = low || tall ? 104 : 150;
        float choice = choosing ? 66 + (ps.content.childCount + across - 1) / across * (each + 4) : 0;
        Rect r = Sheet(panel, "Platforms", low ? 560 : 640, low ? 400 : Mathf.Max(choice, 64 + s.content.childCount * (row + 4)));
        Rows(s, r, row);
        foreach (RectTransform item in s.content)
        {
            float w = r.width - 8, slot = row - 16;
            Middle_(In(item, "Icon"), 0, 0);
            Box(In(item, "Icon"), 8, 8, slot, slot);
            Box(In(item, "Name"), slot + 20, 0, w - slot * 3 - 50, row); Write(In(item, "Name").GetComponent<TMP_Text>(), low || tall ? 18 : 24, TextAlignmentOptions.Left);
            Box(In(item, "TrainSlot1"), w - slot * 2 - 16, 8, slot, slot); Box(In(item, "TrainSlot2"), w - slot - 8, 8, slot, slot);
        }

        var popup = ui.trainSelectionPopup.transform;
        if (!popup.gameObject.activeSelf) return;
        var size = ((RectTransform)panel.transform).sizeDelta;
        Box((RectTransform)popup, 0, 0, size.x, size.y);
        var back = In(popup, "Panel"); Box(back, 0, 0, size.x, size.y); back.GetComponent<Image>().color = Color.black;
        float head = low ? 44 : 52;
        var title = In(popup, "SelectTrainText"); Box(title, Aside ? head + 8 : 16, 0, size.x - head - 24, head); Write(title.GetComponent<TMP_Text>(), low || tall ? 19 : 26, TextAlignmentOptions.Left);
        CloseAt(In(popup, "CloseButton"), size.x, head);
        var at = new Rect(6, head, size.x - 12, size.y - head - 6);
        float cell = (at.width - 4 * (across + 1)) / across;
        cell = Grid(ps, at, across, Mathf.Min(cell, each), 4, Grey);
        float icon = Mathf.Min(cell, each) - 14;
        foreach (RectTransform item in ps.content) if (item.childCount > 0 && item.GetChild(0).GetComponent<Image>()) Middle_((RectTransform)item.GetChild(0), icon, icon);
        popup.SetAsLastSibling();
    }

    /// A list of rows the width of the panel.
    void Rows(ScrollRect s, Rect at, float row)
    {
        var up = s.content.GetComponent<VerticalLayoutGroup>();
        Grid(s, at, 1, row, 4, Grey);
        if (!up) return;
        up.enabled = false;
        float y = 4;
        foreach (RectTransform item in s.content) { Box(item, 4, y, at.width - 8, row); Card(item); y += row + 4; }
    }

    static void Card(RectTransform item)
    {
        if (!item.TryGetComponent(out Image im)) im = item.gameObject.AddComponent<Image>();
        im.color = Dark;
    }

    void Ratings(GameObject panel)
    {
        Rect r = Sheet(panel, "Station Ratings", low ? 760 : 824, tall ? 470 : low ? 400 : 506);
        Box(In(panel, "Panel (1)"), r.x, r.y, r.width, r.height); In(panel, "Panel (1)").GetComponent<Image>().color = Grey;
        TMP_Text flow = null;
        foreach (Transform t in panel.transform) if (t.TryGetComponent(out TMP_Text x) && x.text.Contains("Throughput")) flow = x;
        if (flow) flow.name = "Flow";
        var station = In(panel, "StationRating"); var all = In(panel, "Ratings");
        if (all.TryGetComponent(out GridLayoutGroup g)) g.enabled = false;
        float gap = 6; Rect cards;
        if (low)
        {
            float side = 250;
            Rate(station, r.x + gap, r.y + gap, side, r.height - 60 - gap * 2, 21, 40);
            if (flow) { Box(flow.rectTransform, r.x + gap, r.yMax - 58, side, 52); Write(flow, 15, TextAlignmentOptions.Center, true); }
            cards = new Rect(r.x + side + gap * 2, r.y + gap, r.width - side - gap * 3, r.height - gap * 2);
            Cards(all, cards, 2, gap);
        }
        else
        {
            float y = r.y + 8;
            if (flow) { Box(flow.rectTransform, r.x + 8, y, r.width - 16, 24); Write(flow, tall ? 15 : 20, TextAlignmentOptions.Center); y += 32; }
            float sw = tall ? r.width - gap * 2 : 330, sh = tall ? 92 : 140;
            Rate(station, r.x + (r.width - sw) / 2, y, sw, sh, tall ? 20 : 28, tall ? 40 : 58); y += sh + (tall ? gap : 26);
            cards = new Rect(r.x + gap, y, r.width - gap * 2, tall ? r.yMax - y - gap : 226);
            Cards(all, cards, tall ? 2 : 3, gap);
        }
    }

    static void Cards(RectTransform all, Rect at, int across, float gap)
    {
        Box(all, at.x, at.y, at.width, at.height);
        int n = 0, rows = (all.childCount + across - 1) / across;
        float w = (at.width - gap * (across - 1)) / across, h = (at.height - gap * (rows - 1)) / rows;
        foreach (RectTransform c in all) { Rate(c, n % across * (w + gap), n / across * (h + gap), w, h, Mathf.Min(19, h * .24f), Mathf.Min((w - 20) / 5, h * .42f)); n++; }
    }

    /// A name, five stars, and what it means when asked.
    static void Rate(RectTransform c, float x, float y, float w, float h, float size, float star)
    {
        Box(c, x, y, w, h);
        Box(In(c, "Panel"), 0, 0, w, h); In(c, "Panel").GetComponent<Image>().color = Dark;
        float all = size * 1.3f + 6 + star, from = (h - all) / 2;
        Box(In(c, "RatingText"), 4, from, w - 8, size * 1.3f); Write(In(c, "RatingText").GetComponent<TMP_Text>(), size, TextAlignmentOptions.Center);
        var stars = In(c, "Stars"); if (stars.TryGetComponent(out HorizontalLayoutGroup g)) g.enabled = false;
        Box(stars, (w - star * 5) / 2, from + size * 1.3f + 6, star * 5, star);
        float big = star * 1.6f;
        for (int i = 0; i < stars.childCount; i++) { Box((RectTransform)stars.GetChild(i), i * star - (big - star) / 2, -(big - star) / 2, big, big); var im = stars.GetChild(i).GetComponent<Image>(); im.preserveAspect = true; im.raycastTarget = false; }
        for (int i = 0; i < c.childCount; i++)
        {
            if (!c.GetChild(i).name.StartsWith("InfoIcon")) continue;
            var info = (RectTransform)c.GetChild(i); float s = Mathf.Clamp(size, 16, 22);
            Box(info, w - s - 6, 6, s, s);
            // Anywhere on the card asks.
            info.GetComponent<Image>().raycastPadding = new Vector4(-(w - s - 6), -(h - s - 6), -6, -6);
        }
    }

    void Progression(GameObject panel)
    {
        Rect r = Sheet(panel, "Progression", low ? 800 : 824, tall ? 560 : low ? 400 : 620);
        Box(In(panel, "Panel (1)"), r.x, r.y, r.width, r.height); In(panel, "Panel (1)").GetComponent<Image>().color = Grey;
        var s = In(panel, "Scroll View").GetComponent<ScrollRect>();
        if (In(panel, "Tiers")) In(panel, "Tiers").gameObject.SetActive(false);
        if (In(s, "Tiers")) In(s, "Tiers").gameObject.SetActive(false);
        float icon = low || tall ? 52 : 76, gap = 6, w = r.width - 8;
        int across = Mathf.Clamp(Mathf.FloorToInt((w - 20 + gap) / (icon + gap)), 1, 8), rows = (8 + across - 1) / across;
        float high = 40 + rows * (icon + gap) + 6;
        Grid(s, r, 1, high, 4, new Color(0, 0, 0, 0));
        foreach (RectTransform tier in s.content)
        {
            var back = In(tier, "Panel"); if (!back) continue; Box(back, 0, 0, w, high);
            Box(In(back, "Text (TMP)"), 12, 6, 90, 28); Write(In(back, "Text (TMP)").GetComponent<TMP_Text>(), 20, TextAlignmentOptions.Left);
            Box(In(back, "Text (TMP) (1)"), 100, 8, 100, 26); Write(In(back, "Text (TMP) (1)").GetComponent<TMP_Text>(), 14, TextAlignmentOptions.Left, false, Soft);
            var things = In(back, "Unlocks"); Box(things, 12, 38, w - 20, rows * (icon + gap));
            if (things.TryGetComponent(out GridLayoutGroup g)) g.enabled = false;
            int n = 0;
            foreach (RectTransform t in things)
            {
                if (!t.gameObject.activeSelf) continue;
                Box(t, n % across * (icon + gap), n / across * (icon + gap), icon, icon); n++;
                Fill(In(t, "Panel")); Fill(In(t, "Icon"), icon * .12f);
            }
        }
    }

    void Settings(GameObject panel)
    {
        var o = In(panel, "SettingOptions"); if (o.TryGetComponent(out VerticalLayoutGroup v)) v.enabled = false;
        if (In(o, "FullscreenOption")) In(o, "FullscreenOption").gameObject.SetActive(false);      // the page has its own button for that
        float gap = 6;
        Rect r = Sheet(panel, "Settings", low ? 760 : 700, tall ? 520 : low ? 400 : 448);
        Box(In(panel, "Panel (1)"), r.x, r.y, r.width, r.height); In(panel, "Panel (1)").GetComponent<Image>().color = Grey;
        Box(o, r.x, r.y, r.width, r.height);
        float x = gap, y = gap, w = r.width - gap * 2, half = tall ? w : (w - gap) / 2, row = low ? 58 : 66;

        Slide(In(o, "SFXAudioOption"), x, y, half, row); if (tall) y += row + gap; else x += half + gap;
        Slide(In(o, "MusicAudioOption"), x, y, half, row); y += row + gap; x = gap;

        var reset = In(o, "ResetSaveDataOption");
        var hide = In(o, "Hide");
        var red = In(reset, "Button").GetComponent<Button>();
        if (!hide)
        {
            hide = (RectTransform)new GameObject("Hide", typeof(RectTransform), typeof(Image)).transform; hide.SetParent(o, false);
            hide.GetComponent<Image>().sprite = In(reset, "Panel").GetComponent<Image>().sprite; hide.GetComponent<Image>().type = Image.Type.Sliced;
            Copy(ui.trainPanel.GetComponent<TrainMenuController>().buyServiceButton, hide, "Button", "HIDE INTERFACE", null, null, () => { ui.CloseAllPanels(); ui.SetUiHidden(true); });
        }
        float block = low ? 98 : tall ? 118 : 124;
        Box(reset, x, y, tall ? w : w - 220 - gap, block);
        Box(hide, tall ? x : w - 220 + gap, tall ? y + block + gap : y, tall ? w : 220, tall ? 60 : block); hide.GetComponent<Image>().color = Dark;
        Box((RectTransform)hide.GetChild(0), tall ? (w - 200) / 2 : 10, tall ? 7 : (block - 46) / 2, 200, 46); PutText(hide.GetChild(0).GetComponent<Button>(), 17);
        var rs = reset.sizeDelta;
        Box(In(reset, "Panel"), 0, 0, rs.x, rs.y); In(reset, "Panel").GetComponent<Image>().color = Dark;
        Box((RectTransform)red.transform, (rs.x - 220) / 2, 8, 220, 46); PutText(red, 18);
        var note = In(reset, "Text (TMP)").GetComponent<TMP_Text>();
        note.text = touch ? "Tapping this button and confirming with a second tap will permanently delete ALL of your save data in this game."
                          : "Clicking this button and confirming with a second click will permanently delete ALL of your save data in this game.";
        Box(note.rectTransform, 10, 58, rs.x - 20, rs.y - 62); Write(note, low || tall ? 13 : 15, TextAlignmentOptions.Center, true, Soft);
        y += block + gap + (tall ? 60 + gap : 0);

        var thanks = In(o, "Playtesters"); if (!thanks) thanks = In(panel, "Playtesters");
        thanks.SetParent(o, false);
        float th = Mathf.Min(r.height - y - gap, low ? 200 : 170);
        Box(thanks, x, y, w, th);
        Box(In(thanks, "Panel"), 0, 0, w, th); In(thanks, "Panel").GetComponent<Image>().color = Dark;
        float head = low ? 4 : 8, name = low ? 22 : 28;
        Box(In(thanks, "Text (TMP) (1)"), 0, head, w, name); Write(In(thanks, "Text (TMP) (1)").GetComponent<TMP_Text>(), low || tall ? 17 : 22, TextAlignmentOptions.Center);
        Box(In(thanks, "Text (TMP)"), 12, head + name, w - 24, th - head * 2 - name - 22); Write(In(thanks, "Text (TMP)").GetComponent<TMP_Text>(), low || tall ? 13 : 15, TextAlignmentOptions.Center, true);
        Box(In(thanks, "Text (TMP) (2)"), 0, th - 20 - head, w / 2 - 4, 20); Write(In(thanks, "Text (TMP) (2)").GetComponent<TMP_Text>(), 15, TextAlignmentOptions.Right);
        Box(In(thanks, "Text (TMP) (3)"), w / 2 + 2, th - 20 - head, w / 2, 20); Write(In(thanks, "Text (TMP) (3)").GetComponent<TMP_Text>(), 15, TextAlignmentOptions.Left);
        int n = 0; foreach (Transform h in thanks) if (h.name.StartsWith("Heart") && h.gameObject.activeSelf) { Box((RectTransform)h, w - 34 + (n == 0 ? 2 : 0), 6 + (n == 0 ? 2 : 0), 24, 24); n++; }
    }

    static void Slide(RectTransform o, float x, float y, float w, float h)
    {
        Box(o, x, y, w, h); Box(In(o, "Panel"), 0, 0, w, h); In(o, "Panel").GetComponent<Image>().color = Dark;
        Box(In(o, "Text (TMP)"), 0, 6, w, 22); Write(In(o, "Text (TMP)").GetComponent<TMP_Text>(), 16, TextAlignmentOptions.Center);
        var s = In(o, "Slider"); float sw = Mathf.Min(300, w - 32);
        Box(s, (w - sw) / 2, h - 34, sw, 28);      // the whole height can be pressed, the line is thinner
        foreach (var name in new[] { "Background", "Fill Area" }) { var b = In(s, name); b.anchorMin = new Vector2(0, .3f); b.anchorMax = new Vector2(1, .7f); b.offsetMin = b.offsetMax = Vector2.zero; b.localScale = Vector3.one; }
        In(s, "Background").GetComponent<Image>().raycastPadding = new Vector4(-8, -10, -8, -18);
        var f = In(s, "Fill Area/Fill"); f.sizeDelta = Vector2.zero; f.anchoredPosition = Vector2.zero;
    }

    // ---------- building ----------

    void Build(GameObject panel)
    {
        var s = In(panel, "Scroll View").GetComponent<ScrollRect>();
        var wreck = In(panel, "DemolishButton"); var light = In(panel, "DecorationButton"); var v = In(panel, "DetailView");
        TMP_Text turn = null;
        foreach (Transform t in panel.transform) if (t.TryGetComponent(out TMP_Text x) && x.name == "Text (TMP)") turn = x;

        if (touch)
        {
            // Rows with the name, what it does and its price, since there's no pointing at a picture to find out.
            // Each is as tall as its description needs, and the panel no taller than the list.
            int columns = tall ? 1 : 2;
            float head = low ? 44 : 52, gap = 4, most = tall ? Mathf.Max(540, H * .7f) : low ? 400 : H;
            Rect r = Sheet(panel, "Build", 800, most);
            float cell = (r.width - gap * (columns + 1)) / columns, wide = cell - 68 - 66, all = gap;
            var rows = new float[(s.content.childCount + columns - 1) / columns];
            for (int i = 0; i < s.content.childCount; i++)
            {
                var item = (RectTransform)s.content.GetChild(i); Lines(item, true);
                var note = In(item, "Note").GetComponent<TMP_Text>(); Write(note, tall ? 14 : 13, TextAlignmentOptions.TopLeft, true, Soft);
                note.enableAutoSizing = false; note.overflowMode = TextOverflowModes.Overflow;
                float lines = Mathf.Ceil(note.GetPreferredValues(note.text, wide, 0).y);
                Box(note.rectTransform, 68, 27, wide, lines);
                rows[i / columns] = Mathf.Max(rows[i / columns], 64, 27 + lines + 8);
            }
            foreach (float row in rows) all += row + gap;
            r = Sheet(panel, "Build", 800, Mathf.Min(most, head + 6 + all));
            v.gameObject.SetActive(false); if (turn) turn.gameObject.SetActive(false);
            float w = ((RectTransform)panel.transform).sizeDelta.x;
            float tool = Aside ? head + 26 : w - head * 2 - 22;
            Icon(wreck.GetComponent<Button>(), tool, head / 2, 26, 44); Icon(light.GetComponent<Button>(), tool + (Aside ? 44 : head), head / 2, 26, 44);
            Grid(s, r, columns, 64, gap, Grey, rows);
            for (int i = 0; i < s.content.childCount; i++)
            {
                var item = (RectTransform)s.content.GetChild(i); float row = rows[i / columns];
                Middle_(In(item, "Icon"), 0, 0); Box(In(item, "Icon"), 4, (row - 56) / 2, 56, 56);
                Box(In(item, "Name"), 68, 6, wide, 22); Write(In(item, "Name").GetComponent<TMP_Text>(), 16, TextAlignmentOptions.Left, false, Color.white);
                Box(In(item, "Cost"), cell - 66, 0, 58, row); Write(In(item, "Cost").GetComponent<TMP_Text>(), 17, TextAlignmentOptions.Right);
            }
            return;
        }

        // With a mouse it's the tray along the bottom that it always was.
        float high = low ? 150 : 178, handle = 40, foot_ = B;
        Box((RectTransform)panel.transform, 0, H - high - foot_, W, high + foot_);
        var back = In(panel, "Panel"); Box(back, 0, 0, W, high + foot_); back.GetComponent<Image>().color = new Color(0, 0, 0, .9f); back.SetAsFirstSibling();
        if (In(panel, "Title")) In(panel, "Title").gameObject.SetActive(false);
        v.gameObject.SetActive(true);
        float side = Mathf.Min(390, W * .3f), inner = high - handle - 6;
        Box(v, 6, 0, side, high);
        Box(In(v, "Panel"), 0, handle, side, inner); In(v, "Panel").GetComponent<Image>().color = Dark;
        float pic = Mathf.Min(96, inner - 34);
        Box(In(v, "IconBackgroundPanel"), side - pic - 8, handle + 6, pic, pic); Box(In(v, "Icon"), side - pic - 6, handle + 8, pic - 4, pic - 4);
        Box(In(v, "Description"), 10, handle + 8, side - pic - 28, inner - 12); Write(In(v, "Description").GetComponent<TMP_Text>(), 14, TextAlignmentOptions.TopLeft, true, Soft);
        Box(In(v, "Name"), 10, 6, side - 16, 28); Write(In(v, "Name").GetComponent<TMP_Text>(), 20, TextAlignmentOptions.Left);
        Box(In(v, "Cost"), side - pic - 8, high - 32, pic, 24); Write(In(v, "Cost").GetComponent<TMP_Text>(), 20, TextAlignmentOptions.Center);
        if (turn) { turn.gameObject.SetActive(true); Box(turn.rectTransform, side + 20, 6, 240, 28); Write(turn, 17, TextAlignmentOptions.Left); }
        Icon(light.GetComponent<Button>(), W - 74, handle / 2, 26, 40); Icon(wreck.GetComponent<Button>(), W - 118, handle / 2, 26, 40);
        var shut = In(panel, "Close");
        if (!shut) { Sheet(panel, "Build", W, high); Build(panel); return; }
        CloseAt(shut, W - 6, handle);
        var chosen = In(v, "Icon").GetComponent<Image>(); chosen.enabled = chosen.sprite;
        var tray = new Rect(side + 12, handle, W - side - 18, inner);
        float over = H - high - foot_ - bar;
        foreach (var (mode, n) in new[] { ("DemolishUI", 0), ("DecorationUI", 1) })
        {
            var m = In(panel, mode); Box(m, 0, -over + 14 + n * 40, W, 40);
            Fill(In(m, "Text (TMP)")); Write(In(m, "Text (TMP)").GetComponent<TMP_Text>(), 30, TextAlignmentOptions.Center);
        }
        float box = Mathf.Min(inner - 8, 122);
        int across = Mathf.Max(1, Mathf.FloorToInt((tray.width - 4) / (box + 4)));
        Grid(s, tray, across, box, 4, Grey);
        if (s.content.TryGetComponent(out GridLayoutGroup g)) g.cellSize = new Vector2(box, box);
        foreach (RectTransform item in s.content) { Middle_(In(item, "Icon"), box - 14, box - 14); Lines(item, false); }
    }

    static void Lines(RectTransform item, bool on)
    {
        foreach (string n in new[] { "Name", "Note", "Cost" }) if (In(item, n) is RectTransform t) t.gameObject.SetActive(on);
    }
}

/// Two arcs of an arrow going round, for turning the view.
public class TurnArrow : Graphic
{
    public bool right;

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        var box = rectTransform.rect;
        float r = box.width * .24f, thick = box.width * .055f, side = right ? 1 : -1;
        Vector2 c = box.center;
        const int n = 28;
        // From low on one side, over the top, to a head on the other.
        for (int i = 0; i <= n; i++)
        {
            float a = Mathf.Lerp(-150, 60, i / (float)n) * Mathf.Deg2Rad;
            var d = new Vector2(Mathf.Sin(a) * side, Mathf.Cos(a));
            vh.AddVert(c + d * (r - thick / 2), color, Vector4.zero); vh.AddVert(c + d * (r + thick / 2), color, Vector4.zero);
            if (i == 0) continue;
            int v = i * 2; vh.AddTriangle(v - 2, v - 1, v + 1); vh.AddTriangle(v - 2, v + 1, v);
        }
        float e = 60 * Mathf.Deg2Rad;
        var out_ = new Vector2(Mathf.Sin(e) * side, Mathf.Cos(e)); var along = new Vector2(Mathf.Cos(e) * side, -Mathf.Sin(e));
        int at = vh.currentVertCount;
        vh.AddVert(c + out_ * (r - thick * 1.9f), color, Vector4.zero); vh.AddVert(c + out_ * (r + thick * 1.9f), color, Vector4.zero); vh.AddVert(c + out_ * r + along * thick * 2.8f, color, Vector4.zero);
        vh.AddTriangle(at, at + 1, at + 2);
    }
}
