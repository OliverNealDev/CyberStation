using UnityEngine;
using UnityEngine.Rendering.Universal;

/// Draws the station as sharply as the machine can keep up with. It starts sharp, and gives up a step only when it has been slow for a while
/// and the step really makes the frames come quicker. The glow stays at every step, and the interface is always drawn at full sharpness.
public class Sharpness : MonoBehaviour
{
    static readonly (float scale, int samples, bool smooth, int glow)[] Steps = { (1f, 4, true, 6), (.85f, 4, false, 5), (.7f, 4, false, 4), (.55f, 4, false, 4) };
    const float Slow = 1f / 45;
    const int Window = 90;

    int step, frames, slow, slowWindows;
    float time, before, rest;
    bool settled;
    float density;
    Camera view;

    void Start() { Set(0); rest = 4; }

    void Update()
    {
        if (view != Camera.main || Time.frameCount % 60 == 0 && density != Web.Px) Set(step);
        float d = Time.unscaledDeltaTime;
        // Loading, a hitch, or back from another tab says nothing about how fast it draws.
        if (settled || Web.Waiting || Time.timeScale == 0 || rest > 0) { if (!Web.Waiting) rest -= Mathf.Min(d, .1f); frames = slow = 0; time = 0; return; }
        if (d > .25f) return;
        time += d; if (d > Slow) slow++;
        if (++frames < Window) return;
        float now = time / frames; bool isSlow = slow > Window / 2;
        frames = slow = 0; time = 0;
        if (before > 0)
        {
            if (now > before * .92f) { Set(step - 1); settled = true; return; }     // it wasn't the drawing that was slow
            before = 0;
        }
        slowWindows = isSlow ? slowWindows + 1 : 0;
        if (slowWindows < 2 || step == Steps.Length - 1) return;
        slowWindows = 0; before = now; Set(step + 1); rest = .5f;
    }

    void Set(int to)
    {
        step = to; density = Web.Px;
        view = Camera.main;
        if (!view) return;
        var s = Steps[step];
        // Two dots to a pixel on a phone is more than anyone sees in moving shapes: about one and a half is plenty.
        UniversalRenderPipeline.asset.renderScale = Mathf.Clamp(s.scale * Mathf.Min(1f, 1.6f / Mathf.Max(1f, density)), .3f, 1f);
        UniversalRenderPipeline.asset.msaaSampleCount = s.samples;
        view.GetUniversalAdditionalCameraData().antialiasing = s.smooth ? AntialiasingMode.SubpixelMorphologicalAntiAliasing : AntialiasingMode.None;
        foreach (var v in FindObjectsByType<UnityEngine.Rendering.Volume>(FindObjectsSortMode.None))
            if (v.profile.TryGet(out Bloom glow)) glow.maxIterations.Override(s.glow);
    }
}
