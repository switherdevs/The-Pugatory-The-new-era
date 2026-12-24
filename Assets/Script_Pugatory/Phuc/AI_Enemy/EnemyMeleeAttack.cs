using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(EnemyMeleeAction))]
public class EnemyMeleeAttack : MonoBehaviour
{
    [Header("Melee AI")]
    [SerializeField] private float attackRange = 2f;
    [SerializeField] private float attackCooldown = 1.2f;

    [SerializeField] private EnemyMeleeAction meleeAction;

    public float AttackRange => attackRange;

    private float nextAttackTime;

    private void Awake()
    {
        if (meleeAction == null)
        {
            meleeAction = GetComponent<EnemyMeleeAction>();
        }
    }

    public void TryAttack(Transform target)
    {
        if (target == null || Time.time < nextAttackTime)
        {
            return;
        }

        if (meleeAction == null)
        {
            meleeAction = GetComponent<EnemyMeleeAction>();
            if (meleeAction == null)
            {
                return;
            }
        }

        if (!meleeAction.CanHitTarget(transform.position, target, attackRange))
        {
            return;
        }

        nextAttackTime = Time.time + attackCooldown;
        meleeAction.ExecuteHit(transform.position, target);
    }
}