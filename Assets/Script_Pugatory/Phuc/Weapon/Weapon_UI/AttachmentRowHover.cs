using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Hieu ung hover nhe cho tung dong phu kien: bat sang lop phu "highlight" (CanvasGroup)
/// va day nhe nut hanh dong. Khong doi layout, khong dung cursor OS.
/// </summary>
public class AttachmentRowHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private CanvasGroup highlightGroup;
    [SerializeField] private float fadeSpeed = 12f;
    [SerializeField] private RectTransform contentRoot;
    [SerializeField] private float hoverOffsetX = 8f;

    private bool isHovered;
    private float currentAlpha;
    private Vector2 baseContentPos;
    private bool hasBasePos;

    private void OnEnable()
    {
        isHovered = false;
        currentAlpha = 0f;
        if (highlightGroup != null)
        {
            highlightGroup.alpha = 0f;
        }
        if (contentRoot != null && !hasBasePos)
        {
            baseContentPos = contentRoot.anchoredPosition;
            hasBasePos = true;
        }
    }

    private void OnDisable()
    {
        isHovered = false;
        if (highlightGroup != null) highlightGroup.alpha = 0f;
        if (contentRoot != null && hasBasePos) contentRoot.anchoredPosition = baseContentPos;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        isHovered = true;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isHovered = false;
    }

    private void Update()
    {
        float target = isHovered ? 1f : 0f;
        if (!Mathf.Approximately(currentAlpha, target))
        {
            currentAlpha = Mathf.MoveTowards(currentAlpha, target, fadeSpeed * Time.unscaledDeltaTime);
            if (highlightGroup != null) highlightGroup.alpha = currentAlpha;
        }

        if (contentRoot != null && hasBasePos)
        {
            float eased = currentAlpha * currentAlpha * (3f - 2f * currentAlpha);
            Vector2 targetPos = baseContentPos + new Vector2(hoverOffsetX * eased, 0f);
            contentRoot.anchoredPosition = Vector2.Lerp(contentRoot.anchoredPosition, targetPos, 1f - Mathf.Exp(-fadeSpeed * Time.unscaledDeltaTime));
        }
    }
}
