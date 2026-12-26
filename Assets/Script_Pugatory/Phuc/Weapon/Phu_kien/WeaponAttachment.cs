using UnityEngine;

/// <summary>
/// Lop co so cho moi phu kien gan duoc len vu khi.
/// Moi phu kien chi khai bao: no thuoc slot nao va no cong bao nhieu he so.
/// Viec gan/go va ap dung he so do WeaponAttachmentManager thuc hien tap trung,
/// nen khong co trang thai trung gian nao bi "ket" khi go phu kien.
/// </summary>
public abstract class WeaponAttachment : MonoBehaviour
{
    [Header("Attachment Identity")]
    [Tooltip("Ten hien thi tren giao dien.")]
    [SerializeField] private string displayName = "MODULE";

    [Tooltip("Ma che tao (hien thi nhu nhan ky thuat).")]
    [SerializeField] private string patternCode = "MK-I";

    [TextArea(1, 3)]
    [Tooltip("MoTa ngan theo giong van hoc gothic-industrial.")]
    [SerializeField] private string loreLine = "";

    [Tooltip("Tom tat hieu ung gameplay (dung cho dong mo ta tren UI).")]
    [SerializeField] private string effectSummary = "";

    public abstract AttachmentSlot Slot { get; }

    /// <summary>He so cong don ma phu kien nay mang lai khi duoc gan.</summary>
    public abstract AttachmentModifiers Modifiers { get; }

    public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;
    public string PatternCode => patternCode;
    public string LoreLine => loreLine;
    public string EffectSummary => effectSummary;

    /// <summary>Bat hieu ung. Manager goi ngay sau khi instantiate vao mountPoint.</summary>
    public virtual void Equip()
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }
    }

    /// <summary>Tat hieu ung. Manager goi ngay truoc khi huy instance.</summary>
    public virtual void Unequip()
    {
        if (gameObject.activeSelf)
        {
            gameObject.SetActive(false);
        }
    }
}
