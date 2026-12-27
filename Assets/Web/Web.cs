using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Scripting;

/// Joins the game to the page it runs in on oliverneal.dev: when it's ready, whether it's being touched or typed at,
/// what the page's own buttons cover, and sound and pausing from the page. In the editor it all falls back to a computer.
[Preserve]
public class Web : MonoBehaviour
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void WebSay(string what, string value);
    [DllImport("__Internal")] static extern int WebTouch();
    [DllImport("__Internal")] static extern int WebWide();
    [DllImport("__Internal")] static extern float WebInset(int side);
    [DllImport("__Internal")] static extern int WebCalm();
#else
    static void WebSay(string what, string value) { }
    static int WebTouch() => 0;
    static int WebWide() => Screen.width;
    static float WebInset(int side) => 0;
    static int WebCalm() => 0;
#endif

    /// Is the player using fingers? Starts from the kind of device, then follows what they really do.
    public static bool Touch { get; private set; }
    public static event Action<bool> TouchChanged;

    /// Screen pixels in one CSS pixel. A finger needs the same size on every screen, so controls are sized with this.
    public static float Px => Mathf.Max(.5f, Screen.width / Mathf.Max(1f, WebWide()));

    /// True until the player does something. The game shows itself, stopped, and starts on their first move.
    public static bool Waiting { get; private set; }
    public static event Action Started;

    /// 1 while the game waits, easing to 0 over the first second of play. The board that turns into the game shows more of it from further
    /// away, so open there and come in: multiply the camera's size by Mathf.Lerp(1, 1.5f, Web.Opening).
    public static float Opening { get; private set; } = 1;

    /// The page has just stopped the game: a pause, a hidden tab, or closing. A phone may never bring it back, so save here.
    public static event Action Held;
    /// True while the page has the game stopped, or is showing how a run ended.
    public static bool Stopped => held && !back || ended;
    static bool ended, back;

    static bool held, ready, still = true;
    static float speed = 1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Begin()
    {
        var g = new GameObject("Web");
        DontDestroyOnLoad(g);
        g.AddComponent<Web>();
        Touch = WebTouch() == 1;
        calm = WebCalm() == 1;
        Debug.unityLogger.filterLogType = LogType.Error;   // writing to a browser's console is slow, and some games do it every step
        Application.targetFrameRate = -1;   // as fast as the screen draws
#if UNITY_WEBGL && !UNITY_EDITOR
        WebGLInput.captureAllKeyboardInput = false;   // only while the game itself has the focus, so the page's cards and buttons can be used by keyboard
#endif
    }

    /// Left, top, right and bottom of what's covered, in screen pixels.
    public static Vector4 Inset => new Vector4(WebInset(0), WebInset(1), WebInset(2), WebInset(3)) * Px;

    /// The page's three buttons, in the top right corner: how wide and how tall, in screen pixels.
    public static Vector2 Tools => new Vector2(WebInset(4), WebInset(5)) * Px;

    /// The game can be seen and played: the page takes its picture away. Call it once the first real frame is drawn.
    public static void Ready() { if (!ready) { ready = true; WebSay("ready", ""); } }

    /// Anything else the page may want to know: a finished run, a score.
    public static void Say(string what, string value) { if (what == "over") ended = true; WebSay(what, value); }

    /// Clocks and meters under the page's strip should stay hidden while Waiting is true: half of one showing below it looks broken.
    /// Hold still until the player moves. A place that lives by itself (a station, a dish) can go on living while it waits: Wait(false).
    public static void Wait(bool still = true) { ended = false; Waiting = true; Web.still = still; Apply(); }
    public static void Go() { if (!Waiting) return; Waiting = false; Apply(); WebSay("started", ""); Started?.Invoke(); }

    /// Games that slow or stop time themselves set it here, so the page's pause and theirs don't undo each other.
    public static float Speed { get => speed; set { speed = value; Apply(); } }

    static void Apply() { Time.timeScale = held || Waiting && still ? 0 : speed; }

    void Update()
    {
        if (calm) { Opening = 0; return; }   // asked for less motion
        if (Waiting) Opening = 1;
        else if (Opening > 0) { at = Mathf.Max(0, at - Time.unscaledDeltaTime / .9f); Opening = at * at * (3 - 2 * at); if (at == 0) Opening = 0; }
        if (Waiting) at = 1;
    }
    float at = 1; static bool calm;

    // ---------- from the page, by SendMessage ----------
    [Preserve] public void SetTouch(int on) { bool t = on == 1; if (t == Touch) return; Touch = t; TouchChanged?.Invoke(t); }
    [Preserve] public void SetHeld(int on)
    {
        // 2: carrying on in a moment. The clock still waits, but the controls are back for a thumb to find.
        held = on > 0; back = on == 2; Apply(); AudioListener.pause = held;
        if (on == 1) { Held?.Invoke(); PlayerPrefs.Save(); }
    }
    [Preserve] public void SetSound(int on) { AudioListener.volume = on; }
}
