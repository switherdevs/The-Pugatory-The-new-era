using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

/// <summary>
/// Quan ly toan bo UI phu kien vu khi.
/// - Nhan phim P de toggle panel.
/// - Tu dong phat hien vu khi dang cam va hien thi layout tuong ung (Rifle/Pistol).
/// - Hien thi slot da cai va inventory phu kien.
/// 
/// Setup:
/// 1. Dat component nay len mot GameObject trong Canvas (hoac tren Player).
/// 2. Gan weaponSwitcherRef vao WeaponSwitcher cua Player.
/// 3. Gan riflePanel va pistolPanel vao 2 Panel UI tuong ung.
/// 4. Moi Panel can cac AttachmentSlotUI va khu vuc inventory.
/// 5. Gan prefab AttachmentItemUI vao inventoryItemPrefab.
/// </summary>
public class AttachmentUIManager : MonoBehaviour
{
    [Header("Input - Phim bat/tat UI")]
    [Tooltip("Phim P bat/tat UI phu kien. Dung New Input System.")]
    [SerializeField] private InputActionReference toggleUIAction;

    [Header("References")]
    [SerializeField] private WeaponSwitcher weaponSwitcherRef;

    [Header("Root Panel UI (chua ca 2 layout)")]
    [SerializeField] private GameObject attachmentUIRoot;

    [Header("Panel Rifle (PrimaryWeapon - Index 0)")]
    [SerializeField] private GameObject riflePanel;
    [SerializeField] private AttachmentSlotUI rifleScopeSlot;
    [SerializeField] private AttachmentSlotUI rifleMuzzleSlot;
    [SerializeField] private AttachmentSlotUI rifleGripSlot;
    [SerializeField] private AttachmentSlotUI rifleMagazineSlot;

    [Header("Panel Pistol (SecondaryWeapon - Index 1)")]
    [SerializeField] private GameObject pistolPanel;
    [SerializeField] private AttachmentSlotUI pistolScopeSlot;
    [SerializeField] private AttachmentSlotUI pistolMuzzleSlot;
    [SerializeField] private AttachmentSlotUI pistolMagazineSlot;
    // Pistol khong co Grip slot

    [Header("Inventory Phu Kien")]
    [SerializeField] private Transform inventoryContainer; // ScrollView Content
    [SerializeField] private GameObject inventoryItemPrefab; // Prefab AttachmentItemUI

    [Header("Ten vu khi hien tai")]
    [SerializeField] private TextMeshProUGUI weaponNameLabel;

    [Header("Thong bao khi khong tuong thich")]
    [SerializeField] private TextMeshProUGUI noWeaponLabel; // Hien thi khi vu khi khong ho tro attachment

    // Runtime
    private bool uiVisible = false;
    private WeaponAttachmentData currentWeaponData;
    private Canvas rootCanvas;
    private List<GameObject> spawnedInventoryItems = new List<GameObject>();

    private InputAction runtimeToggleAction;

    private void Awake()
    {
        // Dedup: chi giu mot AttachmentUIManager hoat dong trong scene (tranh nhieu panel bat cung 1 phim P)
        var managers = FindObjectsByType<AttachmentUIManager>(FindObjectsSortMode.None);
        if (managers.Length > 1)
        {
            AttachmentUIManager keep = null;
            foreach (var m in managers)
                if (m != null && m.weaponSwitcherRef != null) { keep = m; break; }
            if (keep == null) keep = managers[0];
            foreach (var m in managers)
                if (m != keep && m != null) Destroy(m.gameObject);
            if (keep != this) return; // this bi huy
        }

        rootCanvas = GetComponentInParent<Canvas>();
        if (rootCanvas == null) rootCanvas = FindFirstObjectByType<Canvas>();

        if (weaponSwitcherRef == null)
        {
            weaponSwitcherRef = FindFirstObjectByType<WeaponSwitcher>();
            if (weaponSwitcherRef == null)
                Debug.LogError("[AttachmentUIManager] Khong tim thay WeaponSwitcher trong scene. UI se khong phat hien vu khi.");
        }

        // Tao runtime action neu khong co asset reference
        if (toggleUIAction == null || toggleUIAction.action == null)
        {
            runtimeToggleAction = new InputAction("ToggleAttachmentUI", InputActionType.Button, "<Keyboard>/p");
            runtimeToggleAction.Enable();
        }

        if (attachmentUIRoot != null)
            attachmentUIRoot.SetActive(false);
    }

    private void OnEnable()
    {
        if (toggleUIAction != null && toggleUIAction.action != null)
            toggleUIAction.action.Enable();
        runtimeToggleAction?.Enable();

        AttachmentInventory inv = AttachmentInventory.Instance;
        if (inv != null) inv.OnInventoryChanged += OnInventoryChanged;
    }

    private void OnDisable()
    {
        if (toggleUIAction != null && toggleUIAction.action != null)
            toggleUIAction.action.Disable();
        runtimeToggleAction?.Disable();

        AttachmentInventory inv = AttachmentInventory.Instance;
        if (inv != null) inv.OnInventoryChanged -= OnInventoryChanged;
    }

    private void OnDestroy()
    {
        runtimeToggleAction?.Dispose();
    }

    private void Update()
    {
        bool pressedToggle = false;
        if (toggleUIAction != null && toggleUIAction.action != null)
            pressedToggle = toggleUIAction.action.WasPressedThisFrame();
        else if (runtimeToggleAction != null)
            pressedToggle = runtimeToggleAction.WasPressedThisFrame();

        if (pressedToggle)
        {
            ToggleUI();
        }
    }

    private void ToggleUI()
    {
        uiVisible = !uiVisible;
        if (attachmentUIRoot != null)
            attachmentUIRoot.SetActive(uiVisible);

        if (uiVisible)
        {
            RefreshAll();
            // Hien/an con tro chuot
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void OnInventoryChanged()
    {
        if (uiVisible) RefreshInventoryUI();
    }

    /// Lam moi toan bo UI: slots + inventory
    public void RefreshAll()
    {
        RefreshWeaponData();
        RefreshSlots();
        RefreshInventoryUI();
    }

    private void RefreshWeaponData()
    {
        currentWeaponData = null;

        if (weaponSwitcherRef == null)
        {
            Debug.LogError("[AttachmentUIManager] weaponSwitcherRef chua gan. UI khong the phat hien vu hi"
                + "n tai. Hay gan WeaponSwitcher cua Player vao AttachmentUIManager.");
            if (weaponNameLabel != null) weaponNameLabel.text = "Chua gan WeaponSwitcher";
            if (noWeaponLabel != null) noWeaponLabel.gameObject.SetActive(true);
            return;
        }

        GameObject currentWeapon = weaponSwitcherRef.CurrentWeaponObject;
        if (currentWeapon == null)
        {
            if (weaponNameLabel != null) weaponNameLabel.text = "Chua trang bi vu khi";
            if (noWeaponLabel != null) noWeaponLabel.gameObject.SetActive(true);
            return;
        }

        currentWeaponData = currentWeapon.GetComponentInChildren<WeaponAttachmentData>(true);
        if (currentWeaponData == null)
        {
            Debug.LogWarning("[AttachmentUIManager] Vu khi '" + currentWeapon.name + "' khong co "
                + "WeaponAttachmentData. Hay chay Tools/AttachmentSystem/Persist Scene Setup hoac them "
                + "WeaponAttachmentData vao vu khi de phat hien slot phu kien.");
            if (weaponNameLabel != null) weaponNameLabel.text = currentWeapon.name + " (chua ho tro phu kien)";
            if (noWeaponLabel != null) noWeaponLabel.gameObject.SetActive(true);
            return;
        }
    }

    private void RefreshSlots()
    {
        bool isRifle = currentWeaponData != null &&
                       currentWeaponData.WeaponCategory == WeaponCategory.PrimaryWeapon;
        bool isPistol = currentWeaponData != null &&
                       currentWeaponData.WeaponCategory == WeaponCategory.SecondaryWeapon;

        // Hien thi panel phu hop
        if (riflePanel != null)  riflePanel.SetActive(isRifle);
        if (pistolPanel != null) pistolPanel.SetActive(isPistol);

        if (isRifle)
        {
            InitSlot(rifleScopeSlot,    AttachmentSlotType.Scope);
            InitSlot(rifleMuzzleSlot,   AttachmentSlotType.Muzzle);
            InitSlot(rifleGripSlot,     AttachmentSlotType.Grip);
            InitSlot(rifleMagazineSlot, AttachmentSlotType.Magazine);
        }
        else if (isPistol)
        {
            InitSlot(pistolScopeSlot,    AttachmentSlotType.Scope);
            InitSlot(pistolMuzzleSlot,   AttachmentSlotType.Muzzle);
            InitSlot(pistolMagazineSlot, AttachmentSlotType.Magazine);
        }
    }

    private void InitSlot(AttachmentSlotUI slotUI, AttachmentSlotType slotType)
    {
        if (slotUI == null) return;
        slotUI.Init(slotType, currentWeaponData, this);
    }

    private void RefreshInventoryUI()
    {
        if (inventoryContainer == null) return;

        // Huy het item cu
        foreach (var go in spawnedInventoryItems)
        {
            if (go != null) Destroy(go);
        }
        spawnedInventoryItems.Clear();

        AttachmentInventory inv = AttachmentInventory.Instance;
        if (inv == null || inventoryItemPrefab == null) return;

        for (int i = 0; i < inv.Count; i++)
        {
            AttachmentDefinition def = inv.Items[i];
            if (def == null) continue;

            GameObject itemGO = Instantiate(inventoryItemPrefab, inventoryContainer);
            AttachmentItemUI itemUI = itemGO.GetComponent<AttachmentItemUI>();
            if (itemUI != null)
            {
                Canvas canvas = rootCanvas;
                itemUI.Init(def, this, canvas);
            }
            spawnedInventoryItems.Add(itemGO);
        }
    }
}
