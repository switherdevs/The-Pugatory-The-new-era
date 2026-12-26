using UnityEngine;

/// <summary>
/// Dau nac giam thanh: giam giat va tat hoan toan chop loe dau nac.
/// </summary>
public class SuppressorAttachment : WeaponAttachment
{
    [SerializeField] private float recoilMultiplier = 0.85f;
    [SerializeField] private bool suppressMuzzleFlash = true;

    public override AttachmentSlot Slot => AttachmentSlot.Muzzle;

    public float RecoilMultiplier => recoilMultiplier;
    public bool SuppressMuzzleFlash => suppressMuzzleFlash;

    public override AttachmentModifiers Modifiers
    {
        get
        {
            AttachmentModifiers m = AttachmentModifiers.Neutral;
            m.recoilMultiplier = Mathf.Clamp(recoilMultiplier, 0.4f, 1f);
            m.spreadMultiplier = 0.95f;
            m.suppressMuzzleFlash = suppressMuzzleFlash;
            return m;
        }
    }
}
