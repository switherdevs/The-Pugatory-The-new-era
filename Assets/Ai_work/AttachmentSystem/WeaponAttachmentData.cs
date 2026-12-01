using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gan vao moi weapon prefab. Luu data phu kien doc lap cho moi vu khi.
/// Quan ly mount point Transform va hien thi visual phu kien.
/// </summary>
public class WeaponAttachmentData : MonoBehaviour
{
    [Header("Loai vu khi (Rifle / Pistol - dong bo voi WeaponClassifier)")]
    [SerializeField] private WeaponCategory weaponCategory = WeaponCategory.PrimaryWeapon;

    [Header("Mount Points (Keo Transform vao)")]
    [Tooltip("Mount point cho kinh ngam (Scope)")]
    [SerializeField] private Transform mountScope;
    [Tooltip("Mount point cho dau nong sung (Muzzle)")]
    [SerializeField] private Transform mountMuzzle;
    [Tooltip("Mount point cho tay cam (Grip) - chi Rifle")]
    [SerializeField] private Transform mountGrip;
    [Tooltip("Mount point cho bau dan (Magazine)")]
    [SerializeField] private Transform mountMagazine;

    // Runtime: luu phu kien da cai dat (slot -> definition)
    private Dictionary<AttachmentSlotType, AttachmentDefinition> installedAttachments
        = new Dictionary<AttachmentSlotType, AttachmentDefinition>();

    // Runtime: luu GameObject visual da spawn
    private Dictionary<AttachmentSlotType, GameObject> spawnedVisuals
        = new Dictionary<AttachmentSlotType, GameObject>();

    public WeaponCategory WeaponCategory => weaponCategory;

    // Tra ve so slot hop le cho vu khi nay
    public IEnumerable<AttachmentSlotType> ValidSlots
    {
        get
        {
            yield return AttachmentSlotType.Scope;
            yield return AttachmentSlotType.Muzzle;
            if (weaponCategory == WeaponCategory.PrimaryWeapon)
                yield return AttachmentSlotType.Grip;
            yield return AttachmentSlotType.Magazine;
        }
    }

    /// Lay phu kien hien tai o slot nay (null neu chua co)
    public AttachmentDefinition GetAttachment(AttachmentSlotType slot)
    {
        installedAttachments.TryGetValue(slot, out AttachmentDefinition def);
        return def;
    }

    /// Kiem tra slot co hop le cho vu khi nay khong
    public bool IsSlotValid(AttachmentSlotType slot)
    {
        if (slot == AttachmentSlotType.Grip && weaponCategory != WeaponCategory.PrimaryWeapon)
            return false;
        return true;
    }

    /// <summary>
    /// Cai phu kien vao slot. Tra ve true neu thanh cong.
    /// </summary>
    public bool InstallAttachment(AttachmentDefinition def)
    {
        if (def == null) return false;
        if (!def.IsCompatible(weaponCategory)) return false;
        if (!IsSlotValid(def.slotType)) return false;

        // Neu slot da co, phai go ra truoc
        if (installedAttachments.ContainsKey(def.slotType)) return false;

        installedAttachments[def.slotType] = def;
        SpawnVisual(def);
        return true;
    }

    /// <summary>
    /// Go phu kien khoi slot. Tra ve definition da go (null neu khong co).
    /// </summary>
    public AttachmentDefinition RemoveAttachment(AttachmentSlotType slot)
    {
        if (!installedAttachments.TryGetValue(slot, out AttachmentDefinition def))
            return null;

        installedAttachments.Remove(slot);
        DestroyVisual(slot);
        return def;
    }

    private Transform GetMountPoint(AttachmentSlotType slot)
    {
        switch (slot)
        {
            case AttachmentSlotType.Scope:    return mountScope;
            case AttachmentSlotType.Muzzle:   return mountMuzzle;
            case AttachmentSlotType.Grip:     return mountGrip;
            case AttachmentSlotType.Magazine: return mountMagazine;
            default: return null;
        }
    }

    private void SpawnVisual(AttachmentDefinition def)
    {
        if (def.visualPrefab == null) return;

        Transform mount = GetMountPoint(def.slotType);
        if (mount == null)
        {
            // Fallback: gan vao root vu khi
            mount = transform;
        }

        // Huy visual cu neu co
        DestroyVisual(def.slotType);

        GameObject visual = Instantiate(def.visualPrefab, mount);
        visual.transform.localPosition = def.localPositionOffset;
        visual.transform.localEulerAngles = def.localEulerOffset;
        visual.transform.localScale = def.localScaleOverride;
        visual.name = $"[Attachment]{def.displayName}";

        // Dat layer giong weapon cha
        int layer = gameObject.layer;
        SetLayerRecursive(visual, layer);

        spawnedVisuals[def.slotType] = visual;
    }

    private void DestroyVisual(AttachmentSlotType slot)
    {
        if (spawnedVisuals.TryGetValue(slot, out GameObject old) && old != null)
        {
            Destroy(old);
        }
        spawnedVisuals.Remove(slot);
    }

    private static void SetLayerRecursive(GameObject obj, int layer)
    {
        obj.layer = layer;
        foreach (Transform child in obj.transform)
            SetLayerRecursive(child.gameObject, layer);
    }

    // Lam sach khi disable/destroy (tranh leak)
    private void OnDestroy()
    {
        foreach (var kvp in spawnedVisuals)
        {
            if (kvp.Value != null) Destroy(kvp.Value);
        }
        spawnedVisuals.Clear();
    }
}
