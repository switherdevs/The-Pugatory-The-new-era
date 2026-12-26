using UnityEngine;

/// <summary>
/// Nen tang vu khi (platform) quyet dinh bo phu kien nao duoc phep gan.
/// Duoc do tu component vu khi thuc te tren prefab, khong phu thuoc vao ten object.
/// </summary>
public enum WeaponPlatform
{
    Unknown = 0,
    FullAuto = 1,
    SemiAuto = 2,
    Sniper = 3,
    Melee = 4,
    SupportGear = 5,
    Grenade = 6,
    Shield = 7
}

/// <summary>
/// Bang tra cuu tuong thich phu kien theo nen tang vu khi.
/// Quy tac (co y chu dong, khong cho phep gan bua):
///   - FullAuto / SemiAuto : duoc phep ca 5 slot (Optic, Magazine, Stock, Muzzle, Underbarrel).
///   - Sniper              : chi 4 slot dau (than sung bolt-action khong co ray truoc).
///   - Melee / SupportGear / Grenade / Shield / Unknown : khong nhan bat ky phu kien nao.
/// </summary>
public static class AttachmentCompatibility
{
    public static WeaponPlatform DetectPlatform(GameObject weapon)
    {
        if (weapon == null) return WeaponPlatform.Unknown;

        if (weapon.GetComponentInChildren<WeaponSystem>(true) != null) return WeaponPlatform.FullAuto;
        if (weapon.GetComponentInChildren<SemiAutoWeapon>(true) != null) return WeaponPlatform.SemiAuto;
        if (weapon.GetComponentInChildren<SniperWeapon>(true) != null) return WeaponPlatform.Sniper;
        if (weapon.GetComponentInChildren<MeleeWeapon>(true) != null) return WeaponPlatform.Melee;
        if (weapon.GetComponentInChildren<HealingGun>(true) != null) return WeaponPlatform.SupportGear;
        if (weapon.GetComponentInChildren<GrenadeWeapon>(true) != null) return WeaponPlatform.Grenade;
        if (weapon.GetComponentInChildren<PlayerShield>(true) != null) return WeaponPlatform.Shield;

        return WeaponPlatform.Unknown;
    }

    public static bool IsCompatible(AttachmentSlot slot, WeaponPlatform platform)
    {
        switch (platform)
        {
            case WeaponPlatform.FullAuto:
            case WeaponPlatform.SemiAuto:
                return true;

            case WeaponPlatform.Sniper:
                return slot != AttachmentSlot.Underbarrel;

            default:
                return false;
        }
    }

    public static string GetPlatformLabel(WeaponPlatform platform)
    {
        switch (platform)
        {
            case WeaponPlatform.FullAuto: return "FULL-AUTO PATTERN";
            case WeaponPlatform.SemiAuto: return "SEMI-AUTO PATTERN";
            case WeaponPlatform.Sniper: return "LONG-RIFLE PATTERN";
            case WeaponPlatform.Melee: return "CLOSE-COMBAT IMPLEMENT";
            case WeaponPlatform.SupportGear: return "SUPPORT APPARATUS";
            case WeaponPlatform.Grenade: return "ORDNANCE PATTERN";
            case WeaponPlatform.Shield: return "AEGIS PATTERN";
            default: return "UNIDENTIFIED PATTERN";
        }
    }
}
