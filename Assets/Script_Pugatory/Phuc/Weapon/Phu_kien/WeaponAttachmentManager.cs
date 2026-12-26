using System;
using UnityEngine;

/// <summary>
/// Quan ly phu kien gan tren mot khau vu khi.
/// Nguyen tac thiet ke:
///   - Toi da 5 slot co dinh (AttachmentSlotInfo.SlotCount). Moi slot chi chua duy nhat mot loai phu kien.
///   - "So huu" (ownership) va "dang gan" (equipped) la hai trang thai doc lap, luu theo tung khau sung
///     (component nam tren chinh khau sung nen khi vut/nhat lai qua WeaponSwitcher van con nguyen).
///   - Equip: instantiate that prefab vao mountPoint (worldPositionStays = false), vo hieu collider nhat,
///     roi ap dung he so gameplay ngay lap tuc.
///   - Unequip: huy instance ngay va phuc hoi he so ngay lap tuc.
///   - Pickup idempotent: khong tuong thich hoac da so huu -> khong lam gi (khong log, khong doi trang thai).
/// </summary>
[DisallowMultipleComponent]
public class WeaponAttachmentManager : MonoBehaviour
{
    public const int MaxSlots = AttachmentSlotInfo.SlotCount;

    [Serializable]
    public class AttachmentSlotData
    {
        public AttachmentSlot slot = AttachmentSlot.Optic;
        public string slotName = "OPTIC";
        public Transform mountPoint;

        [Tooltip("Prefab module chuan cua slot nay (dung cho trung dung / catalog UI). De trong = khoa nay khong ho tro tren khau sung nay.")]
        public WeaponAttachment catalogPrefab;

        [Tooltip("He so phong to module khi gan vao khau sung nay. Cac prefab sung co ti le rat khac nhau nen phai chuan hoa theo tung khau.")]
        public float attachmentScale = 1f;

        [NonSerialized] public WeaponAttachment ownedPrefab;
        [NonSerialized] public bool isOwned;
        [NonSerialized] public bool isEquipped;
        [NonSerialized] public WeaponAttachment instance;
    }

    [Header("5 Slot Phu Kien (toi da 5 - moi slot 1 loai duy nhat)")]
    [SerializeField] private AttachmentSlotData[] slots = new AttachmentSlotData[MaxSlots];

    private AttachmentModifiers combinedModifiers = AttachmentModifiers.Neutral;
    private WeaponPlatform platform = WeaponPlatform.Unknown;
    private bool infiniteGrantEnabled;

    /// <summary>
    /// Co che Vo Han Phu Kien dang bat o cap do toan game (cheat F1).
    /// Manager moi sinh ra tu dong thua huong ma khong can quet lai.
    /// </summary>
    public static bool InfiniteGrantCheatActive { get; private set; }

    /// <summary>Bat/tat co che Vo Han Phu Kien toan game (cheat F1 goi vao day).</summary>
    public static void SetGlobalInfiniteGrant(bool enabled)
    {
        InfiniteGrantCheatActive = enabled;
    }

    /// <summary>Phat ra khi ownership hoac trang thai gan thay doi (UI dang ky de cap nhat).</summary>
    public event Action<WeaponAttachmentManager> StateChanged;

    public WeaponPlatform Platform => platform;
    public AttachmentModifiers CombinedModifiers => combinedModifiers;
    public float AdsFovMultiplier => combinedModifiers.adsFovMultiplier;
    public int SlotCount => slots != null ? slots.Length : 0;
    public string WeaponLabel => gameObject.name;

    /// <summary>Cheat Vo Han Phu Kien co dang bat tren khau sung nay khong (chi anh huong luc cap phat moi).</summary>
    public bool IsInfiniteGrantEnabled => infiniteGrantEnabled;

    /// <summary>
    /// Bat/tat co che cap phat phu kien theo yeu cau (cheat Vo Han Phu Kien).
    /// Tat co chi ngung cap phat MOI - tuyet doi khong thu hoi phu kien da so huu hoac dang gan.
    /// </summary>
    public void SetInfiniteGrant(bool enabled)
    {
        infiniteGrantEnabled = enabled;
    }

    private void OnValidate()
    {
        EnsureSlotTable();
    }

    private void Awake()
    {
        EnsureSlotTable();
        if (platform == WeaponPlatform.Unknown)
        {
            platform = AttachmentCompatibility.DetectPlatform(gameObject);
        }

        // Manager moi sinh ra tu dong thua huong co che Vo Han Phu Kien toan game.
        if (InfiniteGrantCheatActive)
        {
            infiniteGrantEnabled = true;
        }

        RefreshAttachments();
        ApplyModifiersToWeapon();
    }

    /// <summary>Bao dam bang slot luon co dung 5 phan tu, dung thu tu enum AttachmentSlot.</summary>
    private void EnsureSlotTable()
    {
        if (slots == null)
        {
            slots = new AttachmentSlotData[MaxSlots];
        }

        if (slots.Length != MaxSlots)
        {
            AttachmentSlotData[] resized = new AttachmentSlotData[MaxSlots];
            int copy = Mathf.Min(slots.Length, MaxSlots);
            for (int i = 0; i < copy; i++)
            {
                resized[i] = slots[i];
            }
            slots = resized;
        }

        for (int i = 0; i < MaxSlots; i++)
        {
            if (slots[i] == null)
            {
                slots[i] = new AttachmentSlotData();
            }

            AttachmentSlot expected = (AttachmentSlot)i;
            slots[i].slot = expected;
            if (string.IsNullOrEmpty(slots[i].slotName))
            {
                slots[i].slotName = AttachmentSlotInfo.GetDisplayName(expected);
            }
        }
    }

    private AttachmentSlotData GetSlotData(AttachmentSlot slot)
    {
        if (slots == null) return null;

        int index = (int)slot;
        if (index >= 0 && index < slots.Length && slots[index] != null && slots[index].slot == slot)
        {
            return slots[index];
        }

        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != null && slots[i].slot == slot)
            {
                return slots[i];
            }
        }

        return null;
    }

    public Transform GetMountPoint(AttachmentSlot slot)
    {
        AttachmentSlotData data = GetSlotData(slot);
        return data != null ? data.mountPoint : null;
    }

    public bool IsSlotSupported(AttachmentSlot slot)
    {
        if (platform == WeaponPlatform.Unknown)
        {
            platform = AttachmentCompatibility.DetectPlatform(gameObject);
        }

        AttachmentSlotData data = GetSlotData(slot);
        return data != null && data.mountPoint != null && AttachmentCompatibility.IsCompatible(slot, platform);
    }

    public bool IsSlotOwned(AttachmentSlot slot)
    {
        AttachmentSlotData data = GetSlotData(slot);
        return data != null && data.isOwned && data.ownedPrefab != null;
    }

    public bool IsSlotEquipped(AttachmentSlot slot)
    {
        AttachmentSlotData data = GetSlotData(slot);
        return data != null && data.isEquipped;
    }

    public WeaponAttachment GetOwnedAttachment(AttachmentSlot slot)
    {
        AttachmentSlotData data = GetSlotData(slot);
        return data != null && data.isOwned ? data.ownedPrefab : null;
    }

    public WeaponAttachment GetEquippedInstance(AttachmentSlot slot)
    {
        AttachmentSlotData data = GetSlotData(slot);
        return data != null ? data.instance : null;
    }

    /// <summary>Prefab module chuan cua slot (nguon metadata cho UI va cho viec cap phat thu nghiem).</summary>
    public WeaponAttachment GetCatalogPrefab(AttachmentSlot slot)
    {
        AttachmentSlotData data = GetSlotData(slot);
        return data != null ? data.catalogPrefab : null;
    }

    /// <summary>Ten slot da duoc dat trong Inspector (fallback ve ten chuan theo enum).</summary>
    public string GetSlotLabel(AttachmentSlot slot)
    {
        AttachmentSlotData data = GetSlotData(slot);
        if (data != null && !string.IsNullOrEmpty(data.slotName))
        {
            return data.slotName;
        }
        return AttachmentSlotInfo.GetDisplayName(slot);
    }

    /// <summary>Module dang duoc hien thi cho slot: uu tien ban da so huu, sau do den ban catalogue.</summary>
    public WeaponAttachment GetDisplayedModule(AttachmentSlot slot)
    {
        AttachmentSlotData data = GetSlotData(slot);
        if (data == null) return null;
        return data.isOwned && data.ownedPrefab != null ? data.ownedPrefab : data.catalogPrefab;
    }

    /// <summary>
    /// Cap phat module chuan cua slot nay cho khau sung (dung khi khoi tao trang bi ban dau
    /// hoac cho phong thu nghiem). Van tuan thu luat idempotent nhu TryPickupAttachment.
    /// </summary>
    public bool TryGrantCatalogSlot(AttachmentSlot slot)
    {
        AttachmentSlotData data = GetSlotData(slot);
        if (data == null || data.catalogPrefab == null) return false;
        return TryPickupAttachment(data.catalogPrefab);
    }

    /// <summary>
    /// Cap quyen so huu mot phu kien cho khau sung nay. Idempotent tuyet doi:
    ///   - Khong tuong thich (sai loai vu khi / slot khong co mountPoint) -> false, khong side effect.
    ///   - Da so huu phu kien cung slot -> false, khong side effect.
    /// </summary>
    public bool TryPickupAttachment(WeaponAttachment attachmentPrefab)
    {
        if (attachmentPrefab == null) return false;

        if (platform == WeaponPlatform.Unknown)
        {
            platform = AttachmentCompatibility.DetectPlatform(gameObject);
        }

        AttachmentSlot slot = attachmentPrefab.Slot;
        if (!AttachmentCompatibility.IsCompatible(slot, platform)) return false;

        AttachmentSlotData data = GetSlotData(slot);
        if (data == null || data.mountPoint == null) return false;
        if (data.isOwned) return false;

        data.ownedPrefab = attachmentPrefab;
        data.isOwned = true;
        data.isEquipped = false;

        StateChanged?.Invoke(this);
        return true;
    }

    /// <summary>Gan phu kien da so huu vao mountPoint va ap dung he so ngay. Khong lam gi neu da gan.</summary>
    public bool EquipSlot(AttachmentSlot slot)
    {
        AttachmentSlotData data = GetSlotData(slot);
        if (data == null) return false;
        if (data.mountPoint == null) return false;

        // Cheat Vo Han Phu Kien: cap phat on-demand khi gan slot tuong thich chua so huu.
        // Tuyet doi khong cap phat cho slot khong tuong thich (TryGrantOnDemand tu kiem tra).
        if (!data.isOwned && infiniteGrantEnabled)
        {
            TryGrantOnDemand(slot);
            data = GetSlotData(slot);
            if (data == null) return false;
        }

        if (!data.isOwned || data.ownedPrefab == null) return false;
        if (data.isEquipped && data.instance != null) return false;

        data.isEquipped = true;
        SpawnInstance(data);
        ApplyModifiersToWeapon();
        StateChanged?.Invoke(this);
        return true;
    }

    /// <summary>Go phu kien: huy instance ngay va phuc hoi he so ngay.</summary>
    public bool UnequipSlot(AttachmentSlot slot)
    {
        AttachmentSlotData data = GetSlotData(slot);
        if (data == null || !data.isEquipped) return false;

        data.isEquipped = false;
        DestroyInstance(data);
        ApplyModifiersToWeapon();
        StateChanged?.Invoke(this);
        return true;
    }

    /// <summary>
    /// Cheat Vo Han Phu Kien: cap phat module chuan cho slot nay ngay khi can (on-demand).
    /// Chi cap phat khi slot tuong thich voi nen tang vu khi; khong bao gio cap phat slot khong tuong thich.
    /// Idempotent: da so huu -> false, khong side effect.
    /// </summary>
    public bool TryGrantOnDemand(AttachmentSlot slot)
    {
        AttachmentSlotData data = GetSlotData(slot);
        if (data == null || data.catalogPrefab == null) return false;
        if (data.isOwned) return false;
        return TryPickupAttachment(data.catalogPrefab);
    }

    /// <summary>
    /// Vut bo phu kien khoi khau sung: CHI duoc phep khi da so huu va dang KHONG gan (Unequip-before-Drop).
    /// Xoa quyen so huu va tra ve prefab module de phia goi spawn vat pham the gioi.
    /// </summary>
    public bool TryDropSlot(AttachmentSlot slot, out WeaponAttachment droppedPrefab)
    {
        droppedPrefab = null;

        AttachmentSlotData data = GetSlotData(slot);
        if (data == null) return false;
        if (!data.isOwned || data.ownedPrefab == null) return false;
        // Unequip-before-Drop: dang gan thi tuyet doi khong cho vut.
        if (data.isEquipped) return false;

        droppedPrefab = data.ownedPrefab;
        data.isOwned = false;
        data.ownedPrefab = null;
        data.isEquipped = false;

        StateChanged?.Invoke(this);
        return true;
    }

    /// <summary>Xoa quyen so huu cua phu kien (dung khi vat pham trong the gioi bi nhat lai).</summary>
    public bool ClearOwnership(AttachmentSlot slot)
    {
        AttachmentSlotData data = GetSlotData(slot);
        if (data == null || !data.isOwned) return false;
        if (data.isEquipped) return false;

        data.isOwned = false;
        data.ownedPrefab = null;
        StateChanged?.Invoke(this);
        return true;
    }

    public bool ToggleSlot(AttachmentSlot slot)
    {
        return IsSlotEquipped(slot) ? UnequipSlot(slot) : EquipSlot(slot);
    }

    public void UnequipAll()
    {
        bool changed = false;
        for (int i = 0; i < slots.Length; i++)
        {
            AttachmentSlotData data = slots[i];
            if (data == null || !data.isEquipped) continue;
            data.isEquipped = false;
            DestroyInstance(data);
            changed = true;
        }

        if (changed)
        {
            ApplyModifiersToWeapon();
            StateChanged?.Invoke(this);
        }
    }

    /// <summary>Dong bo instance voi co trang thai isEquipped (dung khi khoi phuc hoac reset).</summary>
    public void RefreshAttachments()
    {
        if (slots == null) return;

        for (int i = 0; i < slots.Length; i++)
        {
            AttachmentSlotData data = slots[i];
            if (data == null) continue;

            if (data.isEquipped && data.isOwned && data.ownedPrefab != null && data.mountPoint != null)
            {
                if (data.instance == null)
                {
                    SpawnInstance(data);
                }
                else
                {
                    data.instance.Equip();
                }
            }
            else if (data.instance != null)
            {
                DestroyInstance(data);
            }
        }
    }

    private void SpawnInstance(AttachmentSlotData data)
    {
        if (data.instance != null) return;
        if (data.ownedPrefab == null || data.mountPoint == null) return;

        WeaponAttachment instance = Instantiate(data.ownedPrefab, data.mountPoint, false);
        instance.name = data.ownedPrefab.name + "_Equipped";
        instance.transform.localPosition = Vector3.zero;
        instance.transform.localRotation = Quaternion.identity;

        // Cac prefab sung co ti le rat lech (vi du 1 / 0.1 / 0.1) va mountPoint co the xoay.
        // Neu dat localScale tho thi phu kien se bi bop meo theo ti le cua sung, nen phai
        // do lossyScale thuc te (da tinh ca rotation cua mountPoint) roi bu tru de phu kien
        // luon giu dung ti le trong khong gian the gioi, chi nhan them he so chuan hoa tung khau.
        instance.transform.localScale = Vector3.one;
        Vector3 unitWorldScale = instance.transform.lossyScale;
        float factor = data.attachmentScale > 0f ? data.attachmentScale : 1f;
        Vector3 authoredWorldScale = data.ownedPrefab.transform.localScale * factor;
        instance.transform.localScale = new Vector3(
            SafeDivide(authoredWorldScale.x, unitWorldScale.x),
            SafeDivide(authoredWorldScale.y, unitWorldScale.y),
            SafeDivide(authoredWorldScale.z, unitWorldScale.z));

        StripRuntimePickupArtifacts(instance);
        instance.Equip();
        data.instance = instance;
    }

    private static float SafeDivide(float numerator, float denominator)
    {
        return Mathf.Abs(denominator) > 0.00001f ? numerator / denominator : numerator;
    }

    private void DestroyInstance(AttachmentSlotData data)
    {
        if (data.instance == null) return;

        data.instance.Unequip();
        GameObject doomed = data.instance.gameObject;
        data.instance = null;

        if (doomed == null) return;

        DestroySafe(doomed);
    }

    private static void DestroySafe(UnityEngine.Object obj)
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

    /// <summary>
    /// Instance da gan len sung khong duoc phep nhat lai, va cham vat ly hay tham gia PhysX mass/inertia.
    /// CHI toggle enabled (khong bao gio Destroy component) de khi go phu kien hoac vut xuong dat
    /// prefab van con nguyen Collider/Rigidbody va bat lai duoc bang mot phep gan co.
    /// </summary>
    private static void StripRuntimePickupArtifacts(WeaponAttachment instance)
    {
        if (instance == null) return;

        // Tat Collider (ke ca MeshCollider tu ProBuilder) de phu kien da gan khong sinh va cham.
        Collider[] colliders = instance.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] != null)
            {
                colliders[i].enabled = false;
            }
        }

        // Chuyen Rigidbody sang kinematic, tat gravity va bo qua va cham (khong xoa component).
        Rigidbody[] bodies = instance.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < bodies.Length; i++)
        {
            if (bodies[i] == null) continue;

            // Chi xoa van toc khi body dang dong: prefab phu kien da la kinematic san,
            // ghi linearVelocity/angularVelocity len body kinematic se sinh warning PhysX.
            if (!bodies[i].isKinematic)
            {
                bodies[i].linearVelocity = Vector3.zero;
                bodies[i].angularVelocity = Vector3.zero;
            }

            bodies[i].isKinematic = true;
            bodies[i].useGravity = false;
            bodies[i].detectCollisions = false;
            bodies[i].interpolation = RigidbodyInterpolation.None;
        }

        AttachmentPickup[] pickups = instance.GetComponentsInChildren<AttachmentPickup>(true);
        for (int i = 0; i < pickups.Length; i++)
        {
            if (pickups[i] != null) pickups[i].enabled = false;
        }
    }

    public AttachmentModifiers GetCombinedModifiers()
    {
        AttachmentModifiers combined = AttachmentModifiers.Neutral;
        if (slots == null) return combined;

        for (int i = 0; i < slots.Length; i++)
        {
            AttachmentSlotData data = slots[i];
            if (data == null || !data.isEquipped || !data.isOwned) continue;
            if (data.ownedPrefab == null) continue;
            combined = AttachmentModifiers.Combine(combined, data.ownedPrefab.Modifiers);
        }

        return combined;
    }

    /// <summary>Day bo he so hien tai xuong cac script vu khi va player aim de co hieu luc tuc thi.</summary>
    private void ApplyModifiersToWeapon()
    {
        combinedModifiers = GetCombinedModifiers();

        IWeaponAttachmentTarget[] targets = GetComponentsInChildren<IWeaponAttachmentTarget>(true);
        for (int i = 0; i < targets.Length; i++)
        {
            targets[i].ApplyAttachmentModifiers(combinedModifiers);
        }
    }
}