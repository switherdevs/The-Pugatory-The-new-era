using UnityEngine;

/// <summary>
/// Bang dan mo rong: cong them suc chua dan vao bang, doi lai nang bang dan nen giam nhe do on dinh.
/// </summary>
public class ExtendedMagAttachment : WeaponAttachment
{
    [SerializeField] private int bonusAmmoCapacity = 10;

    public override AttachmentSlot Slot => AttachmentSlot.Magazine;

    public int BonusAmmoCapacity => bonusAmmoCapacity;

    public override AttachmentModifiers Modifiers
    {
        get
        {
            AttachmentModifiers m = AttachmentModifiers.Neutral;
            m.bonusAmmoCapacity = Mathf.Max(0, bonusAmmoCapacity);
            m.recoilMultiplier = 1.05f;
            return m;
        }
    }
}
