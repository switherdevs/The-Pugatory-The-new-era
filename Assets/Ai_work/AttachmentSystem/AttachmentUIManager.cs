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
        rootCanvas = GetComponentInParent<Canvas>();
        if (rootCanvas == null) rootCanvas = FindFirstObjectByType<Canvas>();

        if (weaponSwitcherRef == null)
            weaponSwitcherRef = FindFirstObjectByType<WeaponSwitcher>();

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

        if (weaponSwitcherRef == null) return;

        GameObject currentWeapon = weaponSwitcherRef.CurrentWeaponObject;
        if (currentWeapon != null)
            currentWeaponData = currentWeapon.GetComponentInChildren<WeaponAttachmentData>(true);

        // Cap nhat label ten vu khi
        if (weaponNameLabel != null)
            weaponNameLabel.text = currentWeaponData != null
                ? $"{currentWeaponData.WeaponCategory}"
                : "Khong co vu khi";

        bool weaponSupported = currentWeaponData != null &&
            (currentWeaponData.WeaponCategory == WeaponCategory.PrimaryWeapon ||
             currentWeaponData.WeaponCategory == WeaponCategory.SecondaryWeapon);

        if (noWeaponLabel != null)
            noWeaponLabel.gameObject.SetActive(!weaponSupported);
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
