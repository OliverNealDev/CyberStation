using System.Collections.Generic;
using UnityEngine;

/// What the player's hand is doing. With a mouse it only says where it is and whether it's pressed. With fingers it decides what each touch
/// means when it lands and keeps to it: looking around, carrying the thing being placed, holding litter, or pinching.
[DefaultExecutionOrder(-500)]
public class Hand : MonoBehaviour
{
    public static Vector2 At { get; private set; }
    public static bool Down { get; private set; }
    public static bool Held { get; private set; }
    /// The litter a finger is resting on.
    public static Litter Cleaning { get; private set; }

    enum Grip { None, Look, Carry, Clean }
    Grip grip;
    int lead = -1;
    Vector2 start, last, carryFrom, lastMid;
    float landed, lastGap;
    bool moved, pinching;
    readonly HashSet<int> onUi = new HashSet<int>();
    readonly List<Touch> live = new List<Touch>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Begin()
    {
        var g = new GameObject("Hand");
        DontDestroyOnLoad(g);
        Input.simulateMouseWithTouches = false;     // two fingers would press the right button
        g.AddComponent<Hand>();
    }

    void Update()
    {
        Down = Held = false;
        if (Web.Waiting && Anything()) Web.Go();

        if (Web.Touch) { Fingers(); return; }

        Cleaning = null; grip = Grip.None; lead = -1; pinching = false;
        At = Input.mousePosition;
        Down = Input.GetMouseButtonDown(0);
        Held = Input.GetMouseButton(0);
    }

    /// The first thing the player does, whatever it is.
    static bool Anything() => Input.touchCount > 0 || Mathf.Abs(Input.mouseScrollDelta.y) > .01f || Input.anyKeyDown && !Input.GetKeyDown(KeyCode.Escape);

    static bool Over(TouchPhase p) => p == TouchPhase.Ended || p == TouchPhase.Canceled;

    void Fingers()
    {
        live.Clear();
        bool leadSeen = false;
        foreach (var t in Input.touches)
        {
            if (t.phase == TouchPhase.Began)
            {
                if (PointerUiUtility.IsOverBlockingUi(t.position)) onUi.Add(t.fingerId); else onUi.Remove(t.fingerId);
            }
            if (onUi.Contains(t.fingerId)) { if (Over(t.phase)) onUi.Remove(t.fingerId); continue; }
            if (!Over(t.phase)) { live.Add(t); leadSeen |= t.fingerId == lead; continue; }
            if (t.fingerId == lead && !pinching) { leadSeen = true; Release(t.position, t.phase == TouchPhase.Canceled); }
        }
        if (!leadSeen && lead != -1 && !pinching) Let();

        var cam = OrthographicCameraController.Instance;
        if (live.Count >= 2)
        {
            Vector2 a = live[0].position, b = live[1].position, mid = (a + b) / 2;
            float gap = Mathf.Max(1, Vector2.Distance(a, b));
            if (!pinching) { Let(); pinching = true; }
            else if (cam && !UIController.IsCameraInputBlockedByMenu) { cam.Slide(lastMid, mid); cam.Pinch(lastGap / gap, mid); }
            lastMid = mid; lastGap = gap;
            return;
        }
        if (live.Count == 0) { pinching = false; return; }

        var one = live[0];
        if (pinching)
        {
            // One finger is left: it can go on looking around, but it was never a tap.
            pinching = false; lead = one.fingerId; grip = Grip.Look; moved = true; start = last = one.position;
            return;
        }
        if (one.fingerId != lead) Press(one); else Move(one.position);
        At = one.position; Held = true;
    }

    void Press(Touch t)
    {
        lead = t.fingerId; moved = false; landed = Time.unscaledTime;
        start = last = At = t.position;
        grip = Grip.Look;
        if (UIController.IsCameraInputBlockedByMenu) { grip = Grip.None; return; }
        if (UIController.IsUiHidden) return;
        var build = BuildController.Instance;
        if (build && build.TryGrab(start, out carryFrom)) grip = Grip.Carry;
        else if (build && !build.IsAnyBuildModeActive && Litter.Near(start, 26 * Web.Px) is Litter l) { grip = Grip.Clean; Cleaning = l; }
    }

    void Move(Vector2 to)
    {
        if (!moved && (to - start).magnitude > 8 * Web.Px)
        {
            moved = true;
            // A finger that sets off at once was going to look around, whatever it landed on.
            if (grip == Grip.Clean && Time.unscaledTime - landed < .3f) { grip = Grip.Look; Cleaning = null; }
            if (grip == Grip.Look) last = to;   // don't jump by the distance it took to be sure
        }
        if (moved && grip == Grip.Look && OrthographicCameraController.Instance) OrthographicCameraController.Instance.Slide(last, to);
        if (moved && grip == Grip.Carry && BuildController.Instance) BuildController.Instance.CarryTo(carryFrom + to - start);
        last = to;
    }

    void Release(Vector2 at, bool cancelled)
    {
        var held = Cleaning;
        bool tap = !moved && !cancelled;
        Let();
        if (!tap) return;
        var ui = UIController.Instance; var build = BuildController.Instance;
        if (UIController.IsUiHidden) ui.SetUiHidden(false);
        else if (UIController.IsCameraInputBlockedByMenu) ui.Back();
        else if (build && build.IsAnyBuildModeActive) build.Tap(at);
        else if (held) held.Remind();
    }

    void Let() { lead = -1; grip = Grip.None; Cleaning = null; moved = false; }
    void OnApplicationFocus(bool on) { if (!on) { Let(); pinching = false; onUi.Clear(); } }
}
