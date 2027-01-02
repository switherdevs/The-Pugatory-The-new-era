using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Ranged combat only. Add this (instead of EnemyMeleeAttack) to make an enemy a ranged type.
/// Auto-fills FirePoints from child objects named "FirePoint*" when left empty in the
/// Inspector, so designers only need to name the empty child transforms correctly.
/// </summary>
[DisallowMultipleComponent]
public class EnemyRangedAttack : MonoBehaviour
{
    [Header("Ranged")]
    [Tooltip("Leave empty to auto-detect child transforms named 'FirePoint...'.")]
    [SerializeField] private Transform[] firePoints;
    [SerializeField] private GameObject projectilePrefab;
    [SerializeField] private float preferredMinDistance = 6f;
    [SerializeField] private float preferredMaxDistance = 12f;
    [SerializeField] private float attackCooldown = 1.5f;
    [SerializeField] private float projectileSpeed = 18f;
    [SerializeField] private float damage = 8f;

    [Header("Gay Chan (suy yeu khi bi gay chan vinh vien)")]
    [Tooltip("(He so sat thuong nhan them khi da gay chan vinh vien; 0.5 = con 50% sat thuong)")]
    [Range(0f, 1f)]
    [SerializeField] private float heSoSatThuongKhiGayChan = 0.5f;

    [Tooltip("(He so nhan them vao thoi gian cho ban khi da gay chan vinh vien; 1.6 = ban cham hon 60%)")]
    [Range(1f, 4f)]
    [SerializeField] private float heSoThoiGianChoKhiGayChan = 1.6f;

    public float PreferredMinDistance => preferredMinDistance;
    public float PreferredMaxDistance => preferredMaxDistance;
    public float AttackCooldown => attackCooldown;

    /// <summary>Cooldown actually applied between shots (base field * runtime multiplier *
    /// cripple multiplier). Computed at call time so external reflection on the attackCooldown
    /// field stays intact.</summary>
    public float EffectiveCooldown
    {
        get
        {
            float heSoGayChan = DangBiGayChan ? Mathf.Max(1f, heSoThoiGianChoKhiGayChan) : 1f;
            return Mathf.Max(0.05f, attackCooldown * Mathf.Max(0.05f, cooldownMultiplier) * heSoGayChan);
        }
    }

    public bool FireAllowed => fireAllowed;

    /// <summary>True while the enemy carries a permanent cripple (queried live from the single
    /// authority, EnemyBodyStatusEffect, so no extra wiring is required on the prefab).</summary>
    public bool DangBiGayChan
    {
        get
        {
            if (trangThaiCoThe == null)
            {
                trangThaiCoThe = GetComponent<EnemyBodyStatusEffect>();
            }
            return trangThaiCoThe != null && trangThaiCoThe.DangBiGayChan;
        }
    }

    /// <summary>Damage multiplier currently applied to each projectile (squad buff * cripple).</summary>
    public float DamageMultiplierHienTai
    {
        get
        {
            float heSoGayChan = DangBiGayChan ? Mathf.Clamp01(heSoSatThuongKhiGayChan) : 1f;
            return Mathf.Max(0f, damageMultiplier) * heSoGayChan;
        }
    }

    /// <summary>True when this component has everything it needs to actually fire a projectile.</summary>
    public bool CanFire => projectilePrefab != null && firePoints != null && firePoints.Length > 0;

    /// <summary>Lifetime count of successful shots. Callers (squad relay quota) read deltas of this.</summary>
    public int TotalShotsFired { get; private set; }

    private int nextFirePointIndex;
    private float nextAttackTime;
    private bool fireAllowed = true;
    private float cooldownMultiplier = 1f;
    private float damageMultiplier = 1f;
    private EnemyBodyStatusEffect trangThaiCoThe;

    private void Awake()
    {
        if (firePoints == null || firePoints.Length == 0)
        {
            AutoFindFirePoints();
        }
    }

    private void OnDisable()
    {
        ResetModifiers();
    }

    /// <summary>Runtime fire gate used by squad relay movement (paused while moving) and cripple logic.</summary>
    public void SetFireAllowed(bool allowed)
    {
        fireAllowed = allowed;
    }

    /// <summary>Multiplier on top of attackCooldown (flanker / crippled ROF). 1 = normal.</summary>
    public void SetCooldownMultiplier(float multiplier)
    {
        cooldownMultiplier = Mathf.Max(0.05f, multiplier);
    }

    /// <summary>Multiplier on top of damage (crippled weakening). 1 = normal.</summary>
    public void SetDamageMultiplier(float multiplier)
    {
        damageMultiplier = Mathf.Max(0f, multiplier);
    }

    /// <summary>Restores normal firing (no modifiers, fire allowed).</summary>
    public void ResetModifiers()
    {
        fireAllowed = true;
        cooldownMultiplier = 1f;
        damageMultiplier = 1f;
    }

    private void AutoFindFirePoints()
    {
        Transform[] children = GetComponentsInChildren<Transform>(true);
        List<Transform> found = new List<Transform>(children.Length);

        foreach (Transform t in children)
        {
            if (t == transform)
            {
                continue;
            }
            if (t.name.ToLowerInvariant().Contains("firepoint"))
            {
                found.Add(t);
            }
        }

        // Fall back to firing from the enemy's own position rather than leaving the array empty.
        firePoints = found.Count > 0 ? found.ToArray() : new[] { transform };
    }

    /// <summary>Returns true only when a shot was actually fired this call (used by callers
    /// such as EnemyCoverController to count shots within a burst).</summary>
    public bool TryAttack(Transform target)
    {
        // Hold-fire: while any enemy holds the Player in a grapple QTE nobody may shoot.
        if (EnemyGrappleController.PlayerIsGrappled)
        {
            return false;
        }

        if (!fireAllowed)
        {
            return false;
        }
        if (target == null || Time.time < nextAttackTime || projectilePrefab == null)
        {
            return false;
        }
        if (firePoints == null || firePoints.Length == 0)
        {
            return false;
        }

        nextAttackTime = Time.time + EffectiveCooldown;

        Transform point = firePoints[nextFirePointIndex % firePoints.Length];
        nextFirePointIndex++;

        Vector3 aimPoint = target.position + Vector3.up * 1f; // aim roughly at chest height
        Vector3 dir = (aimPoint - point.position).normalized;
        if (dir.sqrMagnitude < 0.0001f)
        {
            dir = point.forward;
        }

        GameObject projectileGO = Instantiate(projectilePrefab, point.position, Quaternion.LookRotation(dir));
        if (projectileGO.TryGetComponent<Rigidbody>(out var rb))
        {
            if (rb.isKinematic)
            {
                rb.isKinematic = false;
            }
            rb.linearVelocity = dir * projectileSpeed;
        }
        projectileGO.SendMessage("SetDamage", damage * DamageMultiplierHienTai, SendMessageOptions.DontRequireReceiver);
        TotalShotsFired++;

        return true;
    }
}