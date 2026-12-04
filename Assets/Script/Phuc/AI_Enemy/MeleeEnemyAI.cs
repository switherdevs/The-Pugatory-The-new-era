using UnityEngine;

public class MeleeEnemyAI : EnemyAIBase
{
    [Header("Melee Combat")]
    [Tooltip("Khoảng cách tối đa để quái cận chiến chuyển sang trạng thái tấn công.")]
    [SerializeField] private float attackRange = 2.2f;

    [Tooltip("Thời gian hồi giữa hai đòn đánh cận chiến (giây).")]
    [SerializeField] private float attackCooldown = 1.5f;

    [Tooltip("Bán kính vùng gây sát thương khi vung đòn cận chiến (mét).")]
    [SerializeField] private float attackRadius = 1f;

    [Tooltip("Sát thương mỗi cú đánh cận chiến.")]
    [SerializeField] private float meleeDamage = 15f;

    [Tooltip("Điểm tâm vùng đánh cận chiến. Nếu để trống sẽ lấy phía trước mặt quái.")]
    [SerializeField] private Transform attackPoint;

    [Header("Melee Gizmos")]
    [Tooltip("Màu vẽ vòng tầm đánh cận chiến.")]
    [SerializeField] private Color attackRangeColor = new Color(1f, 0.35f, 0.1f, 0.85f);

    [Tooltip("Màu vẽ quả cầu vùng trúng đòn cận chiến.")]
    [SerializeField] private Color hitSphereColor = new Color(1f, 0.1f, 0.1f, 0.95f);

    private readonly Collider[] meleeHitBuffer = new Collider[8];
    private float nextAttackTime;

    protected override bool IsInAttackRange()
    {
        if (playerTransform == null) return false;
        Vector3 a = transform.position;
        Vector3 b = playerTransform.position;
        a.y = 0f;
        b.y = 0f;
        return (b - a).sqrMagnitude <= attackRange * attackRange;
    }

    protected override void HandleCombatInAttackRange()
    {
        MoveWithSpacingAndAvoidance();

        if (Time.time >= nextAttackTime)
        {
            PerformMeleeAttack();
            nextAttackTime = Time.time + attackCooldown;
        }
    }

    private void PerformMeleeAttack()
    {
        Vector3 hitOrigin = attackPoint != null ? attackPoint.position : transform.position + transform.forward;
        int hitCount = Physics.OverlapSphereNonAlloc(hitOrigin, attackRadius, meleeHitBuffer, ~0, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hitCount; i++)
        {
            Collider col = meleeHitBuffer[i];
            if (col == null) continue;
            if (col.transform.root == transform.root) continue;

            bool isPlayer = (!string.IsNullOrEmpty(playerTag) && col.CompareTag(playerTag)) ||
                            (playerTransform != null && col.transform.root == playerTransform.root);

            if (isPlayer)
            {
                HealthSystem playerHealth = col.GetComponentInParent<HealthSystem>();
                if (playerHealth != null && !playerHealth.DaChet)
                {
                    playerHealth.NhanSatThuong(meleeDamage);
                }
                break;
            }
        }
    }

    protected override void OnDrawGizmosSelected()
    {
        base.OnDrawGizmosSelected();
        if (!showGizmos) return;

        Gizmos.color = attackRangeColor;
        DrawHorizontalCircle(transform.position, attackRange, 32);

        Vector3 hitOrigin = attackPoint != null ? attackPoint.position : transform.position + transform.forward;
        Gizmos.color = hitSphereColor;
        Gizmos.DrawWireSphere(hitOrigin, attackRadius);
    }
}