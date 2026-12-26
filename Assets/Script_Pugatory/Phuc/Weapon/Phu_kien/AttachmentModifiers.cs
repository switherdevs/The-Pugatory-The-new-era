using System;
using UnityEngine;

/// <summary>
/// Tap hop he so cong don cua tat ca phu kien dang gan tren mot khau sung.
/// Gia tri trung tinh: khong doi he so nhan (1), khong bonus dan, khong giam chop loe.
/// </summary>
[Serializable]
public struct AttachmentModifiers
{
    public int bonusAmmoCapacity;
    public float recoilMultiplier;
    public float spreadMultiplier;
    public float adsFovMultiplier;
    public bool suppressMuzzleFlash;

    public static AttachmentModifiers Neutral
    {
        get
        {
            return new AttachmentModifiers
            {
                bonusAmmoCapacity = 0,
                recoilMultiplier = 1f,
                spreadMultiplier = 1f,
                adsFovMultiplier = 1f,
                suppressMuzzleFlash = false
            };
        }
    }

    /// <summary>Gop hai bo he so theo nguyen tac: cong don dan, nhan he so giam, lay min FOV.</summary>
    public static AttachmentModifiers Combine(AttachmentModifiers a, AttachmentModifiers b)
    {
        return new AttachmentModifiers
        {
            bonusAmmoCapacity = a.bonusAmmoCapacity + b.bonusAmmoCapacity,
            recoilMultiplier = Mathf.Max(0.05f, a.recoilMultiplier * b.recoilMultiplier),
            spreadMultiplier = Mathf.Max(0.05f, a.spreadMultiplier * b.spreadMultiplier),
            adsFovMultiplier = Mathf.Min(a.adsFovMultiplier, b.adsFovMultiplier),
            suppressMuzzleFlash = a.suppressMuzzleFlash || b.suppressMuzzleFlash
        };
    }
}

/// <summary>
/// Script vu khi nao ho tro phu kien se cai dat interface nay de nhan he so ngay lap tuc.
/// </summary>
public interface IWeaponAttachmentTarget
{
    void ApplyAttachmentModifiers(AttachmentModifiers modifiers);
}
