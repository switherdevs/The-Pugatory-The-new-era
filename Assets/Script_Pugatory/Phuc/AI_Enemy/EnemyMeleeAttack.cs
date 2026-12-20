using UnityEngine;

/// <summary>
/// Melee combat only. Add this (instead of EnemyRangedAttack) to make an enemy a melee type.
/// EnemyAI drives when this is called; this script only decides whether the hit lands and
/// applies damage.
/// </summary>
[DisallowMultipleComponent]
public class EnemyMeleeAttack : MonoBehaviour
{
    [Header("Melee")]
    [SerializeField] private float attackRange = 2f;
    [SerializeField] private float attackCooldown = 1.2f;
    [SerializeField] private float damage = 10f;

    public float AttackRange => attackRange;

    private float nextAttackTime;

    public void TryAttack(Transform target)
    {
        if (target == null || Time.time < nextAttackTime)
        {
            return;
        }

        float dist = Vector3.Distance(transform.position, target.position);
        if (dist > attackRange + 0.3f) // small slack so minor positioning error doesn't whiff every hit
        {
            return;
        }

        nextAttackTime = Time.time + attackCooldown;

        target.SendMessage("TakeDamage", damage, SendMessageOptions.DontRequireReceiver);
    }
}