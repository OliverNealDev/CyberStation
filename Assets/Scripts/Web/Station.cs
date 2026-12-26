using System.Collections;
using UnityEngine;

/// Opens the game: the station is put in place and set going behind the page's picture, then shown. It goes on living while it waits for
/// the player, so what the film was showing doesn't stop when it becomes the game.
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

        // Half a second for people to set off and for machines to take their place on the map.
        for (float t = 0; t < .6f; t += Mathf.Min(Time.deltaTime, .1f)) yield return null;
        yield return null;
        Web.Ready();
        gameObject.AddComponent<Sharpness>();
    }
}
