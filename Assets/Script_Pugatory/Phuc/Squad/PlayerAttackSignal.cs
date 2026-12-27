using UnityEngine;

/// <summary>
/// Global, allocation-free pulse raised whenever the Player lands a weapon or melee hit.
/// The squad reads it to unlock the Ambush Gate (rule 1) without polling HealthSystem events
/// (HealthSystem does not carry attacker identity).
/// </summary>
public static class PlayerAttackSignal
{
    private const float Never = -999f;

    private static float s_lastNotifyTime = Never;

    public static float LastNotifyTime => s_lastNotifyTime;
    public static bool HasFired => s_lastNotifyTime > Never + 1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_lastNotifyTime = Never;
    }

    /// <summary>Called by the 4 player hit sites (WeaponSystem, SemiAutoWeapon, SniperWeapon, MeleeWeapon).</summary>
    public static void Notify()
    {
        s_lastNotifyTime = Time.time;
    }

    /// <summary>True while a Player attack happened within the given window (seconds).</summary>
    public static bool WasRaisedWithin(float seconds)
    {
        if (s_lastNotifyTime <= Never + 1f) return false;
        return Time.time - s_lastNotifyTime <= Mathf.Max(0f, seconds);
    }
}
