using UnityEditor.Search;
using UnityEngine;

public class RangedEnemyAI : EnemyAIBase
{
    public enum FireMode { Simultaneous, Sequential }

    [Header("Ranged Combat")]
    [Tooltip("Prefab viên đạn/projectile bắn ra từ quái tầm xa.")]
    [SerializeField] private GameObject projectilePrefab;

    [Tooltip("Danh sách các điểm bắn (nòng súng/tay) của quái tầm xa.")]
    [SerializeField] private Transform[] firePoints;

    [Tooltip("Chế độ bắn: Simultaneous (bắn cùng lúc mọi điểm) hoặc Sequential (bắn luân phiên từng điểm).")]
    [SerializeField] private FireMode fireMode = FireMode.Sequential;

    [Tooltip("Tốc độ bắn tính theo số phát mỗi giây.")]
    [SerializeField] private float fireRate = 1f;

    [Tooltip("Tốc độ bay của viên đạn khi spawn (m/s).")]
    [SerializeField] private float projectileSpeed = 20f;

    [Tooltip("Sát thương truyền cho viên đạn nếu prefab có hàm nhận sát thương.")]
    [SerializeField] private float projectileDamage = 10f;

    [Tooltip("Độ cao tâm ngắm cộng thêm tính từ vị trí Player.")]
    [SerializeField] private float aimHeightOffset = 1f;

    [Tooltip("Tầm bắn tối đa. Khi Player ra ngoài tầm này, quái sẽ chuyển về trạng thái đuổi theo.")]
    [SerializeField] private float maxShootRange = 14f;

    [Tooltip("Chặn bắn nếu đường từ nòng súng tới điểm ngắm bị vật cản trong Obstacle Mask chắn.")]
    [SerializeField] private bool blockShotWhenObstructed = true;

    [Header("Ranged Gizmos")]
    [Tooltip("Màu vẽ vòng tầm bắn tối đa của quái tầm xa.")]
    [SerializeField] private Color shootRangeColor = new Color(1f, 0.25f, 0.65f, 0.85f);

    [Tooltip("Màu vẽ điểm bắn và hướng nòng của từng Fire Point.")]
    [SerializeField] private Color firePointColor = new Color(0.2f, 1f, 0.9f, 0.95f);

    private float nextFireTime;
    private int currentPointIndex;

    protected override bool IsInAttackRange()
    {
        if (playerTransform == null) return false;
        Vector3 a = transform.position;
        Vector3 b = playerTransform.position;
        a.y = 0f;
        b.y = 0f;
        return (b - a).sqrMagnitude <= maxShootRange * maxShootRange;
    }

    protected override void HandleCombatInAttackRange()
    {
        if (playerTransform == null) return;

        bool canAdv = maxShootRange > preferredDistance + distanceTolerance;
        MoveCombatSpacing(strictHoldPositionInBand: false, allowChaseOutward: canAdv);

        if (Time.time >= nextFireTime)
        {
            Shoot();
            nextFireTime = Time.time + (1f / Mathf.Max(0.01f, fireRate));
        }
    }

    private void Shoot()
    {
        if (projectilePrefab == null || firePoints == null || firePoints.Length == 0 || playerTransform == null) return;

        if (fireMode == FireMode.Simultaneous)
        {
            for (int i = 0; i < firePoints.Length; i++)
            {
                SpawnProjectile(firePoints[i]);
            }
        }
        else
        {
            for (int i = 0; i < firePoints.Length; i++)
            {
                int idx = currentPointIndex % firePoints.Length;
                currentPointIndex = (currentPointIndex + 1) % firePoints.Length;
                if (firePoints[idx] != null)
                {
                    SpawnProjectile(firePoints[idx]);
                    break;
                }
            }
        }
    }

    private void SpawnProjectile(Transform point)
    {
        if (point == null || playerTransform == null) return;

        Vector3 aimPos = playerTransform.position + Vector3.up * Mathf.Max(0f, aimHeightOffset);
        Vector3 toAim = aimPos - point.position;
        float dist = toAim.magnitude;
        if (dist <= 0.001f) return;

        Vector3 shootDir = toAim / dist;

        if (blockShotWhenObstructed)
        {
            int mask = obstacleMask.value & ~(1 << groundLayer);
            if (mask != 0 && Physics.Raycast(point.position, shootDir, out RaycastHit hit, dist, mask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.transform.root != playerTransform.root && hit.collider.transform.root != transform.root)
                {
                    return;
                }
            }
        }

        Quaternion rot = Quaternion.LookRotation(shootDir);
        GameObject proj = Instantiate(projectilePrefab, point.position, rot);

        if (proj.TryGetComponent<Rigidbody>(out Rigidbody rb))
        {
            if (rb.isKinematic)
            {
                rb.isKinematic = false;
                rb.useGravity = false;
            }
            rb.linearVelocity = shootDir * projectileSpeed;
        }

        proj.SendMessage("SetDamage", projectileDamage, SendMessageOptions.DontRequireReceiver);
        proj.SendMessage("SetOwner", transform, SendMessageOptions.DontRequireReceiver);
    }

    protected override void OnDrawGizmosSelected()
    {
        base.OnDrawGizmosSelected();
        if (!showGizmos) return;

        Gizmos.color = shootRangeColor;
        DrawHorizontalCircle(transform.position, maxShootRange, 36);

        if (firePoints != null)
        {
            Gizmos.color = firePointColor;
            for (int i = 0; i < firePoints.Length; i++)
            {
                if (firePoints[i] != null)
                {
                    Gizmos.DrawWireSphere(firePoints[i].position, 0.2f);
                    Gizmos.DrawRay(firePoints[i].position, firePoints[i].forward * 1.5f);
                }
            }
        }
    }
}
