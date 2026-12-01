using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

/// <summary>
/// Mot item hien thi trong danh sach inventory phu kien.
/// Ho tro keo (drag) vao AttachmentSlotUI.
/// Neu tha ra ngoai slot -> loai bo va spawn pickup trong world.
/// </summary>
public class AttachmentItemUI : MonoBehaviour,
    IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
{
    [SerializeField] private Image icon;
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private TextMeshProUGUI slotTypeText;

    private AttachmentDefinition definition;
    private AttachmentUIManager uiManager;
    private Canvas rootCanvas;

    private RectTransform rectTransform;
    private CanvasGroup canvasGroup;
    private Vector3 originalPosition;
    private Transform originalParent;
    private bool consumed = false; // da duoc nhan vao slot

    public AttachmentDefinition Definition => definition;

    public void Init(AttachmentDefinition def, AttachmentUIManager manager, Canvas canvas)
    {
        definition = def;
        uiManager = manager;
        rootCanvas = canvas;

        rectTransform = GetComponent<RectTransform>();
        canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null) canvasGroup = gameObject.AddComponent<CanvasGroup>();

        if (icon != null)
        {
            icon.sprite = def.icon;
            icon.color = def.icon != null ? Color.white : new Color(0.5f, 0.8f, 1f, 0.9f);
        }
        if (nameText != null) nameText.text = def.displayName;
        if (slotTypeText != null) slotTypeText.text = def.slotType.ToString();
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        originalPosition = rectTransform.position;
        originalParent = rectTransform.parent;

        // Dua len tren cung de hien thi de nhin thay
        rectTransform.SetParent(rootCanvas.transform, true);
        rectTransform.SetAsLastSibling();

        canvasGroup.blocksRaycasts = false; // cho phep drop target nhan event
        canvasGroup.alpha = 0.75f;
    }

    public void OnDrag(PointerEventData eventData)
    {
        rectTransform.position = eventData.position;
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        canvasGroup.blocksRaycasts = true;
        canvasGroup.alpha = 1f;

        if (consumed)
        {
            // Da duoc nhan vao slot - ItemUI se bi xoa qua RefreshAll
            return;
        }

        // Kiem tra co tha vao slot khong
        // Neu eventData.pointerEnter la slot thi OnDrop cua slot da xu ly
        // Neu khong -> tha ra ngoai UI -> discard

        bool droppedOnSlot = eventData.pointerEnter != null &&
                             eventData.pointerEnter.GetComponentInParent<AttachmentSlotUI>() != null;

        if (!droppedOnSlot)
        {
            // Tha ra ngoai UI -> huy bo va spawn pickup
            DiscardToWorld();
        }
        else
        {
            // Dat lai vi tri neu slot da co (drop bi tu choi)
            if (rectTransform.parent == rootCanvas.transform)
            {
                rectTransform.SetParent(originalParent, true);
                rectTransform.position = originalPosition;
            }
        }
    }

    private void DiscardToWorld()
    {
        AttachmentInventory inv = AttachmentInventory.Instance;
        if (inv == null || definition == null) return;

        if (!inv.Remove(definition)) return;

        // Tim vi tri drop: truoc mat Camera
        Vector3 spawnPos = Vector3.zero;
        Camera cam = Camera.main;
        if (cam != null)
        {
            spawnPos = cam.transform.position + cam.transform.forward * 1.5f + Vector3.up * 0.1f;
        }

        SpawnPickupInWorld(spawnPos);
        uiManager?.RefreshAll();
    }

    private void SpawnPickupInWorld(Vector3 position)
    {
        // Tim prefab pickup da dang ky, hoac tao generic
        GameObject pickup = AttachmentPickupRegistry.CreatePickup(definition, position);
        if (pickup != null)
        {
            // Nem ra phia truoc
            Rigidbody rb = pickup.GetComponent<Rigidbody>();
            if (rb != null)
            {
                Camera cam = Camera.main;
                Vector3 dir = cam != null ? cam.transform.forward * 3f + cam.transform.up : Vector3.forward * 3f;
                rb.AddForce(dir, ForceMode.Impulse);
            }
        }
    }

    public void MarkConsumed()
    {
        consumed = true;
    }

    // Double-click -> go ra neu la slot item (khong dung o day, slot xu ly click phai)
    public void OnPointerClick(PointerEventData eventData)
    {
        // Click don vao inventory item: khong lam gi (chi drag)
    }
}
