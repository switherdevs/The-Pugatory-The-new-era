using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Giao dien "Munitions &amp; Attachments" - ban dieu khien phu kien cua khau vu khi dang cam.
///
/// Quy uoc quan trong:
///   - Mo/dong bang Legacy Input (mac dinh: Tab). Co the tat bang allowLegacyInput de test goi API truc tiep.
///   - TUYET DOI khong cham vao Cursor.lockState / Cursor.visible: moi thao tac dieu huong deu lam duoc
///     bang ban phim (Up/Down + Enter) nen khong can chiem cursor OS.
///   - Khi menu mo, AttachmentMenuGate.IsOpen = true de khoa ban / doi vu khi / aim cua cac script khac.
///   - Menu luon phan anh dung khau vu khi dang cam: doi sung -> tu bind lai va ve lai toan bo 5 slot.
/// </summary>
public class AttachmentMenuUI : MonoBehaviour
{
    [Serializable]
    public class AttachmentSlotRow
    {
        public RectTransform root;
        public CanvasGroup highlightGroup;
        public TextMeshProUGUI numeralText;
        public TextMeshProUGUI slotNameText;
        public TextMeshProUGUI moduleNameText;
        public TextMeshProUGUI patternCodeText;
        public TextMeshProUGUI loreText;
        public TextMeshProUGUI effectText;
        public TextMeshProUGUI stateText;
        public TextMeshProUGUI actionLabel;
        public Button actionButton;
        public Button dropButton;
        public TextMeshProUGUI dropLabel;
    }

    [Header("Input (Legacy Input Manager)")]
    [Tooltip("Phim mo/dong bang phu kien.")]
    [SerializeField] private KeyCode toggleKey = KeyCode.Tab;
    [SerializeField] private KeyCode closeKey = KeyCode.Escape;
    [SerializeField] private KeyCode previousKey = KeyCode.UpArrow;
    [SerializeField] private KeyCode nextKey = KeyCode.DownArrow;
    [SerializeField] private KeyCode confirmKey = KeyCode.Return;
    [SerializeField] private KeyCode confirmKeyAlt = KeyCode.KeypadEnter;
    [SerializeField] private KeyCode confirmKeyAlt2 = KeyCode.Space;

    [Tooltip("Tat de khoa input ban phim cua menu (dung cho test tu dong goi API).")]
    [SerializeField] private bool allowLegacyInput = true;

    [Header("Cursor")]
    [Tooltip("Khi menu mo: tam nha cursor OS de bam nut bang chuot, dong/thoat se phuc hoi nguyen trang. Tat de test khong dong vao cursor.")]
    [SerializeField] private bool releaseCursorWhileOpen = true;

    [Header("References")]
    [SerializeField] private WeaponSwitcher weaponSwitcher;
    [SerializeField] private GameObject menuRoot;
    [SerializeField] private CanvasGroup menuGroup;
    [SerializeField] private RectTransform panelTransform;
    [SerializeField] private TextMeshProUGUI weaponNameText;
    [SerializeField] private TextMeshProUGUI platformText;
    [SerializeField] private TextMeshProUGUI armoryStatusText;
    [SerializeField] private TextMeshProUGUI footerHintText;
    [SerializeField] private GameObject unarmedNotice;

    [Header("5 Slot Rows (thu tu = AttachmentSlot 0..4)")]
    [SerializeField] private List<AttachmentSlotRow> rows = new List<AttachmentSlotRow>();

    [Header("Animation")]
    [SerializeField] private float fadeSpeed = 14f;
    [SerializeField] private float slideOffset = 48f;

    private const string LabelSealed = "SEALED";
    private const string LabelRequisition = "REQUISITION";
    private const string LabelEquip = "EQUIP";
    private const string LabelUnequip = "UNEQUIP";
    private const string LabelDrop = "DROP";
    private const string LabelDropLocked = "UNEQUIP FIRST";

    private const string StateSealed = "NO MOUNT";
    private const string StateUnissued = "UNISSUED";
    private const string StateIssued = "ISSUED";
    private const string StateEngaged = "ENGAGED";

    private static readonly Color ColorGold = new Color(0.788f, 0.635f, 0.153f, 1f);
    private static readonly Color ColorGoldDim = new Color(0.788f, 0.635f, 0.153f, 0.45f);
    private static readonly Color ColorSteel = new Color(0.753f, 0.769f, 0.784f, 1f);
    private static readonly Color ColorMuted = new Color(0.42f, 0.42f, 0.44f, 1f);
    private static readonly Color ColorBlood = new Color(0.745f, 0.204f, 0.184f, 1f);

    private bool isOpen;
    private int selectedIndex = -1;
    private float currentAlpha;
    private float slideT;
    private Vector2 panelBasePosition;
    private bool hasPanelBase;
    private WeaponAttachmentManager boundManager;
    private readonly List<int> selectableRows = new List<int>(5);

    // Trang thai cursor truoc khi menu mo - de phuc hoi nguyen trang khi dong/thoat.
    private bool hasSavedCursorState;
    private CursorLockMode savedCursorLockState;
    private bool savedCursorVisible;

    public bool IsOpen => isOpen;
    public int SelectedIndex => selectedIndex;
    public WeaponAttachmentManager BoundManager => boundManager;

    private void Awake()
    {
        if (weaponSwitcher == null)
        {
            weaponSwitcher = GetComponentInParent<WeaponSwitcher>();
            if (weaponSwitcher == null) weaponSwitcher = FindFirstObjectByType<WeaponSwitcher>();
        }

        if (panelTransform != null)
        {
            panelBasePosition = panelTransform.anchoredPosition;
            hasPanelBase = true;
        }

        for (int i = 0; i < rows.Count; i++)
        {
            int captured = i;
            if (rows[i] != null && rows[i].actionButton != null)
            {
                rows[i].actionButton.onClick.RemoveAllListeners();
                rows[i].actionButton.onClick.AddListener(() => ActivateRow(captured));
            }
            if (rows[i] != null && rows[i].dropButton != null)
            {
                rows[i].dropButton.onClick.RemoveAllListeners();
                rows[i].dropButton.onClick.AddListener(() => DropRow(captured));
            }
        }

        SetVisible(false, immediate: true);
    }

    private void OnDisable()
    {
        // Neu object bi tat/destroy khi menu dang mo, phai nha khoa ngay de khong khoa cung vu khi.
        if (isOpen)
        {
            CloseMenu();
        }
    }

    private void OnDestroy()
    {
        UnbindManager();
        if (isOpen)
        {
            AttachmentMenuGate.SetOpen(false);
            isOpen = false;
        }
        // Luon phuc hoi cursor khi object bi huy, ke ca khi menu dang mo.
        ApplyCursorForMenu(false);
    }

    private void Update()
    {
        if (allowLegacyInput)
        {
            if (Input.GetKeyDown(toggleKey))
            {
                ToggleMenu();
            }
            else if (isOpen)
            {
                if (Input.GetKeyDown(closeKey))
                {
                    CloseMenu();
                    return;
                }
                if (Input.GetKeyDown(nextKey))
                {
                    SelectNext();
                }
                if (Input.GetKeyDown(previousKey))
                {
                    SelectPrevious();
                }
                if (Input.GetKeyDown(confirmKey) || Input.GetKeyDown(confirmKeyAlt) || Input.GetKeyDown(confirmKeyAlt2))
                {
                    ActivateSelected();
                }
            }
        }

        if (menuRoot != null && menuRoot.activeSelf)
        {
            Animate();
        }
    }

    // ---------------------------------------------------------------- Public API (testable)

    public void ToggleMenu()
    {
        if (isOpen) CloseMenu();
        else OpenMenu();
    }

    public void OpenMenu()
    {
        if (isOpen) return;

        isOpen = true;
        AttachmentMenuGate.SetOpen(true);
        ApplyCursorForMenu(true);
        SetVisible(true, immediate: false);
        BindCurrentWeapon();
        RefreshAll();
    }

    public void CloseMenu()
    {
        if (!isOpen) return;

        isOpen = false;
        AttachmentMenuGate.SetOpen(false);
        ApplyCursorForMenu(false);
        UnbindManager();
        SetVisible(false, immediate: false);
    }

    /// <summary>
    /// Menu mo: nha cursor de bam nut bang chuot. Menu dong: tra cursor ve dung trang thai truoc do.
    /// Co the tat hoan toan bang releaseCursorWhileOpen de test khong dong toi cursor he thong.
    /// </summary>
    private void ApplyCursorForMenu(bool opening)
    {
        if (!releaseCursorWhileOpen) return;

        if (opening)
        {
            if (!hasSavedCursorState)
            {
                savedCursorLockState = Cursor.lockState;
                savedCursorVisible = Cursor.visible;
                hasSavedCursorState = true;
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            return;
        }

        if (!hasSavedCursorState) return;

        Cursor.lockState = savedCursorLockState;
        Cursor.visible = savedCursorVisible;
        hasSavedCursorState = false;
    }

    /// <summary>Chon dong ke tiep trong so cac slot ho tro duoc.</summary>
    public void SelectNext()
    {
        if (selectableRows.Count == 0) return;
        int pos = selectableRows.IndexOf(selectedIndex);
        pos = (pos + 1) % selectableRows.Count;
        SetSelected(selectableRows[pos]);
    }

    public void SelectPrevious()
    {
        if (selectableRows.Count == 0) return;
        int pos = selectableRows.IndexOf(selectedIndex);
        if (pos < 0) pos = 0;
        pos = (pos - 1 + selectableRows.Count) % selectableRows.Count;
        SetSelected(selectableRows[pos]);
    }

    public void SetSelected(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= rows.Count) return;
        selectedIndex = rowIndex;
        RefreshSelectionVisuals();
    }

    public void ActivateSelected()
    {
        if (selectedIndex < 0)
        {
            if (selectableRows.Count > 0) SetSelected(selectableRows[0]);
            return;
        }
        ActivateRow(selectedIndex);
    }

    /// <summary>Thuc hien hanh dong cua mot dong: cap phat (neu cheat bat) -> gan -> go.</summary>
    public void ActivateRow(int rowIndex)
    {
        if (!isOpen) return;
        if (boundManager == null) return;
        if (rowIndex < 0 || rowIndex >= rows.Count) return;

        AttachmentSlot slot = (AttachmentSlot)rowIndex;
        if (!boundManager.IsSlotSupported(slot)) return;

        if (boundManager.IsSlotEquipped(slot))
        {
            boundManager.UnequipSlot(slot);
        }
        else
        {
            // EquipSlot tu cap phat on-demand khi cheat Vo Han Phu Kien dang bat;
            // nguoc lai chi gan duoc module da so huu (nhat tu the gioi).
            boundManager.EquipSlot(slot);
        }

        RefreshAll();
    }

    /// <summary>
    /// Vut phu kien khoi khau sung: CHI duoc phep khi da go (Unequip-before-Drop).
    /// Xoa quyen so huu va sinh vat pham phu kien trong the gioi de nhat lai.
    /// </summary>
    public void DropRow(int rowIndex)
    {
        if (!isOpen) return;
        if (boundManager == null) return;
        if (rowIndex < 0 || rowIndex >= rows.Count) return;

        AttachmentSlot slot = (AttachmentSlot)rowIndex;
        if (!boundManager.IsSlotSupported(slot)) return;
        if (!boundManager.IsSlotOwned(slot)) return;
        // Dang gan thi tuyet doi khong cho vut - phai UNEQUIP truoc.
        if (boundManager.IsSlotEquipped(slot)) return;

        WeaponAttachment droppedPrefab;
        if (!boundManager.TryDropSlot(slot, out droppedPrefab)) return;

        Vector3 dropPos = transform.position;
        Quaternion dropRot = Quaternion.identity;

        if (weaponSwitcher != null && weaponSwitcher.CurrentWeaponObject != null)
        {
            dropPos = weaponSwitcher.CurrentWeaponObject.transform.position + Vector3.up * 0.35f;
            dropRot = weaponSwitcher.CurrentWeaponObject.transform.rotation;
        }

        AttachmentPickup.SpawnWorldPickup(droppedPrefab, dropPos, dropRot);
        RefreshAll();
    }

    /// <summary>Cheat Vo Han Phu Kien co cho phep cap phat mien phi khong (de UI hien nhan REQUISITION).</summary>
    public bool IsInfiniteGrantActive => WeaponAttachmentManager.InfiniteGrantCheatActive;

    public void RefreshAll()
    {
        // Luon dong bo lai voi khau vu khi dang cam: doi sung trong luc menu mo (hoac qua API)
        // se lap tuc doi bang phu kien va nhan dang nen tang. BindCurrentWeapon tu bo qua neu
        // manager khong doi nen chi ton mot phep so sanh tham chieu.
        BindCurrentWeapon();

        RefreshHeader();
        RefreshRows();
        RefreshSelectionVisuals();
    }

    // ---------------------------------------------------------------- Binding

    private void BindCurrentWeapon()
    {
        WeaponAttachmentManager manager = ResolveCurrentManager();
        if (manager == boundManager)
        {
            return;
        }

        UnbindManager();
        boundManager = manager;
        if (boundManager != null)
        {
            boundManager.StateChanged += HandleManagerStateChanged;
        }
    }

    private WeaponAttachmentManager ResolveCurrentManager()
    {
        if (weaponSwitcher == null) return null;
        return weaponSwitcher.CurrentAttachmentManager;
    }

    private void UnbindManager()
    {
        if (boundManager != null)
        {
            boundManager.StateChanged -= HandleManagerStateChanged;
            boundManager = null;
        }
    }

    private void HandleManagerStateChanged(WeaponAttachmentManager manager)
    {
        if (!isOpen) return;
        RefreshAll();
    }

    // ---------------------------------------------------------------- Rendering

    private void RefreshHeader()
    {
        if (weaponNameText != null)
        {
            string weaponName = "UNARMED";
            if (weaponSwitcher != null && weaponSwitcher.CurrentWeaponObject != null)
            {
                weaponName = weaponSwitcher.CurrentWeaponObject.name.ToUpperInvariant();
            }
            weaponNameText.text = weaponName;
        }

        if (platformText != null)
        {
            WeaponPlatform platform = boundManager != null
                ? boundManager.Platform
                : WeaponPlatform.Unknown;
            platformText.text = AttachmentCompatibility.GetPlatformLabel(platform);
        }

        if (armoryStatusText != null)
        {
            if (boundManager == null)
            {
                armoryStatusText.text = "NO PATTERN BOUND";
            }
            else
            {
                int owned = 0;
                int engaged = 0;
                for (int i = 0; i < AttachmentSlotInfo.SlotCount; i++)
                {
                    AttachmentSlot slot = (AttachmentSlot)i;
                    if (boundManager.IsSlotOwned(slot)) owned++;
                    if (boundManager.IsSlotEquipped(slot)) engaged++;
                }
                armoryStatusText.text = engaged + " ENGAGED / " + owned + " ISSUED";
            }
        }

        if (unarmedNotice != null)
        {
            unarmedNotice.SetActive(boundManager == null);
        }
    }

    private void RefreshRows()
    {
        selectableRows.Clear();

        for (int i = 0; i < rows.Count; i++)
        {
            AttachmentSlotRow row = rows[i];
            if (row == null) continue;

            AttachmentSlot slot = (AttachmentSlot)i;
            bool supported = boundManager != null && boundManager.IsSlotSupported(slot);
            bool owned = supported && boundManager.IsSlotOwned(slot);
            bool equipped = supported && boundManager.IsSlotEquipped(slot);
            WeaponAttachment module = boundManager != null ? boundManager.GetDisplayedModule(slot) : null;

            if (row.numeralText != null)
            {
                row.numeralText.text = AttachmentSlotInfo.GetNumeral(slot);
            }

            if (row.slotNameText != null)
            {
                row.slotNameText.text = boundManager != null
                    ? boundManager.GetSlotLabel(slot)
                    : AttachmentSlotInfo.GetDisplayName(slot);
            }

            if (row.moduleNameText != null)
            {
                row.moduleNameText.text = module != null ? module.DisplayName : (supported ? "AWAITING ISSUE" : "—");
            }

            if (row.patternCodeText != null)
            {
                row.patternCodeText.text = module != null ? module.PatternCode : "—";
            }

            if (row.loreText != null)
            {
                row.loreText.text = module != null ? module.LoreLine : (supported ? "No module recorded in this pattern." : "Sealed by the Machine Cult.");
            }

            if (row.effectText != null)
            {
                row.effectText.text = module != null ? module.EffectSummary : string.Empty;
            }

            if (row.stateText != null)
            {
                row.stateText.text = !supported ? StateSealed
                    : equipped ? StateEngaged
                    : owned ? StateIssued
                    : StateUnissued;

                row.stateText.color = !supported ? ColorMuted
                    : equipped ? ColorGold
                    : owned ? ColorSteel
                    : ColorBlood;
            }

            if (row.actionLabel != null)
            {
                row.actionLabel.text = !supported ? LabelSealed
                    : equipped ? LabelUnequip
                    : owned ? LabelEquip
                    : LabelRequisition;

                row.actionLabel.color = !supported ? ColorMuted
                    : equipped ? ColorGold
                    : owned ? ColorSteel
                    : ColorGold;
            }

            if (row.actionButton != null)
            {
                row.actionButton.interactable = supported;
            }

            // DROP: chi bat khi da so huu va da go (Unequip-before-Drop).
            if (row.dropButton != null)
            {
                row.dropButton.interactable = supported && owned && !equipped;
                row.dropButton.gameObject.SetActive(supported);
            }

            if (row.dropLabel != null)
            {
                row.dropLabel.text = equipped ? LabelDropLocked : LabelDrop;
                row.dropLabel.color = (supported && owned && !equipped) ? ColorBlood : ColorMuted;
            }

            ApplyRowDimming(row, supported, owned, equipped);

            if (supported)
            {
                selectableRows.Add(i);
            }
        }

        if (selectableRows.Count == 0)
        {
            selectedIndex = -1;
        }
        else if (!selectableRows.Contains(selectedIndex))
        {
            selectedIndex = selectableRows[0];
        }
    }

    private static void ApplyRowDimming(AttachmentSlotRow row, bool supported, bool owned, bool equipped)
    {
        float rootAlpha = !supported ? 0.34f : owned ? 1f : 0.72f;
        CanvasGroup group = row.root != null ? row.root.GetComponent<CanvasGroup>() : null;
        if (group != null)
        {
            group.alpha = rootAlpha;
        }

        if (row.numeralText != null)
        {
            row.numeralText.color = equipped ? ColorGold : (owned ? ColorSteel : ColorMuted);
        }

        if (row.moduleNameText != null)
        {
            row.moduleNameText.color = equipped ? ColorGold : (owned ? ColorSteel : ColorMuted);
        }
    }

    private void RefreshSelectionVisuals()
    {
        for (int i = 0; i < rows.Count; i++)
        {
            AttachmentSlotRow row = rows[i];
            if (row == null || row.highlightGroup == null) continue;

            row.highlightGroup.alpha = i == selectedIndex ? 1f : 0f;
        }
    }

    // ---------------------------------------------------------------- Visibility / animation

    private void SetVisible(bool visible, bool immediate)
    {
        if (menuRoot != null)
        {
            menuRoot.SetActive(visible);
        }

        if (immediate)
        {
            currentAlpha = visible ? 1f : 0f;
            slideT = visible ? 1f : 0f;
            ApplyAlphaAndSlide();
        }
    }

    private void Animate()
    {
        float dt = Time.unscaledDeltaTime;
        float target = isOpen ? 1f : 0f;
        float step = fadeSpeed * dt;

        if (!Mathf.Approximately(currentAlpha, target))
        {
            currentAlpha = Mathf.MoveTowards(currentAlpha, target, step);
        }

        slideT = Mathf.MoveTowards(slideT, target, step * 1.6f);
        ApplyAlphaAndSlide();

        if (!isOpen && currentAlpha <= 0.001f && menuRoot != null && menuRoot.activeSelf)
        {
            menuRoot.SetActive(false);
        }
    }

    private void ApplyAlphaAndSlide()
    {
        if (menuGroup != null)
        {
            menuGroup.alpha = currentAlpha;
        }

        if (panelTransform != null && hasPanelBase)
        {
            float eased = slideT * slideT * (3f - 2f * slideT);
            panelTransform.anchoredPosition = panelBasePosition + new Vector2(0f, -slideOffset * (1f - eased));
        }
    }
}
