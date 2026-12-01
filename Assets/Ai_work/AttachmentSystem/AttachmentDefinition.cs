using UnityEngine;

// Loai slot gan phu kien
public enum AttachmentSlotType
{
    Scope,          // 0: Kinh ngam (Rifle + Pistol)
    Muzzle,         // 1: Dau nong (Rifle + Pistol)
    Grip,           // 2: Tay cam phan phia duoi (chi Rifle)
    Magazine,       // 3: Bau dan (Rifle + Pistol)
}

// Loai vu khi co the dung phu kien nay
[System.Flags]
public enum AttachmentCompatibility
{
    None    = 0,
    Rifle   = 1 << 0,
    Pistol  = 1 << 1,
    Both    = Rifle | Pistol,
}

/// <summary>
/// ScriptableObject chua dinh nghia mot loai phu kien vu khi.
/// Tao bang: Right-click > Create > AttachmentSystem > Attachment Definition
/// </summary>
[CreateAssetMenu(fileName = "NewAttachment", menuName = "AttachmentSystem/Attachment Definition", order = 0)]
public class AttachmentDefinition : ScriptableObject
{
    [Header("Thong tin co ban")]
    public string displayName = "Ten phu kien";
    [TextArea(2, 4)]
    public string description = "";
    public Sprite icon;

    [Header("Slot va tuong thich")]
    public AttachmentSlotType slotType;
    public AttachmentCompatibility compatibility = AttachmentCompatibility.Both;

    [Header("Prefab hien thi tren vu khi (3D model gan vao mount point)")]
    public GameObject visualPrefab;

    [Header("Vi tri/xoay tuong doi so voi mount point (tinh chinh trong Inspector)")]
    public Vector3 localPositionOffset = Vector3.zero;
    public Vector3 localEulerOffset = Vector3.zero;
    public Vector3 localScaleOverride = Vector3.one;

    // Kiem tra tuong thich voi WeaponCategory
    public bool IsCompatible(WeaponCategory category)
    {
        switch (category)
        {
            case WeaponCategory.PrimaryWeapon:
                return (compatibility & AttachmentCompatibility.Rifle) != 0;
            case WeaponCategory.SecondaryWeapon:
                return (compatibility & AttachmentCompatibility.Pistol) != 0;
            default:
                return false;
        }
    }
}
