using UnityEngine;

/// <summary>
/// Kinh ngam quang hoc. Khong bien sung thuong thanh sung tia: chi nhan he so FOV khi ADS
/// (light zoom), dong thoi giam nhe do tan ra cua tam ngam.
/// </summary>
public class ScopeAttachment : WeaponAttachment
{
    [SerializeField] private float zoomFovMultiplier = 0.65f;

    public override AttachmentSlot Slot => AttachmentSlot.Optic;

    public float ZoomFovMultiplier => zoomFovMultiplier;

    public override AttachmentModifiers Modifiers
    {
        get
        {
            AttachmentModifiers m = AttachmentModifiers.Neutral;
            m.adsFovMultiplier = Mathf.Clamp(zoomFovMultiplier, 0.3f, 1f);
            m.spreadMultiplier = 0.9f;
            return m;
        }
    }
}
