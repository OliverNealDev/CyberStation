using UnityEngine;

/// The page keeps three buttons in the top right corner. On most screens the settings button would be under them, so there it stands just
/// clear, to their left. Where the bar is lower than they are, it stays where it was.
public class Corner : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Begin()
    {
        var g = new GameObject("Corner");
        DontDestroyOnLoad(g);
        g.AddComponent<Corner>();
    }

    RectTransform button;
    Vector2 home;
    float ask;

    void LateUpdate()
    {
        if (!button)
        {
            if (!UIController.Instance || !UIController.Instance.settingsButton) return;
            button = (RectTransform)UIController.Instance.settingsButton.transform;
            home = button.anchoredPosition;
            ask = 0;
        }
        if (Time.unscaledTime < ask) return;
        ask = Time.unscaledTime + .25f;      // asking the page takes time, and it only matters when the window changes

        var tools = Web.Tools;
        float unit = button.lossyScale.x;
        button.anchoredPosition = home;
        var at = button.TransformPoint(button.rect.center);
        var half = button.rect.size * unit / 2;
        float over = at.x + half.x - (Screen.width - tools.x);
        if (tools.x > 0 && over > 0 && at.y + half.y > Screen.height - tools.y) button.anchoredPosition = home + Vector2.left * (over / unit + 8);
    }
}
