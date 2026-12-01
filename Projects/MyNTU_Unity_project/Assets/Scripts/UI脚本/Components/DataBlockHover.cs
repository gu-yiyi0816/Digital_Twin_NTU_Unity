using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public class DataBlockHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public Color baseColor = new Color(0.7f, 0.7f, 0.7f, 0.8f);
    public Color hoverColor = new Color(1f, 1f, 1f, 0.9f);
    public float tweenDuration = 0.15f;

    private Image img;

    void Awake()
    {
        img = GetComponent<Image>();
        if (img != null) img.color = baseColor;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (img == null) return;
        img.color = hoverColor;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (img == null) return;
        img.color = baseColor;
    }
}
