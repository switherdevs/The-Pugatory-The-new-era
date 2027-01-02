using UnityEngine;

[DisallowMultipleComponent]
public class EnemyMeleeAction : MonoBehaviour
{
    [Header("Melee Action")]
    [SerializeField] private float damage = 10f;
    [SerializeField] private float rangeSlack = 0.3f;

    public float Damage => damage;

    public bool CanHitTarget(Vector3 attackerPosition, Transform target, float attackRange)
    {
        if (target == null)
        {
            return false;
        }

        float dist = Vector3.Distance(attackerPosition, target.position);
        return dist <= attackRange + rangeSlack;
    }

    public void ExecuteHit(Vector3 attackerPosition, Transform target)
    {
        // Hold-melee: while any enemy holds the Player in a grapple QTE nobody may land a hit.
        if (EnemyGrappleController.PlayerIsGrappled)
        {
            return;
        }

        if (target == null)
        {
            return;
        }

        float finalDamage = damage;

        PlayerShield shield = target.GetComponentInChildren<PlayerShield>(true);
        if (shield == null)
        {
            shield = target.GetComponentInParent<PlayerShield>();
        }

        if (shield != null && shield.TryBlockIncomingHit(attackerPosition, finalDamage, out float remainingDamage))
        {
            finalDamage = remainingDamage;
            if (finalDamage <= 0f)
            {
                return;
            }
        }

        target.SendMessage("TakeDamage", finalDamage, SendMessageOptions.DontRequireReceiver);
    }
}