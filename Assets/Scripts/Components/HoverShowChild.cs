using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// Something with more to say. Pointing at it shows the words on its child as a label. A finger taps for them, unless the tap already does something.
public class HoverShowChild : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    public GameObject childObject;

    private TMP_Text words;

    private void Awake()
    {
        if (childObject == null) return;
        words = childObject.GetComponentInChildren<TMP_Text>(true);
        childObject.SetActive(false);
    }

    private void Show(float seconds) => Layout.Instance?.Tips.Show(words != null ? words.text : "", (RectTransform)transform, this, seconds);

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!Web.Touch) Show(0f);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (!Web.Touch) Layout.Instance?.Tips.Hide(this);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (Web.Touch && !TryGetComponent(out Button _)) Show(4f);
    }

    private void OnDisable() => Layout.Instance?.Tips.Hide(this);
}
