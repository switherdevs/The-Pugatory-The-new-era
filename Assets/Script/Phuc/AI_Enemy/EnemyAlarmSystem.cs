using UnityEngine;

[RequireComponent(typeof(EnemyAIBase))]
public class EnemyAlarmSystem : MonoBehaviour
{
    [Header("Vòng Tròn Báo Động Chung")]
    [Tooltip("Bán kính vòng tròn báo động chung cho mọi loại báo động (mặc định rộng).")]
    [SerializeField] private float alertRadius = 25f;

    [Tooltip("Thời gian hồi chung giữa các lần nhận/phát báo động để tránh chồng chéo (mặc định 5 giây).")]
    [SerializeField] private float alertCooldown = 5f;

    [Tooltip("Chu kỳ quét vòng tròn báo động để 'la làng' khi quái đang trong trạng thái rượt đuổi (giây).")]
    [SerializeField] private float chaseShoutInterval = 1.25f;

    [Header("Báo Động Khi Bị Thương (Cách 2)")]
    [Tooltip("Số lượng quái gần nhất chạy tới kiểm tra con quái bị thương.")]
    [SerializeField] private int nearestAlliesToInspect = 2;

    [Tooltip("Thời gian con bị thương đứng yên và quái kiểm tra quan sát trước khi quay lại tuần tra (giây).")]
    [SerializeField] private float woundedInspectDuration = 10f;

    [Header("Gizmos Báo Động")]
    [SerializeField] private bool showAlarmGizmos = true;
    [SerializeField] private Color alarmRadiusColor = new Color(1f, 0.2f, 0.2f, 0.65f);

    private static readonly Collider[] sharedAllyScanBuffer = new Collider[48];
    private static readonly EnemyAlarmSystem[] nearestAlarmBuffer = new EnemyAlarmSystem[8];
    private static readonly float[] nearestDistSqrBuffer = new float[8];

    private EnemyAIBase ownerAI;
    private HealthSystem ownerHealth;
    private float alertLockUntilTime;
    private float nextChaseShoutTime;

    public float AlertRadius => alertRadius;
    public bool IsAlertLocked => Time.time < alertLockUntilTime;

    private void Awake()
    {
        ownerAI = GetComponent<EnemyAIBase>();
        ownerHealth = GetComponentInParent<HealthSystem>();
    }

    private void Update()
    {
        if (ownerAI == null || !ownerAI.enabled) return;
        if (ownerHealth != null && ownerHealth.DaChet) return;

        if (ownerAI.CurrentState == EnemyAIBase.EnemyState.Chase ||
            ownerAI.CurrentState == EnemyAIBase.EnemyState.Attack)
        {
            if (Time.time >= nextChaseShoutTime)
            {
                nextChaseShoutTime = Time.time + Mathf.Max(0.25f, chaseShoutInterval);
                BroadcastChaseAlertFromPursuit();
            }
        }
    }

    /// <summary>
    /// Cách 1: Gọi từ script di chuyển, chạy hoặc bắn súng để phát báo động âm thanh tại vị trí nguồn âm.
    /// </summary>
    public static void TriggerSoundAlert(Vector3 soundSourcePos, float customRadius = -1f)
    {
        if (float.IsNaN(soundSourcePos.x) || float.IsNaN(soundSourcePos.y) || float.IsNaN(soundSourcePos.z)) return;

        float queryRadius = customRadius > 0f ? customRadius : 35f;
        int hitCount = Physics.OverlapSphereNonAlloc(soundSourcePos, queryRadius, sharedAllyScanBuffer, ~0, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hitCount; i++)
        {
            Collider col = sharedAllyScanBuffer[i];
            if (col == null) continue;

            EnemyAlarmSystem alarm = col.GetComponentInParent<EnemyAlarmSystem>();
            if (alarm == null || alarm.ownerAI == null || !alarm.ownerAI.enabled) continue;
            if (alarm.ownerHealth != null && alarm.ownerHealth.DaChet) continue;

            float effectiveRadius = customRadius > 0f ? customRadius : alarm.alertRadius;
            Vector3 flatDiff = alarm.transform.position - soundSourcePos;
            flatDiff.y = 0f;
            if (flatDiff.sqrMagnitude > effectiveRadius * effectiveRadius) continue;

            alarm.ReceiveSoundAlert(soundSourcePos);
        }
    }

    /// <summary>
    /// Cách 2: Kích hoạt khi quái bị thương (tự động gọi từ HealthSystem).
    /// </summary>
    public void TriggerWoundedAlert()
    {
        if (ownerAI == null || !ownerAI.enabled) return;
        if (ownerHealth != null && ownerHealth.DaChet) return;
        if (ownerAI.IsInPursuitState) return;
        if (IsAlertLocked) return;

        LockAlertCooldown();
        ownerAI.HoldPositionForWounded(woundedInspectDuration);

        int maxInspectors = Mathf.Clamp(nearestAlliesToInspect, 1, nearestAlarmBuffer.Length);
        for (int i = 0; i < maxInspectors; i++)
        {
            nearestAlarmBuffer[i] = null;
            nearestDistSqrBuffer[i] = float.MaxValue;
        }

        int mask = ownerAI.EnemyLayerMask.value != 0 ? ownerAI.EnemyLayerMask.value : ~0;
        int count = Physics.OverlapSphereNonAlloc(transform.position, alertRadius, sharedAllyScanBuffer, mask, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider col = sharedAllyScanBuffer[i];
            if (col == null) continue;

            EnemyAlarmSystem allyAlarm = col.GetComponentInParent<EnemyAlarmSystem>();
            if (allyAlarm == null || allyAlarm == this) continue;
            if (allyAlarm.ownerAI == null || !allyAlarm.ownerAI.enabled) continue;
            if (allyAlarm.ownerHealth != null && allyAlarm.ownerHealth.DaChet) continue;
            if (allyAlarm.ownerAI.IsInPursuitState || allyAlarm.IsAlertLocked) continue;

            bool alreadyAdded = false;
            for (int j = 0; j < maxInspectors; j++)
            {
                if (nearestAlarmBuffer[j] == allyAlarm)
                {
                    alreadyAdded = true;
                    break;
                }
            }
            if (alreadyAdded) continue;

            float distSqr = (allyAlarm.transform.position - transform.position).sqrMagnitude;
            for (int slot = 0; slot < maxInspectors; slot++)
            {
                if (distSqr < nearestDistSqrBuffer[slot])
                {
                    for (int shift = maxInspectors - 1; shift > slot; shift--)
                    {
                        nearestAlarmBuffer[shift] = nearestAlarmBuffer[shift - 1];
                        nearestDistSqrBuffer[shift] = nearestDistSqrBuffer[shift - 1];
                    }
                    nearestAlarmBuffer[slot] = allyAlarm;
                    nearestDistSqrBuffer[slot] = distSqr;
                    break;
                }
            }
        }

        for (int i = 0; i < maxInspectors; i++)
        {
            if (nearestAlarmBuffer[i] != null)
            {
                nearestAlarmBuffer[i].ReceiveInspectWoundedOrder(transform.position, woundedInspectDuration);
            }
        }
    }

    /// <summary>
    /// Cách 3: Kích hoạt ngay khi quái phát hiện Player trong vùng nhìn.
    /// </summary>
    public void TriggerPlayerSpottedAlert(Transform targetPlayer)
    {
        if (ownerAI == null || !ownerAI.enabled || targetPlayer == null) return;
        if (ownerHealth != null && ownerHealth.DaChet) return;
        if (IsAlertLocked) return;

        LockAlertCooldown();
        BroadcastPursuitToNearbyAllies(targetPlayer);
    }

    private void BroadcastChaseAlertFromPursuit()
    {
        if (ownerAI == null || ownerAI.PlayerTransform == null) return;
        BroadcastPursuitToNearbyAllies(ownerAI.PlayerTransform);
    }

    private void BroadcastPursuitToNearbyAllies(Transform targetPlayer)
    {
        if (targetPlayer == null || ownerAI == null) return;

        int mask = ownerAI.EnemyLayerMask.value != 0 ? ownerAI.EnemyLayerMask.value : ~0;
        int count = Physics.OverlapSphereNonAlloc(transform.position, alertRadius, sharedAllyScanBuffer, mask, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider col = sharedAllyScanBuffer[i];
            if (col == null) continue;

            EnemyAlarmSystem allyAlarm = col.GetComponentInParent<EnemyAlarmSystem>();
            if (allyAlarm == null || allyAlarm == this) continue;
            if (allyAlarm.ownerAI == null || !allyAlarm.ownerAI.enabled) continue;
            if (allyAlarm.ownerHealth != null && allyAlarm.ownerHealth.DaChet) continue;
            if (allyAlarm.ownerAI.IsInPursuitState || allyAlarm.IsAlertLocked) continue;

            allyAlarm.ReceivePursuitAlert(targetPlayer);
        }
    }

    private void ReceiveSoundAlert(Vector3 soundSourcePos)
    {
        if (ownerAI == null || ownerAI.IsInPursuitState || IsAlertLocked) return;
        LockAlertCooldown();
        ownerAI.InvestigateAlertLocation(soundSourcePos, holdAtDestinationDuration: 3f, chaseSpeed: true);
    }

    private void ReceiveInspectWoundedOrder(Vector3 woundedAllyPos, float inspectDuration)
    {
        if (ownerAI == null || ownerAI.IsInPursuitState || IsAlertLocked) return;
        LockAlertCooldown();
        ownerAI.InvestigateAlertLocation(woundedAllyPos, holdAtDestinationDuration: inspectDuration, chaseSpeed: true);
    }

    private void ReceivePursuitAlert(Transform targetPlayer)
    {
        if (ownerAI == null || ownerAI.IsInPursuitState || IsAlertLocked) return;
        LockAlertCooldown();
        ownerAI.SetTarget(targetPlayer);
    }

    private void LockAlertCooldown()
    {
        alertLockUntilTime = Time.time + Mathf.Max(0.1f, alertCooldown);
    }

    private void OnDrawGizmosSelected()
    {
        if (!showAlarmGizmos) return;
        Gizmos.color = alarmRadiusColor;
        float step = (Mathf.PI * 2f) / 40f;
        Vector3 prev = transform.position + new Vector3(alertRadius, 0f, 0f);
        for (int i = 1; i <= 40; i++)
        {
            float a = step * i;
            Vector3 next = transform.position + new Vector3(Mathf.Cos(a) * alertRadius, 0f, Mathf.Sin(a) * alertRadius);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
}