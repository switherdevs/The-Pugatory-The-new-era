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

    public float PreferredMinDistance => preferredMinDistance;
    public float PreferredMaxDistance => preferredMaxDistance;

    private int nextFirePointIndex;
    private float nextAttackTime;

    private void Awake()
    {
        if (firePoints == null || firePoints.Length == 0)
        {
            AutoFindFirePoints();
        }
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
        if (target == null || Time.time < nextAttackTime || projectilePrefab == null)
        {
            return false;
        }
        if (firePoints == null || firePoints.Length == 0)
        {
            return false;
        }

        nextAttackTime = Time.time + attackCooldown;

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
        projectileGO.SendMessage("SetDamage", damage, SendMessageOptions.DontRequireReceiver);

        return true;
    }
}