using UnityEngine;

/// <summary>
/// Slot thu 5 (Underbarrel / Foregrip): tay nam truoc.
/// Ly do dinh nghia slot nay: 4 phu kien goc (Scope, Ex_mag, Stock, Suppreotr) chi bao hieu ung
/// "ban xa" (zoom, dan, giat, chop loe). Slot 5 bo sung chieu "kiem soat" - giu sung on dinh khi
/// tac chien lien tuc - dong thoi khong trung vai tro voi 4 slot con lai.
/// </summary>
public class ForegripAttachment : WeaponAttachment
{
    [SerializeField] private float spreadReduction = 0.35f;
    [SerializeField] private float recoilReduction = 0.12f;

    public override AttachmentSlot Slot => AttachmentSlot.Underbarrel;

    public float SpreadReduction => spreadReduction;
    public float RecoilReduction => recoilReduction;

    public override AttachmentModifiers Modifiers
    {
        get
        {
            AttachmentModifiers m = AttachmentModifiers.Neutral;
            float spread = Mathf.Clamp01(spreadReduction);
            float recoil = Mathf.Clamp(recoilReduction, 0f, 0.5f);
            m.spreadMultiplier = 1f - spread;
            m.recoilMultiplier = 1f - recoil;
            return m;
        }
    }
}
