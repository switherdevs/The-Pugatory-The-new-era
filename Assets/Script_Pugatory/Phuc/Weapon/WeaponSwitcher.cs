using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Quan ly doi vu khi, nhat/vut vu khi vao GameObject Holder, tu chuyen ve index 0 khi het luu dan
public class WeaponSwitcher : MonoBehaviour
{
    public const int MaxWeaponSlots = 6; // 0: Chinh, 1: Phu, 2: Can chien, 3: Luu dan, 4: Ho tro, 5 (Phim 6): Khien

    [Header("Weapon Settings (6 Index Co Dinh: 0..5)")]
    [Tooltip("Mang 6 o: [0] Vu khi chinh, [1] Vu khi phu, [2] Can chien, [3] Luu dan, [4] Thiet bi ho tro, [5] Khien (Phim 6).")]
    [SerializeField] private GameObject[] weapons = new GameObject[MaxWeaponSlots];

    [Tooltip("GameObject Holder chua vu khi khi nhat/cam tren tay (neu de trong se tu lay chinh GameObject nay).")]
    [SerializeField] private Transform weaponHolder;

    [Header("Input Action")]
    [Tooltip("Keo InputAction loai Vector2 (hoac Mouse Scroll) tu Input Actions Asset vao day.")]
    [SerializeField] private InputActionReference scrollAction;

    [Tooltip("Phim nhat vu khi bang New Input System (de trong se tu dung phim E).")]
    [SerializeField] private InputActionReference pickupWeaponAction;

    [Tooltip("Phim vut vu khi dang cam bang New Input System (de trong se tu dung phim G).")]
    [SerializeField] private InputActionReference dropWeaponAction;

    [Header("Pickup & Drop Settings")]
    [SerializeField] private float pickupRange = 3.5f;
    [SerializeField] private LayerMask pickupLayerMask = ~0;

    [Tooltip("Layer mask dung cho raycast uu tien nhat phu kien (de trong = ~0, quet moi layer).")]
    [SerializeField] private LayerMask attachmentPickupLayerMask = ~0;

    [Tooltip("Ban kinh tim phu kien roi tren mat dat khi raycast khong trung (uu tien raycast truoc).")]
    [SerializeField] private float attachmentPickupRadius = 3f;
    [SerializeField] private Vector3 defaultEquippedLocalPosition = Vector3.zero;
    [SerializeField] private Vector3 defaultEquippedLocalEuler = Vector3.zero;
    [SerializeField] private float dropForwardForce = 4.5f;
    [SerializeField] private float dropUpwardForce = 2.0f;

    [Tooltip("Bat/tat co che khoa tam thoi cho phep nhat lai sau khi bo luu dan ra ngoai.")]
    [SerializeField] private bool khoaTamThoiChoNhatLaiSauKhiBo = true;

    [Tooltip("Thoi gian ngan (giay) sau khi bo luu dan ra ngoai truoc khi cho phep nhat lai de tranh bi nhat ngay luc vua vut.")]
    [SerializeField] private float thoiGianChoNhatLaiSauKhiBo = 0.65f;

    [Header("=== 1. HOLSTER SETTINGS (CAT VU KHI) ===")]
    [Tooltip("Do dich chuyen vi tri Y khi cat sung (Nhap so am tuy y, vi du: -0.4).")]
    [SerializeField] private float holsterOffsetY = -0.4f;

    [Tooltip("Goc nghieng Z khi cat sung (Vi du: 30 do).")]
    [SerializeField] private float holsterOffsetZ = 30f;

    [Tooltip("Thoi gian thuc hien cat sung (giay).")]
    [SerializeField] private float holsterDuration = 0.2f;

    [Header("=== 2. EQUIP SETTINGS (RUT VU KHI) ===")]
    [Tooltip("Do dich chuyen vi tri Y khi rut sung tu duoi len (Nhap so am tuy y, vi du: -0.4).")]
    [SerializeField] private float equipOffsetY = -0.4f;

    [Tooltip("Goc nghieng Z khi bat dau rut sung (Vi du: -30 do).")]
    [SerializeField] private float equipOffsetZ = -30f;

    [Tooltip("Thoi gian thuc hien rut sung (giay).")]
    [SerializeField] private float equipDuration = 0.2f;

    private int currentWeaponIndex = 0;

    private WeaponSystem[] weaponSystems;
    private SemiAutoWeapon[] semiAutoWeapons;
    private SniperWeapon[] sniperWeapons;
    private MeleeWeapon[] meleeWeapons;
    private GrenadeWeapon[] grenadeWeapons;
    private PlayerShield[] shieldWeapons;

    private Vector3[] originalLocalPositions;
    private Quaternion[] originalLocalRotations;
    private Vector3[] originalLocalScales;
    private Coroutine switchCoroutine;
    private bool isSwitchesInProgress = false;

    private readonly Dictionary<GameObject, float> danhSachLuuDanTamThoiKhoaNhat = new Dictionary<GameObject, float>();
    private readonly HashSet<GameObject> droppedWeaponInstances = new HashSet<GameObject>();

    private InputAction runtimePickupAction;
    private InputAction runtimeDropAction;

    private InputAction ActivePickupAction =>
        pickupWeaponAction != null && pickupWeaponAction.action != null ? pickupWeaponAction.action : runtimePickupAction;

    private InputAction ActiveDropAction =>
        dropWeaponAction != null && dropWeaponAction.action != null ? dropWeaponAction.action : runtimeDropAction;

    public Transform HolderTransform => weaponHolder != null ? weaponHolder : transform;
    public int CurrentWeaponIndex => currentWeaponIndex;
    public bool IsSwitchingWeapon => isSwitchesInProgress;
    public GameObject CurrentWeaponObject => (weapons != null && currentWeaponIndex >= 0 && currentWeaponIndex < weapons.Length) ? weapons[currentWeaponIndex] : null;
    public bool IsCurrentWeaponHeld => IsWeaponHeld(CurrentWeaponObject);
    public bool IsCurrentWeaponDropped => IsWeaponDropped(CurrentWeaponObject);

    public WeaponSystem CurrentWeaponSystem => (weaponSystems != null && currentWeaponIndex >= 0 && currentWeaponIndex < weaponSystems.Length) ? weaponSystems[currentWeaponIndex] : null;
    public SemiAutoWeapon CurrentSemiAutoWeapon => (semiAutoWeapons != null && currentWeaponIndex >= 0 && currentWeaponIndex < semiAutoWeapons.Length) ? semiAutoWeapons[currentWeaponIndex] : null;
    public SniperWeapon CurrentSniperWeapon => (sniperWeapons != null && currentWeaponIndex >= 0 && currentWeaponIndex < sniperWeapons.Length) ? sniperWeapons[currentWeaponIndex] : null;
    public MeleeWeapon CurrentMeleeWeapon => (meleeWeapons != null && currentWeaponIndex >= 0 && currentWeaponIndex < meleeWeapons.Length) ? meleeWeapons[currentWeaponIndex] : null;
    public GrenadeWeapon CurrentGrenadeWeapon => (grenadeWeapons != null && currentWeaponIndex >= 0 && currentWeaponIndex < grenadeWeapons.Length) ? grenadeWeapons[currentWeaponIndex] : null;
    public PlayerShield CurrentShieldWeapon => (shieldWeapons != null && currentWeaponIndex >= 0 && currentWeaponIndex < shieldWeapons.Length) ? shieldWeapons[currentWeaponIndex] : null;

    /// <summary>Bang phu kien cua khau vu khi dang cam (null neu khau nay khong ho tro phu kien).</summary>
    public WeaponAttachmentManager CurrentAttachmentManager
    {
        get
        {
            GameObject current = CurrentWeaponObject;
            return current != null ? current.GetComponentInChildren<WeaponAttachmentManager>(true) : null;
        }
    }

    public GrenadeWeapon EquippedGrenadeSlot => (grenadeWeapons != null && grenadeWeapons.Length > (int)WeaponCategory.Grenade)
        ? grenadeWeapons[(int)WeaponCategory.Grenade]
        : null;

    public string CurrentWeaponName
    {
        get
        {
            if (weapons != null && currentWeaponIndex >= 0 && currentWeaponIndex < weapons.Length && weapons[currentWeaponIndex] != null)
            {
                return weapons[currentWeaponIndex].name;
            }
            return "UNARMED";
        }
    }

    private static void SetKinematicSafe(Rigidbody rb, bool kinematic, bool useGravity = false, RigidbodyInterpolation interp = RigidbodyInterpolation.None)
    {
        if (rb == null) return;

        if (!rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        rb.isKinematic = kinematic;
        rb.useGravity = useGravity;
        rb.interpolation = interp;
    }

    private static void SanitizeKinematicRigidbodies(GameObject rootObj)
    {
        if (rootObj == null) return;

        Rigidbody[] rbs = rootObj.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < rbs.Length; i++)
        {
            SetKinematicSafe(rbs[i], kinematic: true, useGravity: false, interp: RigidbodyInterpolation.None);
        }
    }

    private static void DestroySafe(Object obj)
    {
        if (obj == null) return;

        if (Application.isPlaying)
        {
            Destroy(obj);
        }
        else
        {
            DestroyImmediate(obj);
        }
    }

    private static void SanitizeCollidersForDrop(GameObject weaponToDrop)
    {
        if (weaponToDrop == null) return;

        Collider[] cols = weaponToDrop.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
        {
            Collider col = cols[i];
            if (col == null) continue;

            // Phu kien dang gan tren sung: giu collider o trang thai TAT (khong xoa component).
            if (col.GetComponentInParent<WeaponAttachment>() != null)
            {
                col.enabled = false;
                continue;
            }

            // MeshCollider concave (ProBuilder) khong hop le voi Rigidbody dong -> chuyen sang convex.
            // Khong bao gio Destroy component; neu mesh khong convex hoa duoc thi tat collider do.
            MeshCollider meshCol = col as MeshCollider;
            if (meshCol != null && !meshCol.convex)
            {
                if (meshCol.sharedMesh != null)
                {
                    meshCol.convex = true;
                }
                else
                {
                    meshCol.enabled = false;
                    continue;
                }
            }

            col.enabled = true;
        }
    }

    private static void SetWeaponComponentsActive(GameObject weaponObj, bool active)
    {
        if (weaponObj == null) return;

        foreach (WeaponSystem comp in weaponObj.GetComponentsInChildren<WeaponSystem>(true))
        {
            if (comp != null) comp.enabled = active;
        }
        foreach (SemiAutoWeapon comp in weaponObj.GetComponentsInChildren<SemiAutoWeapon>(true))
        {
            if (comp != null) comp.enabled = active;
        }
        foreach (SniperWeapon comp in weaponObj.GetComponentsInChildren<SniperWeapon>(true))
        {
            if (comp != null) comp.enabled = active;
        }
        foreach (MeleeWeapon comp in weaponObj.GetComponentsInChildren<MeleeWeapon>(true))
        {
            if (comp != null) comp.enabled = active;
        }
        foreach (GrenadeWeapon comp in weaponObj.GetComponentsInChildren<GrenadeWeapon>(true))
        {
            if (comp != null) comp.enabled = active;
        }
        foreach (PlayerShield comp in weaponObj.GetComponentsInChildren<PlayerShield>(true))
        {
            if (comp != null) comp.enabled = active || comp.IsLocked;
        }
    }

    private void DongBoKhienTaiSlot(int index, bool equipped)
    {
        int shieldSlot = (int)WeaponCategory.Shield;
        if (index != shieldSlot || shieldWeapons == null || shieldSlot >= shieldWeapons.Length) return;

        PlayerShield shield = shieldWeapons[shieldSlot];
        if (shield == null) return;

        shield.SetEquipped(equipped && !shield.IsLocked, HolderTransform);
        DongBoVuKhiPhuVaCanChienSongSong(equipped && !shield.IsLocked);
    }

    private void DongBoVuKhiPhuVaCanChienSongSong(bool enableSidearms)
    {
        int secondarySlot = (int)WeaponCategory.SecondaryWeapon;
        int meleeSlot = (int)WeaponCategory.MeleeWeapon;

        if (enableSidearms)
        {
            if (secondarySlot < MaxWeaponSlots && weapons[secondarySlot] != null)
            {
                weapons[secondarySlot].SetActive(true);
                SetWeaponComponentsActive(weapons[secondarySlot], true);
            }
            if (meleeSlot < MaxWeaponSlots && weapons[meleeSlot] != null)
            {
                weapons[meleeSlot].SetActive(true);
                SetWeaponComponentsActive(weapons[meleeSlot], true);
            }
        }
        else
        {
            if (secondarySlot < MaxWeaponSlots && weapons[secondarySlot] != null && currentWeaponIndex != secondarySlot)
            {
                SetWeaponComponentsActive(weapons[secondarySlot], false);
                weapons[secondarySlot].SetActive(false);
            }
            if (meleeSlot < MaxWeaponSlots && weapons[meleeSlot] != null && currentWeaponIndex != meleeSlot)
            {
                SetWeaponComponentsActive(weapons[meleeSlot], false);
                weapons[meleeSlot].SetActive(false);
            }
        }
    }

    public void XuLyKhiKhienQuaTai()
    {
        int shieldSlot = (int)WeaponCategory.Shield;
        if (weapons != null && shieldSlot >= 0 && shieldSlot < MaxWeaponSlots && weapons[shieldSlot] != null)
        {
            PlayerShield shield = shieldWeapons != null && shieldSlot < shieldWeapons.Length
                ? shieldWeapons[shieldSlot]
                : weapons[shieldSlot].GetComponentInChildren<PlayerShield>(true);

            if (shield != null)
            {
                shield.SetEquipped(false, HolderTransform);
            }

            SetWeaponComponentsActive(weapons[shieldSlot], false);
            weapons[shieldSlot].SetActive(false);
        }

        DongBoVuKhiPhuVaCanChienSongSong(false);

        if (switchCoroutine != null)
        {
            StopCoroutine(switchCoroutine);
            switchCoroutine = null;
            isSwitchesInProgress = false;
        }

        int fallbackIndex = -1;
        if (CoTheChonSlot((int)WeaponCategory.SecondaryWeapon))
        {
            fallbackIndex = (int)WeaponCategory.SecondaryWeapon;
        }
        else if (CoTheChonSlot((int)WeaponCategory.MeleeWeapon))
        {
            fallbackIndex = (int)WeaponCategory.MeleeWeapon;
        }
        else if (CoTheChonSlot(0))
        {
            fallbackIndex = 0;
        }
        else
        {
            fallbackIndex = FindFirstValidWeaponIndex(0);
        }

        if (fallbackIndex >= 0 && weapons[fallbackIndex] != null)
        {
            currentWeaponIndex = fallbackIndex;
            weapons[fallbackIndex].SetActive(true);
            SetWeaponComponentsActive(weapons[fallbackIndex], true);
            weapons[fallbackIndex].transform.localPosition = originalLocalPositions[fallbackIndex];
            weapons[fallbackIndex].transform.localRotation = originalLocalRotations[fallbackIndex];
            DongBoLuuDanTaiSlot(fallbackIndex);
        }
        else
        {
            currentWeaponIndex = 0;
        }
    }

    public WeaponHoldState GetWeaponHoldState(GameObject weaponObj)
    {
        if (weaponObj == null) return WeaponHoldState.Unassigned;

        bool inOwnedSlot = IsAlreadyOwned(weaponObj);
        bool underHolder = weaponObj.transform.IsChildOf(HolderTransform);
        bool markedDropped = droppedWeaponInstances.Contains(weaponObj);

        if (inOwnedSlot && underHolder && !markedDropped)
        {
            return WeaponHoldState.Held;
        }

        WeaponClassifier classifier = weaponObj.GetComponent<WeaponClassifier>();
        if (classifier == null)
        {
            classifier = weaponObj.GetComponentInChildren<WeaponClassifier>(true);
        }

        if (markedDropped || !underHolder || (classifier != null && !classifier.IsHeldByPlayer))
        {
            return WeaponHoldState.Dropped;
        }

        return WeaponHoldState.Held;
    }

    public bool IsWeaponHeld(GameObject weaponObj)
    {
        return GetWeaponHoldState(weaponObj) == WeaponHoldState.Held;
    }

    public bool IsWeaponDropped(GameObject weaponObj)
    {
        return GetWeaponHoldState(weaponObj) == WeaponHoldState.Dropped;
    }

    private void OnValidate()
    {
        if (weapons == null || weapons.Length != MaxWeaponSlots)
        {
            GameObject[] resized = new GameObject[MaxWeaponSlots];
            if (weapons != null)
            {
                int count = Mathf.Min(weapons.Length, MaxWeaponSlots);
                for (int i = 0; i < count; i++)
                {
                    resized[i] = weapons[i];
                }
            }
            weapons = resized;
        }
    }

    private void Awake()
    {
        OnValidate();

        if (weaponHolder == null)
        {
            weaponHolder = transform;
        }

        if (pickupWeaponAction == null)
        {
            runtimePickupAction = new InputAction("PickupWeapon", InputActionType.Button, "<Keyboard>/e");
        }

        if (dropWeaponAction == null)
        {
            runtimeDropAction = new InputAction("DropWeapon", InputActionType.Button, "<Keyboard>/g");
        }
    }

    private void OnEnable()
    {
        if (scrollAction != null && scrollAction.action != null) scrollAction.action.Enable();
        ActivePickupAction?.Enable();
        ActiveDropAction?.Enable();
    }

    private void OnDisable()
    {
        if (scrollAction != null && scrollAction.action != null) scrollAction.action.Disable();
        ActivePickupAction?.Disable();
        ActiveDropAction?.Disable();
    }

    private void OnDestroy()
    {
        if (pickupWeaponAction == null && runtimePickupAction != null) runtimePickupAction.Dispose();
        if (dropWeaponAction == null && runtimeDropAction != null) runtimeDropAction.Dispose();
    }

    private void DongBoLuuDanTaiSlot(int index)
    {
        if (grenadeWeapons != null && index >= 0 && index < grenadeWeapons.Length && grenadeWeapons[index] != null)
        {
            SanitizeKinematicRigidbodies(grenadeWeapons[index].gameObject);
            grenadeWeapons[index].DongBoKhiKichHoatCamTrenTay();
            SanitizeKinematicRigidbodies(grenadeWeapons[index].gameObject);
        }
    }

    private void Start()
    {
        ArrangeWeaponsIntoClassifiedSlots();
        GanCacVuKhiBanDauVaoHolder();
        RebuildWeaponCaches(initialSetup: true);

        int firstIdx = FindFirstValidWeaponIndex(0);
        currentWeaponIndex = firstIdx >= 0 ? firstIdx : 0;

        for (int i = 0; i < MaxWeaponSlots; i++)
        {
            if (weapons[i] != null && i != firstIdx)
            {
                SetWeaponComponentsActive(weapons[i], false);
            }
        }

        if (firstIdx >= 0 && weapons[firstIdx] != null && CoTheChonSlot(firstIdx))
        {
            weapons[firstIdx].SetActive(true);
            SetWeaponComponentsActive(weapons[firstIdx], true);
            DongBoLuuDanTaiSlot(firstIdx);
            DongBoKhienTaiSlot(firstIdx, true);
            switchCoroutine = StartCoroutine(PlayEquipAnimation(
                weapons[firstIdx].transform,
                originalLocalPositions[firstIdx],
                originalLocalRotations[firstIdx]
            ));
        }
    }

    public bool CoTheChonSlot(int index)
    {
        if (weapons == null || index < 0 || index >= MaxWeaponSlots) return false;
        if (weapons[index] == null) return false;
        if (!weapons[index].transform.IsChildOf(HolderTransform)) return false;

        if (index == (int)WeaponCategory.Shield && shieldWeapons != null && index < shieldWeapons.Length && shieldWeapons[index] != null)
        {
            return !shieldWeapons[index].IsLocked;
        }

        if (grenadeWeapons != null && index < grenadeWeapons.Length && grenadeWeapons[index] != null)
        {
            return grenadeWeapons[index].ConLuuDan;
        }

        return true;
    }

    public void XuLyKhiHetLuuDanChuyenVeIndex0()
    {
        int slotLuuDan = (int)WeaponCategory.Grenade;
        if (weapons != null && slotLuuDan >= 0 && slotLuuDan < MaxWeaponSlots && weapons[slotLuuDan] != null)
        {
            SetWeaponComponentsActive(weapons[slotLuuDan], false);
            weapons[slotLuuDan].SetActive(false);
        }

        if (switchCoroutine != null)
        {
            StopCoroutine(switchCoroutine);
            switchCoroutine = null;
            isSwitchesInProgress = false;
        }

        int targetIndex = CoTheChonSlot(0) ? 0 : FindFirstValidWeaponIndex(0);
        if (targetIndex >= 0 && weapons[targetIndex] != null)
        {
            currentWeaponIndex = targetIndex;
            weapons[targetIndex].SetActive(true);
            SetWeaponComponentsActive(weapons[targetIndex], true);
            DongBoLuuDanTaiSlot(targetIndex);
            DongBoKhienTaiSlot(targetIndex, true);
            switchCoroutine = StartCoroutine(PlayEquipAnimation(
                weapons[targetIndex].transform,
                originalLocalPositions[targetIndex],
                originalLocalRotations[targetIndex]
            ));
        }
        else
        {
            currentWeaponIndex = 0;
        }
    }

    private void ArrangeWeaponsIntoClassifiedSlots()
    {
        GameObject[] arranged = new GameObject[MaxWeaponSlots];
        int grenadeSlot = (int)WeaponCategory.Grenade;
        int shieldSlot = (int)WeaponCategory.Shield;

        for (int i = 0; i < MaxWeaponSlots; i++)
        {
            GameObject w = weapons[i];
            if (w == null) continue;

            int classifiedIndex = Mathf.Clamp(WeaponClassifier.GetWeaponSlotIndex(w), 0, MaxWeaponSlots - 1);

            if (classifiedIndex == grenadeSlot)
            {
                if (arranged[grenadeSlot] == null)
                {
                    arranged[grenadeSlot] = w;
                }
                else
                {
                    SetWeaponComponentsActive(w, false);
                    w.SetActive(false);
                }
                continue;
            }

            if (classifiedIndex == shieldSlot)
            {
                if (arranged[shieldSlot] == null)
                {
                    arranged[shieldSlot] = w;
                }
                else
                {
                    SetWeaponComponentsActive(w, false);
                    w.SetActive(false);
                }
                continue;
            }

            if (arranged[classifiedIndex] == null)
            {
                arranged[classifiedIndex] = w;
            }
            else if (arranged[i] == null)
            {
                arranged[i] = w;
            }
        }

        weapons = arranged;
    }

    private void GanCacVuKhiBanDauVaoHolder()
    {
        Transform holder = HolderTransform;
        for (int i = 0; i < MaxWeaponSlots; i++)
        {
            GameObject w = weapons[i];
            if (w == null) continue;

            droppedWeaponInstances.Remove(w);

            if (w.transform.parent != holder)
            {
                w.transform.SetParent(holder, false);
                w.transform.localPosition = defaultEquippedLocalPosition;
                w.transform.localRotation = Quaternion.Euler(defaultEquippedLocalEuler);
            }

            SanitizeKinematicRigidbodies(w);

            PlayerShield shieldComp = w.GetComponentInChildren<PlayerShield>(true);
            if (shieldComp != null)
            {
                shieldComp.ApplyLeftOffsetTransform();
            }

            GrenadeWeapon grenadeComp = w.GetComponentInChildren<GrenadeWeapon>(true);
            if (grenadeComp != null)
            {
                grenadeComp.DongBoTrangThaiSauKhiGanHolder(defaultEquippedLocalPosition, Quaternion.Euler(defaultEquippedLocalEuler));
                SanitizeKinematicRigidbodies(w);
            }

            WeaponClassifier.RefreshWeaponVisualState(w, forceHeldState: true);

            if (grenadeComp != null)
            {
                grenadeComp.ApDungLayerKhiDaNhat();
                SanitizeKinematicRigidbodies(w);
            }
        }
    }

    private void Update()
    {
        DonDepDanhSachKhoaNhatTamThoi();
        droppedWeaponInstances.RemoveWhere(item => item == null);

        if (isSwitchesInProgress) return;

        // Menu phu kien dang mo: khoa hoan toan doi/nhat/vut vu khi.
        if (AttachmentMenuGate.IsOpen) return;

        if (ActivePickupAction != null && ActivePickupAction.WasPressedThisFrame())
        {
            // Uu tien: raycast tim phu kien hop le trong ban kinh truoc.
            if (TryPickupAttachmentByRaycast()) return;
            TryPickupNearbyWeapon();
            return;
        }

        if (ActiveDropAction != null && ActiveDropAction.WasPressedThisFrame())
        {
            TryDropCurrentWeapon();
            return;
        }

        if (weapons == null || weapons.Length == 0) return;

        int numberKeyIndex = GetNumberKeyWeaponIndex();
        if (numberKeyIndex >= 0 && numberKeyIndex < weapons.Length)
        {
            StartSwitchToWeapon(numberKeyIndex);
            return;
        }

        float scrollValue = 0f;
        if (scrollAction != null && scrollAction.action != null)
        {
            Vector2 scrollInput = scrollAction.action.ReadValue<Vector2>();
            scrollValue = scrollInput.y;
        }
        else if (Mouse.current != null)
        {
            scrollValue = Mouse.current.scroll.ReadValue().y;
        }

        if (Mathf.Abs(scrollValue) > 0.01f)
        {
            int nextIndex = GetNextValidWeaponIndex(currentWeaponIndex, scrollValue > 0f ? -1 : 1);
            if (nextIndex >= 0)
            {
                StartSwitchToWeapon(nextIndex);
            }
        }
    }

    private void DonDepDanhSachKhoaNhatTamThoi()
    {
        if (danhSachLuuDanTamThoiKhoaNhat.Count == 0) return;

        List<GameObject> canXoa = null;
        foreach (KeyValuePair<GameObject, float> item in danhSachLuuDanTamThoiKhoaNhat)
        {
            if (item.Key == null || Time.time >= item.Value)
            {
                if (canXoa == null) canXoa = new List<GameObject>();
                canXoa.Add(item.Key);
            }
        }

        if (canXoa != null)
        {
            for (int i = 0; i < canXoa.Count; i++)
            {
                danhSachLuuDanTamThoiKhoaNhat.Remove(canXoa[i]);
            }
        }
    }

    private bool DangTamKhoaNhatLai(GameObject candidate)
    {
        if (!khoaTamThoiChoNhatLaiSauKhiBo || candidate == null) return false;
        if (danhSachLuuDanTamThoiKhoaNhat.TryGetValue(candidate, out float thoiDiemMoKhoa))
        {
            if (Time.time < thoiDiemMoKhoa)
            {
                return true;
            }
            danhSachLuuDanTamThoiKhoaNhat.Remove(candidate);
        }
        return false;
    }

    private bool NamTrongBanKinhNhatHopLe(GameObject candidate, Transform searchOrigin)
    {
        if (candidate == null || searchOrigin == null) return false;

        float sqrDist = (candidate.transform.position - searchOrigin.position).sqrMagnitude;
        if (sqrDist > pickupRange * pickupRange)
        {
            return false;
        }

        WeaponClassifier classifier = candidate.GetComponent<WeaponClassifier>();
        if (classifier == null)
        {
            classifier = candidate.GetComponentInChildren<WeaponClassifier>(true);
        }

        if (classifier != null && classifier.RequirePickupRadius)
        {
            if (!classifier.IsWithinPickupRadius(searchOrigin.position) &&
                !classifier.IsWithinPickupRadius(transform.position))
            {
                return false;
            }
        }

        return true;
    }

    public bool TryPickupNearbyWeapon()
    {
        Transform searchOrigin = Camera.main != null ? Camera.main.transform : transform;
        Collider[] hits = Physics.OverlapSphere(searchOrigin.position, pickupRange, pickupLayerMask, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) return false;

        GameObject bestCandidate = null;
        float bestDist = float.MaxValue;

        for (int i = 0; i < hits.Length; i++)
        {
            GameObject candidate = ResolvePickupWeaponObject(hits[i].gameObject);
            if (candidate == null || IsAlreadyOwned(candidate) || DangTamKhoaNhatLai(candidate)) continue;
            if (!NamTrongBanKinhNhatHopLe(candidate, searchOrigin)) continue;
            if (LaLuuDanCungLoaiVaDaDay(candidate)) continue;

            float dist = Vector3.Distance(searchOrigin.position, candidate.transform.position);
            if (dist < bestDist)
            {
                bestDist = dist;
                bestCandidate = candidate;
            }
        }

        if (bestCandidate == null) return false;
        return EquipPickedUpWeapon(bestCandidate);
    }

    /// <summary>
    /// Uu tien nhat phu kien: raycast tu tam nhin truoc; neu khong trung thi quet hinh cau
    /// trong ban kinh attachmentPickupRadius. Chi nhat khi phu kien TUONG THICH va CHUA so huu.
    /// Tra ve true neu da nhat duoc (de Update khong fallback sang nhat vu khi).
    /// </summary>
    public bool TryPickupAttachmentByRaycast()
    {
        WeaponAttachmentManager manager = CurrentAttachmentManager;
        if (manager == null) return false;

        Transform view = Camera.main != null ? Camera.main.transform : transform;

        // 1) Raycast tu tam nhin - uu tien cao nhat.
        RaycastHit[] rayHits = Physics.RaycastAll(view.position, view.forward, attachmentPickupRadius, attachmentPickupLayerMask, QueryTriggerInteraction.Collide);
        if (rayHits != null && rayHits.Length > 0)
        {
            System.Array.Sort(rayHits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < rayHits.Length; i++)
            {
                AttachmentPickup pickup = rayHits[i].collider != null
                    ? rayHits[i].collider.GetComponentInParent<AttachmentPickup>()
                    : null;
                if (pickup == null || !pickup.enabled) continue;
                if (!pickup.CanBePickedUpBy(manager)) continue;
                if (pickup.TryPickupInto(manager)) return true;
            }
        }

        // 2) Fallback: quet hinh cau trong ban kinh (phu kien nam tren mat dat, khong nam giua tam ngam).
        Collider[] nearHits = Physics.OverlapSphere(view.position, attachmentPickupRadius, attachmentPickupLayerMask, QueryTriggerInteraction.Collide);
        if (nearHits == null || nearHits.Length == 0) return false;

        AttachmentPickup best = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < nearHits.Length; i++)
        {
            if (nearHits[i] == null) continue;
            AttachmentPickup pickup = nearHits[i].GetComponentInParent<AttachmentPickup>();
            if (pickup == null || !pickup.enabled) continue;
            if (!pickup.CanBePickedUpBy(manager)) continue;

            float dist = Vector3.Distance(view.position, pickup.transform.position);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = pickup;
            }
        }

        if (best == null) return false;
        return best.TryPickupInto(manager);
    }

    private bool LaLuuDanCungLoaiVaDaDay(GameObject candidate)
    {
        if (candidate == null) return false;
        int grenadeSlot = (int)WeaponCategory.Grenade;
        if (weapons == null || grenadeSlot < 0 || grenadeSlot >= MaxWeaponSlots || weapons[grenadeSlot] == null)
        {
            return false;
        }

        GrenadeWeapon existingGrenade = weapons[grenadeSlot].GetComponentInChildren<GrenadeWeapon>(true);
        GrenadeWeapon pickedGrenade = candidate.GetComponentInChildren<GrenadeWeapon>(true);

        if (existingGrenade != null && pickedGrenade != null &&
            existingGrenade.CurrentGrenadeType == pickedGrenade.CurrentGrenadeType)
        {
            if (existingGrenade.DaDayLuuDan)
            {
                return true;
            }

            if (!existingGrenade.ChoPhepNhatMotPhanKhiGanDay)
            {
                int soLuongCanThem = pickedGrenade.SoLuongCongKhiDuocNhat;
                int soLuongConThieu = existingGrenade.MaxGrenadeCount - existingGrenade.CurrentGrenadeCount;
                if (soLuongCanThem > soLuongConThieu)
                {
                    return true;
                }
            }
        }

        return false;
    }

    public bool EquipPickedUpWeapon(GameObject pickedWeapon, bool autoEquipIfGrenade = false)
    {
        if (pickedWeapon == null || IsAlreadyOwned(pickedWeapon) || DangTamKhoaNhatLai(pickedWeapon)) return false;

        WeaponCategory category = WeaponClassifier.GetWeaponCategory(pickedWeapon);
        int targetIndex = (int)category;
        if (targetIndex < 0 || targetIndex >= MaxWeaponSlots) return false;

        if (category == WeaponCategory.Grenade && weapons[targetIndex] != null)
        {
            GrenadeWeapon existingGrenade = weapons[targetIndex].GetComponentInChildren<GrenadeWeapon>(true);
            GrenadeWeapon pickedGrenade = pickedWeapon.GetComponentInChildren<GrenadeWeapon>(true);

            bool cungLoai = existingGrenade != null &&
                            pickedGrenade != null &&
                            existingGrenade.CurrentGrenadeType == pickedGrenade.CurrentGrenadeType;

            if (cungLoai)
            {
                if (existingGrenade.DaDayLuuDan)
                {
                    return false;
                }

                int addCount = pickedGrenade != null ? pickedGrenade.SoLuongCongKhiDuocNhat : 1;
                int added = existingGrenade.AddGrenades(addCount);
                if (added <= 0)
                {
                    return false;
                }

                existingGrenade.ApDungLayerKhiDaNhat();

                droppedWeaponInstances.Remove(pickedWeapon);
                Destroy(pickedWeapon);

                weapons[targetIndex].SetActive(existingGrenade.ConLuuDan && (currentWeaponIndex == targetIndex || autoEquipIfGrenade));
                SetWeaponComponentsActive(weapons[targetIndex], weapons[targetIndex].activeSelf);
                if (currentWeaponIndex == targetIndex || autoEquipIfGrenade)
                {
                    existingGrenade.DongBoKhiKichHoatCamTrenTay();
                }
                if (autoEquipIfGrenade && existingGrenade.ConLuuDan && currentWeaponIndex != targetIndex)
                {
                    StartSwitchToWeapon(targetIndex);
                }
                return true;
            }

            if (existingGrenade != null && existingGrenade.ConLuuDan)
            {
                DropGrenadeObject(targetIndex, weapons[targetIndex], existingGrenade, switchToOtherWeapon: false, khoaTamThoiChoVatMoi: pickedWeapon);
            }
            else
            {
                droppedWeaponInstances.Remove(weapons[targetIndex]);
                Destroy(weapons[targetIndex]);
                weapons[targetIndex] = null;
                RebuildWeaponCaches(initialSetup: false);
            }
        }

        if (weapons[targetIndex] != null)
        {
            return false;
        }

        droppedWeaponInstances.Remove(pickedWeapon);

        Transform holder = HolderTransform;
        Vector3 savedScale = pickedWeapon.transform.localScale;

        SetWeaponComponentsActive(pickedWeapon, false);
        SanitizeKinematicRigidbodies(pickedWeapon);

        Collider[] cols = pickedWeapon.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
        {
            if (cols[i] != null) cols[i].enabled = false;
        }

        pickedWeapon.transform.SetParent(holder, false);
        pickedWeapon.transform.localPosition = defaultEquippedLocalPosition;
        pickedWeapon.transform.localRotation = Quaternion.Euler(defaultEquippedLocalEuler);
        pickedWeapon.transform.localScale = savedScale;

        WeaponClassifier pickedClassifier = pickedWeapon.GetComponent<WeaponClassifier>();
        if (pickedClassifier == null)
        {
            pickedClassifier = pickedWeapon.GetComponentInChildren<WeaponClassifier>(true);
        }
        if (pickedClassifier != null && pickedClassifier.SquadLayerOverrideActive)
        {
            pickedClassifier.ClearSquadLayerOverride();
        }

        WeaponClassifier.RefreshWeaponVisualState(pickedWeapon, forceHeldState: true);

        weapons[targetIndex] = pickedWeapon;
        RebuildWeaponCaches(initialSetup: false);

        PlayerShield shieldComp = pickedWeapon.GetComponentInChildren<PlayerShield>(true);
        if (shieldComp != null)
        {
            shieldComp.ApplyLeftOffsetTransform();
        }

        GrenadeWeapon grenadeComp = pickedWeapon.GetComponentInChildren<GrenadeWeapon>(true);
        if (grenadeComp != null)
        {
            SanitizeKinematicRigidbodies(pickedWeapon);
            grenadeComp.DongBoTrangThaiSauKhiGanHolder(originalLocalPositions[targetIndex], originalLocalRotations[targetIndex]);
            SanitizeKinematicRigidbodies(pickedWeapon);
            grenadeComp.ApDungLayerKhiDaNhat();
            SanitizeKinematicRigidbodies(pickedWeapon);
        }

        if (category == WeaponCategory.Grenade && currentWeaponIndex != targetIndex && !autoEquipIfGrenade)
        {
            SetWeaponComponentsActive(pickedWeapon, false);
            pickedWeapon.SetActive(false);
            return true;
        }

        for (int i = 0; i < MaxWeaponSlots; i++)
        {
            if (weapons[i] != null)
            {
                bool shouldBeActive = (i == targetIndex);
                weapons[i].SetActive(shouldBeActive);
                SetWeaponComponentsActive(weapons[i], shouldBeActive);
            }
        }

        int previousIndex = currentWeaponIndex;
        currentWeaponIndex = targetIndex;
        SetWeaponComponentsActive(pickedWeapon, true);
        DongBoLuuDanTaiSlot(targetIndex);
        DongBoKhienTaiSlot(targetIndex, true);

        if (switchCoroutine != null) StopCoroutine(switchCoroutine);

        if (previousIndex >= 0 && previousIndex < MaxWeaponSlots && previousIndex != targetIndex && weapons[previousIndex] != null)
        {
            switchCoroutine = StartCoroutine(SwitchWeaponSequence(previousIndex, targetIndex));
        }
        else
        {
            pickedWeapon.SetActive(true);
            SetWeaponComponentsActive(pickedWeapon, true);
            DongBoLuuDanTaiSlot(targetIndex);
            DongBoKhienTaiSlot(targetIndex, true);
            switchCoroutine = StartCoroutine(PlayEquipAnimation(
                pickedWeapon.transform,
                originalLocalPositions[targetIndex],
                originalLocalRotations[targetIndex]
            ));
        }

        return true;
    }

    public bool TryDropCurrentWeapon()
    {
        if (weapons == null || weapons.Length == 0) return false;
        if (currentWeaponIndex < 0 || currentWeaponIndex >= MaxWeaponSlots) return false;

        GameObject weaponToDrop = weapons[currentWeaponIndex];
        if (weaponToDrop == null) return false;

        if (switchCoroutine != null)
        {
            StopCoroutine(switchCoroutine);
            switchCoroutine = null;
            isSwitchesInProgress = false;
        }

        int droppedIndex = currentWeaponIndex;
        GrenadeWeapon droppedGrenade = weaponToDrop.GetComponentInChildren<GrenadeWeapon>(true);
        if (droppedGrenade != null)
        {
            return DropGrenadeObject(droppedIndex, weaponToDrop, droppedGrenade, switchToOtherWeapon: true);
        }

        DropWeaponObject(droppedIndex, weaponToDrop, switchToOtherWeapon: true);
        return true;
    }

    private void DropWeaponObject(int droppedIndex, GameObject weaponToDrop, bool switchToOtherWeapon)
    {
        SetWeaponComponentsActive(weaponToDrop, false);

        Transform dropRef = Camera.main != null ? Camera.main.transform : transform;
        Vector3 dropPos = dropRef.position + dropRef.forward * 1.1f + Vector3.up * 0.1f;
        Vector3 dropDir = (dropRef.forward * dropForwardForce) + (dropRef.up * dropUpwardForce);

        weaponToDrop.SetActive(true);
        weaponToDrop.transform.SetParent(null, true);
        weaponToDrop.transform.position = dropPos;
        weaponToDrop.transform.rotation = Quaternion.LookRotation(dropRef.forward, Vector3.up);

        if (originalLocalScales != null && droppedIndex < originalLocalScales.Length)
        {
            weaponToDrop.transform.localScale = originalLocalScales[droppedIndex];
        }

        Renderer[] renderers = weaponToDrop.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
            {
                renderers[i].enabled = true;
                if (!renderers[i].gameObject.activeSelf)
                {
                    renderers[i].gameObject.SetActive(true);
                }
            }
        }

        droppedWeaponInstances.Add(weaponToDrop);
        WeaponClassifier.RefreshWeaponVisualState(weaponToDrop, forceHeldState: false);

        SanitizeCollidersForDrop(weaponToDrop);

        Rigidbody rb = weaponToDrop.GetComponent<Rigidbody>();
        if (rb == null)
        {
            rb = weaponToDrop.AddComponent<Rigidbody>();
        }
        rb.isKinematic = false;
        rb.useGravity = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.AddForce(dropDir, ForceMode.Impulse);

        weapons[droppedIndex] = null;
        RebuildWeaponCaches(initialSetup: false);

        if (!switchToOtherWeapon) return;

        int nextIdx = GetNextValidWeaponIndex(droppedIndex, 1);
        if (nextIdx >= 0)
        {
            currentWeaponIndex = nextIdx;
            weapons[currentWeaponIndex].SetActive(true);
            SetWeaponComponentsActive(weapons[currentWeaponIndex], true);
            weapons[currentWeaponIndex].transform.localPosition = originalLocalPositions[currentWeaponIndex];
            weapons[currentWeaponIndex].transform.localRotation = originalLocalRotations[currentWeaponIndex];
            DongBoLuuDanTaiSlot(currentWeaponIndex);
            DongBoKhienTaiSlot(currentWeaponIndex, true);
        }
        else
        {
            currentWeaponIndex = 0;
        }
    }

    private bool DropGrenadeObject(
        int droppedIndex,
        GameObject grenadeObj,
        GrenadeWeapon grenadeComp,
        bool switchToOtherWeapon,
        GameObject khoaTamThoiChoVatMoi = null)
    {
        int soLuongVut = grenadeComp != null ? grenadeComp.CurrentGrenadeCount : 1;
        GrenadeWeapon.LoaiLuuDan loaiVut = grenadeComp != null ? grenadeComp.CurrentGrenadeType : GrenadeWeapon.LoaiLuuDan.FragGrenade;
        int soLuongToiDaVut = grenadeComp != null ? grenadeComp.MaxGrenadeCount : 4;
        GameObject prefabDropTuyChon = grenadeComp != null ? grenadeComp.PrefabVatPhamDrop : null;

        droppedWeaponInstances.Remove(grenadeObj);
        weapons[droppedIndex] = null;
        if (grenadeObj != null)
        {
            Destroy(grenadeObj);
        }
        RebuildWeaponCaches(initialSetup: false);

        if (soLuongVut > 0 && prefabDropTuyChon != null)
        {
            Transform dropRef = Camera.main != null ? Camera.main.transform : transform;
            Vector3 dropPos = dropRef.position + dropRef.forward * 1.1f + Vector3.up * 0.1f;
            Vector3 dropDir = (dropRef.forward * dropForwardForce) + (dropRef.up * dropUpwardForce);

            GameObject physicalDrop = Instantiate(prefabDropTuyChon, dropPos, Quaternion.LookRotation(dropRef.forward, Vector3.up));
            physicalDrop.name = loaiVut == GrenadeWeapon.LoaiLuuDan.Flashbang ? "Dropped_Flashbang" : "Dropped_FragGrenade";

            GrenadeWeapon droppedComp = physicalDrop.GetComponentInChildren<GrenadeWeapon>(true);
            if (droppedComp == null)
                droppedComp = physicalDrop.AddComponent<GrenadeWeapon>();

            droppedComp.ThietLapLoaiVaSoLuong(loaiVut, Mathf.Clamp(soLuongVut, 1, soLuongToiDaVut), soLuongToiDaVut);
            droppedComp.enabled = false;

            GrenadeWeapon.HienThiLaiVatPhamDrop(physicalDrop, loaiVut, null,
                grenadeComp != null && grenadeComp.BatTriggerKhiDrop,
                grenadeComp != null ? grenadeComp.BanKinhColliderDrop : 0.25f,
                transform.root);

            droppedWeaponInstances.Add(physicalDrop);
            WeaponClassifier.RefreshWeaponVisualState(physicalDrop, forceHeldState: false);

            Rigidbody rb = physicalDrop.GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
                rb.AddForce(dropDir, ForceMode.Impulse);

            if (khoaTamThoiChoNhatLaiSauKhiBo && khoaTamThoiChoVatMoi != null && thoiGianChoNhatLaiSauKhiBo > 0f)
                danhSachLuuDanTamThoiKhoaNhat[physicalDrop] = Time.time + thoiGianChoNhatLaiSauKhiBo;
        }

        if (!switchToOtherWeapon) return true;

        int nextIdx = GetNextValidWeaponIndex(droppedIndex, 1);
        if (nextIdx >= 0)
        {
            currentWeaponIndex = nextIdx;
            weapons[currentWeaponIndex].SetActive(true);
            SetWeaponComponentsActive(weapons[currentWeaponIndex], true);
            weapons[currentWeaponIndex].transform.localPosition = originalLocalPositions[currentWeaponIndex];
            weapons[currentWeaponIndex].transform.localRotation = originalLocalRotations[currentWeaponIndex];
            DongBoLuuDanTaiSlot(currentWeaponIndex);
            DongBoKhienTaiSlot(currentWeaponIndex, true);
        }
        else
        {
            currentWeaponIndex = 0;
        }

        return true;
    }

    private GameObject ResolvePickupWeaponObject(GameObject hitObj)
    {
        if (hitObj == null || hitObj.transform.IsChildOf(transform.root)) return null;

        Transform current = hitObj.transform;
        while (current != null)
        {
            if (current.GetComponent<WeaponClassifier>() != null ||
                current.GetComponent<WeaponSystem>() != null ||
                current.GetComponent<SemiAutoWeapon>() != null ||
                current.GetComponent<SniperWeapon>() != null ||
                current.GetComponent<MeleeWeapon>() != null ||
                current.GetComponent<GrenadeWeapon>() != null ||
                current.GetComponent<PlayerShield>() != null)
            {
                return current.gameObject;
            }
            current = current.parent;
        }

        return null;
    }

    private bool IsAlreadyOwned(GameObject candidate)
    {
        if (weapons == null || candidate == null) return false;
        for (int i = 0; i < weapons.Length; i++)
        {
            if (weapons[i] == candidate) return true;
        }
        return false;
    }

    private void RebuildWeaponCaches(bool initialSetup)
    {
        weaponSystems = new WeaponSystem[MaxWeaponSlots];
        semiAutoWeapons = new SemiAutoWeapon[MaxWeaponSlots];
        sniperWeapons = new SniperWeapon[MaxWeaponSlots];
        meleeWeapons = new MeleeWeapon[MaxWeaponSlots];
        grenadeWeapons = new GrenadeWeapon[MaxWeaponSlots];
        shieldWeapons = new PlayerShield[MaxWeaponSlots];
        originalLocalPositions = new Vector3[MaxWeaponSlots];
        originalLocalRotations = new Quaternion[MaxWeaponSlots];
        originalLocalScales = new Vector3[MaxWeaponSlots];

        for (int i = 0; i < MaxWeaponSlots; i++)
        {
            if (weapons[i] != null)
            {
                bool wasActive = weapons[i].activeSelf;
                weapons[i].SetActive(true);

                if (weapons[i].transform.parent == HolderTransform)
                {
                    originalLocalPositions[i] = defaultEquippedLocalPosition;
                    originalLocalRotations[i] = Quaternion.Euler(defaultEquippedLocalEuler);
                }
                else
                {
                    originalLocalPositions[i] = weapons[i].transform.localPosition;
                    originalLocalRotations[i] = weapons[i].transform.localRotation;
                }

                originalLocalScales[i] = weapons[i].transform.localScale;

                weaponSystems[i] = weapons[i].GetComponent<WeaponSystem>();
                semiAutoWeapons[i] = weapons[i].GetComponentInChildren<SemiAutoWeapon>(true);
                sniperWeapons[i] = weapons[i].GetComponent<SniperWeapon>();
                meleeWeapons[i] = weapons[i].GetComponent<MeleeWeapon>();
                grenadeWeapons[i] = weapons[i].GetComponentInChildren<GrenadeWeapon>(true);
                shieldWeapons[i] = weapons[i].GetComponentInChildren<PlayerShield>(true);

                weapons[i].SetActive(initialSetup ? false : wasActive);
            }
            else
            {
                originalLocalPositions[i] = defaultEquippedLocalPosition;
                originalLocalRotations[i] = Quaternion.Euler(defaultEquippedLocalEuler);
                originalLocalScales[i] = Vector3.one;
            }
        }
    }

    private int FindFirstValidWeaponIndex(int startIndex)
    {
        int clampedStart = Mathf.Clamp(startIndex, 0, MaxWeaponSlots - 1);
        for (int i = clampedStart; i < MaxWeaponSlots; i++)
        {
            if (CoTheChonSlot(i)) return i;
        }
        for (int i = 0; i < clampedStart; i++)
        {
            if (CoTheChonSlot(i)) return i;
        }
        return -1;
    }

    private int GetNextValidWeaponIndex(int fromIndex, int step)
    {
        int idx = Mathf.Clamp(fromIndex, 0, MaxWeaponSlots - 1);
        for (int attempt = 0; attempt < MaxWeaponSlots; attempt++)
        {
            idx += step;
            if (idx < 0) idx = MaxWeaponSlots - 1;
            else if (idx >= MaxWeaponSlots) idx = 0;

            if (CoTheChonSlot(idx)) return idx;
        }
        return -1;
    }

    private int GetNumberKeyWeaponIndex()
    {
        for (int i = 0; i < MaxWeaponSlots; i++)
        {
            KeyCode key = KeyCode.Alpha1 + i;
            if (Input.GetKeyDown(key))
            {
                return i;
            }
        }
        return -1;
    }

    private void StartSwitchToWeapon(int targetIndex)
    {
        if (!CoTheChonSlot(targetIndex)) return;
        if (targetIndex == currentWeaponIndex && weapons[targetIndex].activeSelf) return;

        if (switchCoroutine != null) StopCoroutine(switchCoroutine);
        switchCoroutine = StartCoroutine(SwitchWeaponSequence(currentWeaponIndex, targetIndex));
        currentWeaponIndex = targetIndex;
    }

    private IEnumerator SwitchWeaponSequence(int oldIndex, int newIndex)
    {
        isSwitchesInProgress = true;

        GameObject oldWeapon = (oldIndex >= 0 && oldIndex < MaxWeaponSlots) ? weapons[oldIndex] : null;
        GameObject newWeapon = (newIndex >= 0 && newIndex < MaxWeaponSlots) ? weapons[newIndex] : null;

        if (oldIndex == (int)WeaponCategory.Shield)
        {
            DongBoKhienTaiSlot(oldIndex, false);
        }

        if (oldWeapon != null && oldWeapon.activeSelf)
        {
            SetWeaponComponentsActive(oldWeapon, false);

            Transform oldTrans = oldWeapon.transform;
            Vector3 targetPos = originalLocalPositions[oldIndex];
            Quaternion targetRot = originalLocalRotations[oldIndex];

            Vector3 holsterEndPos = targetPos + new Vector3(0f, holsterOffsetY, 0f);
            Quaternion holsterEndRot = targetRot * Quaternion.Euler(0f, 0f, holsterOffsetZ);

            float elapsedTime = 0f;
            while (elapsedTime < holsterDuration)
            {
                elapsedTime += Time.deltaTime;
                float t = Mathf.Clamp01(elapsedTime / holsterDuration);
                float smoothT = Mathf.SmoothStep(0f, 1f, t);

                oldTrans.localPosition = Vector3.Lerp(targetPos, holsterEndPos, smoothT);
                oldTrans.localRotation = Quaternion.Lerp(targetRot, holsterEndRot, smoothT);

                yield return null;
            }

            oldWeapon.SetActive(false);
            oldTrans.localPosition = targetPos;
            oldTrans.localRotation = targetRot;
        }

        if (newWeapon != null)
        {
            Transform newTrans = newWeapon.transform;
            Vector3 targetPos = originalLocalPositions[newIndex];
            Quaternion targetRot = originalLocalRotations[newIndex];

            Vector3 equipStartPos = targetPos + new Vector3(0f, equipOffsetY, 0f);
            Quaternion equipStartRot = targetRot * Quaternion.Euler(0f, 0f, equipOffsetZ);

            newTrans.localPosition = equipStartPos;
            newTrans.localRotation = equipStartRot;
            newWeapon.SetActive(true);
            SetWeaponComponentsActive(newWeapon, true);
            DongBoLuuDanTaiSlot(newIndex);
            DongBoKhienTaiSlot(newIndex, true);

            float elapsedTime = 0f;
            while (elapsedTime < equipDuration)
            {
                elapsedTime += Time.deltaTime;
                float t = Mathf.Clamp01(elapsedTime / equipDuration);
                float smoothT = Mathf.SmoothStep(0f, 1f, t);

                newTrans.localPosition = Vector3.Lerp(equipStartPos, targetPos, smoothT);
                newTrans.localRotation = Quaternion.Lerp(equipStartRot, targetRot, smoothT);

                yield return null;
            }

            newTrans.localPosition = targetPos;
            newTrans.localRotation = targetRot;
            SetWeaponComponentsActive(newWeapon, true);
            DongBoLuuDanTaiSlot(newIndex);
            DongBoKhienTaiSlot(newIndex, true);
        }

        isSwitchesInProgress = false;
    }

    private IEnumerator PlayEquipAnimation(Transform weaponTransform, Vector3 targetPos, Quaternion targetRot)
    {
        isSwitchesInProgress = true;

        SetWeaponComponentsActive(weaponTransform.gameObject, true);

        Vector3 equipStartPos = targetPos + new Vector3(0f, equipOffsetY, 0f);
        Quaternion equipStartRot = targetRot * Quaternion.Euler(0f, 0f, equipOffsetZ);

        weaponTransform.localPosition = equipStartPos;
        weaponTransform.localRotation = equipStartRot;

        float elapsedTime = 0f;
        while (elapsedTime < equipDuration)
        {
            elapsedTime += Time.deltaTime;
            float t = Mathf.Clamp01(elapsedTime / equipDuration);
            float smoothT = Mathf.SmoothStep(0f, 1f, t);

            weaponTransform.localPosition = Vector3.Lerp(equipStartPos, targetPos, smoothT);
            weaponTransform.localRotation = Quaternion.Lerp(equipStartRot, targetRot, smoothT);

            yield return null;
        }

        weaponTransform.localPosition = targetPos;
        weaponTransform.localRotation = targetRot;
        SetWeaponComponentsActive(weaponTransform.gameObject, true);
        DongBoLuuDanTaiSlot(currentWeaponIndex);
        DongBoKhienTaiSlot(currentWeaponIndex, true);
        isSwitchesInProgress = false;
    }
}
