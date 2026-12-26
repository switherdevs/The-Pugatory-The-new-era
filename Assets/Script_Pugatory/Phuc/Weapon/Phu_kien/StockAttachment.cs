using UnityEngine;

/// <summary>
/// Bong sung: giam giat nay va tang do on dinh khi giu ngam.
/// </summary>
public class StockAttachment : WeaponAttachment
{
    [SerializeField] private float stabilityBonus = 0.2f;

    public override AttachmentSlot Slot => AttachmentSlot.Stock;

    public float StabilityBonus => stabilityBonus;

    public override AttachmentModifiers Modifiers
    {
        get
        {
            AttachmentModifiers m = AttachmentModifiers.Neutral;
            float clamped = Mathf.Clamp(stabilityBonus, 0f, 0.6f);
            m.recoilMultiplier = 1f - clamped;
            m.spreadMultiplier = 1f - clamped * 0.5f;
            return m;
        }
    }
}
