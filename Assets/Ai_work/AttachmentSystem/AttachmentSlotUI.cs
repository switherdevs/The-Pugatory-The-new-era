using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

/// <summary>
/// Mot o slot phu kien trong UI (Scope, Muzzle, Grip, Magazine).
/// Hien thi trang thai: trong / da cai. Ho tro drag-and-drop nhan phu kien.
/// </summary>
public class AttachmentSlotUI : MonoBehaviour, IDropHandler, IPointerClickHandler
{
    [Header("Slot nay dai dien cho slot nao")]
    [SerializeField] public AttachmentSlotType slotType;

    [Header("UI References")]
    [SerializeField] private Image slotIcon;
    [SerializeField] private TextMeshProUGUI slotLabel;
    [SerializeField] private TextMeshProUGUI attachmentNameText;
    [SerializeField] private Image emptyOverlay; // hien thi khi trong

    // Runtime
    private AttachmentDefinition installedDef;
    private WeaponAttachmentData targetWeapon;
    private AttachmentUIManager uiManager;

    public AttachmentDefinition InstalledDef => installedDef;

    public void Init(AttachmentSlotType type, WeaponAttachmentData weapon, AttachmentUIManager manager)
    {
        slotType = type;
        targetWeapon = weapon;
        uiManager = manager;

        if (slotLabel != null)
            slotLabel.text = type.ToString();

        Refresh();
    }

    public void Refresh()
    {
        if (targetWeapon == null) return;

        installedDef = targetWeapon.GetAttachment(slotType);
        bool hasAttachment = installedDef != null;

        if (slotIcon != null)
        {
            slotIcon.sprite = hasAttachment ? installedDef.icon : null;
            slotIcon.color = hasAttachment ? Color.white : new Color(1, 1, 1, 0.15f);
            slotIcon.enabled = hasAttachment && installedDef.icon != null;
        }

        if (attachmentNameText != null)
            attachmentNameText.text = hasAttachment ? installedDef.displayName : "(Trong)";

        if (emptyOverlay != null)
            emptyOverlay.gameObject.SetActive(!hasAttachment);
    }

    // Nhan drop tu AttachmentItemUI
    public void OnDrop(PointerEventData eventData)
    {
        AttachmentItemUI draggedItem = eventData.pointerDrag?.GetComponent<AttachmentItemUI>();
        if (draggedItem == null) return;

        AttachmentDefinition def = draggedItem.Definition;
        if (def == null) return;

        // Kiem tra tuong thich
        if (!def.IsCompatible(targetWeapon.WeaponCategory))
        {
            Debug.Log($"[SlotUI] {def.displayName} khong tuong thich voi {targetWeapon.WeaponCategory}");
            return;
        }

        if (def.slotType != slotType)
        {
            Debug.Log($"[SlotUI] {def.displayName} phai vao slot {def.slotType}, khong phai {slotType}");
            return;
        }

        // Neu slot da co, huy drop
        if (installedDef != null)
        {
            Debug.Log($"[SlotUI] Slot {slotType} da co {installedDef.displayName}. Go ra truoc.");
            return;
        }

        // Tru phu kien khoi inventory
        AttachmentInventory inv = AttachmentInventory.Instance;
        if (inv == null || !inv.Remove(def)) return;

        // Cai vao vu khi
        bool ok = targetWeapon.InstallAttachment(def);
        if (!ok)
        {
            // Hoan tra neu cai that bai
            inv.AddAttachment(def);
            return;
        }

        draggedItem.MarkConsumed();
        uiManager?.RefreshAll();
    }

    // Click vao slot da cai -> go ra
    public void OnPointerClick(PointerEventData eventData)
    {
        if (installedDef == null) return;
        if (eventData.button != PointerEventData.InputButton.Right) return;

        // Go phu kien -> tra ve inventory
        AttachmentDefinition removed = targetWeapon.RemoveAttachment(slotType);
        if (removed == null) return;

        AttachmentInventory inv = AttachmentInventory.Instance;
        if (inv != null) inv.AddAttachment(removed);

        uiManager?.RefreshAll();
    }
}
