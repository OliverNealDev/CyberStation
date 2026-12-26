using UnityEngine;

public class MoveAndFade : MonoBehaviour
{
    public float verticalSpeed = 1f;
    public float fadeDuration = 1f;

    private CanvasRenderer canvasRenderer;
    private float alpha = 1f;

    void Awake()
    {
        canvasRenderer = GetComponent<CanvasRenderer>();
    }

    void Update()
    {
        transform.position += Vector3.up * verticalSpeed * Time.deltaTime;

        // Fading the renderer rather than the text's colour, which made all its letters again every frame.
        alpha -= Time.deltaTime / fadeDuration;
        canvasRenderer.SetAlpha(Mathf.Clamp01(alpha));

        if (alpha <= 0f)
        {
            Destroy(gameObject);
        }
    }
}
