using UnityEngine;
using UnityEngine.EventSystems;

/// The lists were set up with an input system that counts six for each click of the wheel. This one counts one, which hardly moved them.
public class Wheel : BaseInput
{
    const float PerClick = 6;

    public override Vector2 mouseScrollDelta => Input.mouseScrollDelta * PerClick;
    public override float mouseScrollDeltaPerTick => PerClick;

    /// The scene, and the event system with it, is made again when someone starts over.
    public static void Fit()
    {
        var module = EventSystem.current ? EventSystem.current.currentInputModule : null;
        if (module && !module.inputOverride) module.inputOverride = module.gameObject.AddComponent<Wheel>();
    }
}
