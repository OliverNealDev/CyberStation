using System.Collections;
using UnityEngine;

/// Opens the game: the station is put in place behind the page's picture, then shown. It goes on living while it waits for the player.
public class Station : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Begin()
    {
        Web.Wait(false);
        var g = new GameObject("Station");
        DontDestroyOnLoad(g);
        g.AddComponent<Station>();
    }

    IEnumerator Start()
    {
        while (!SaveManager.IsStationReady) yield return null;

        // Half a second for machines to take their place on the map.
        for (float t = 0; t < .6f; t += Mathf.Min(Time.deltaTime, .1f)) yield return null;
        yield return null;
        Web.Ready();
    }

    /// The first thing the player does, whatever it is. Escape isn't: it closes the game.
    void Update()
    {
        Wheel.Fit();
        if (Web.Waiting && (Mathf.Abs(Input.mouseScrollDelta.y) > .01f || Input.anyKeyDown && !Input.GetKeyDown(KeyCode.Escape))) Web.Go();
    }
}
