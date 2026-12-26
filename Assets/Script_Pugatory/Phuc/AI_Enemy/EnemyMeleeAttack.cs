using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(EnemyMeleeAction))]
public class EnemyMeleeAttack : MonoBehaviour
{
    [Header("Melee AI")]
    [SerializeField] private float attackRange = 2f;
    [SerializeField] private float attackCooldown = 1.2f;

    [Header("Gay Chan (van danh can chien, tam voi tang nhe)")]
    [Tooltip("(He so nhan vao tam danh khi da gay chan vinh vien; 1.3 = voi xa hon 30% de bu cho khong the di chuyen)")]
    [Range(1f, 2.5f)]
    [SerializeField] private float heSoTamVoiKhiGayChan = 1.3f;

    [SerializeField] private EnemyMeleeAction meleeAction;

    private EnemyBodyStatusEffect trangThaiCoThe;

    /// <summary>True while the enemy carries a permanent cripple (read live from the single
    /// authority so no prefab wiring is needed).</summary>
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

    /// <summary>Effective melee reach: base range, stretched slightly while crippled so a
    /// leg-broken melee unit can still defend itself from where it fell.</summary>
    public float AttackRange
    {
        get
        {
            float heSo = DangBiGayChan ? Mathf.Max(1f, heSoTamVoiKhiGayChan) : 1f;
            return Mathf.Max(0.1f, attackRange * heSo);
        }
    }

    /// <summary>Base range as authored (used for gizmos / debug).</summary>
    public float BaseAttackRange => attackRange;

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

        if (!meleeAction.CanHitTarget(transform.position, target, AttackRange))
        {
            return;
        }

        nextAttackTime = Time.time + attackCooldown;
        meleeAction.ExecuteHit(transform.position, target);
    }
}
