using UnityEngine;
using UnityEngine.AI;

public class EnemyVisionSensor : MonoBehaviour
{
    private static readonly Collider[] ScanBuffer = new Collider[24];

    [Header("Tầm Nhìn")]
    [SerializeField] private LayerMask playerLayer;
    [SerializeField] private float visionRadius = 25f;
    [Range(15f, 360f)][SerializeField] private float visionAngle = 120f;
    [SerializeField] private float loseTargetGraceTime = 2.5f;
    [SerializeField] private float scanInterval = 0.1f;
    [SerializeField] private float heightOffset = 1f;

    [Header("Núp Bụi")]
    [SerializeField] private string bushTag = "Bush";
    [SerializeField] private bool hideTargetInsideBush = true;
    [SerializeField] private float closeDetectRadius = 2f;

    [Header("Né Lựu Đạn")]
    [SerializeField] private string grenadeTag = "Grenade";
    [SerializeField] private float grenadeDangerRadius = 8.5f;
    [SerializeField] private float grenadeFleeDistance = 11f;

    [Header("Gizmos")]
    [SerializeField] private bool showGizmos = true;

    private bool isEngaged;
    private float scanTimer;
    private float loseTimer;
    private Transform currentTarget;

    public float HeightOffset { get => heightOffset; set => heightOffset = Mathf.Max(0.1f, value); }
    public LayerMask PlayerLayer { get => playerLayer; set => playerLayer = value; }
    public bool IsEngaged => isEngaged;

    public void SetEngaged(bool engaged)
    {
        isEngaged = engaged;
        if (engaged) loseTimer = loseTargetGraceTime;
    }

    public void NotifyTargetAcquired(Transform target)
    {
        currentTarget = target;
        isEngaged = target != null;
        loseTimer = target != null ? loseTargetGraceTime : 0f;
        scanTimer = scanInterval;
    }

    public void ClearTarget()
    {
        currentTarget = null;
        isEngaged = false;
        loseTimer = 0f;
    }

    public float GetCurrentVisionRadius()
    {
        float baseR = Mathf.Max(0.5f, visionRadius);
        return isEngaged ? baseR * 1.35f : baseR;
    }

    public bool TryGetGrenadeFleePoint(NavMeshAgent agent, float navSampleRadius, NavMeshPath path, out Vector3 fleePoint)
    {
        fleePoint = transform.position;
        if (string.IsNullOrWhiteSpace(grenadeTag) || grenadeDangerRadius <= 0f || agent == null || !agent.isOnNavMesh)
            return false;

        int n = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up * heightOffset, grenadeDangerRadius, ScanBuffer, ~0, QueryTriggerInteraction.Collide);
        Transform nearest = null;
        float bestD2 = float.MaxValue;

        for (int i = 0; i < n; i++)
        {
            Collider c = ScanBuffer[i];
            if (c != null && HasTagInParents(c.gameObject, grenadeTag))
            {
                float d2 = (c.transform.position - transform.position).sqrMagnitude;
                if (d2 < bestD2) { bestD2 = d2; nearest = c.transform; }
            }
        }

        if (nearest == null) return false;

        Vector3 away = transform.position - nearest.position;
        away.y = 0f;
        away = away.sqrMagnitude < 0.001f ? -transform.forward : away.normalized;

        float dist = Mathf.Max(4f, grenadeFleeDistance);
        for (int i = 0; i < 8; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, 45f * i, 0f) * away;
            if (NavMesh.SamplePosition(transform.position + dir * dist, out NavMeshHit hit, navSampleRadius, NavMesh.AllAreas) &&
                agent.CalculatePath(hit.position, path) && path.status == NavMeshPathStatus.PathComplete)
            {
                fleePoint = hit.position;
                return true;
            }
        }

        return false;
    }

    public bool TickScan(float dt, Transform currentAiTarget, out Transform foundTarget, out bool isFreshTarget, out bool lostTarget)
    {
        foundTarget = currentAiTarget;
        isFreshTarget = false;
        lostTarget = false;

        if (currentAiTarget == null)
        {
            currentTarget = null;
            isEngaged = false;
        }
        else
        {
            currentTarget = currentAiTarget;
        }

        scanTimer -= dt;
        if (scanTimer > 0f) return false;

        scanTimer = Mathf.Max(0.02f, scanInterval);
        Transform best = FindBestVisibleTarget();

        if (best != null)
        {
            isFreshTarget = currentTarget != best || !isEngaged;
            currentTarget = best;
            foundTarget = best;
            isEngaged = true;
            loseTimer = Mathf.Max(0.1f, loseTargetGraceTime);
            return true;
        }

        if (currentTarget != null)
        {
            loseTimer -= scanTimer;
            if (loseTimer <= 0f)
            {
                currentTarget = null;
                foundTarget = null;
                isEngaged = false;
                lostTarget = true;
                return true;
            }
        }

        return false;
    }

    private Transform FindBestVisibleTarget()
    {
        Vector3 eyePos = transform.position + Vector3.up * heightOffset;
        float radius = GetCurrentVisionRadius();
        Vector3 flatForward = new Vector3(transform.forward.x, 0f, transform.forward.z);
        if (flatForward.sqrMagnitude < 0.0001f) flatForward = Vector3.forward;
        flatForward.Normalize();

        float halfAngle = Mathf.Clamp(visionAngle, 15f, 360f) * 0.5f;
        int count = Physics.OverlapSphereNonAlloc(eyePos, radius, ScanBuffer, playerLayer, QueryTriggerInteraction.Collide);

        Transform best = null;
        float bestDistSqr = radius * radius;
        float closeDistSqr = Mathf.Max(0f, closeDetectRadius) * Mathf.Max(0f, closeDetectRadius);

        for (int i = 0; i < count; i++)
        {
            Collider col = ScanBuffer[i];
            if (col == null) continue;
            Transform candidate = col.transform;
            if (candidate == transform || candidate.IsChildOf(transform)) continue;
            if (Mathf.Abs(candidate.position.y - eyePos.y) > 4f) continue;

            Vector3 flatDelta = new Vector3(candidate.position.x - transform.position.x, 0f, candidate.position.z - transform.position.z);
            float distSqr = flatDelta.sqrMagnitude;
            if (distSqr > bestDistSqr) continue;

            bool isClose = distSqr <= closeDistSqr;
            if (!isEngaged && !isClose && halfAngle < 179.5f && distSqr > 0.0001f)
            {
                if (Vector3.Angle(flatForward, flatDelta.normalized) > halfAngle) continue;
            }

            if (!isClose && hideTargetInsideBush && IsInsideBush(candidate)) continue;

            bestDistSqr = distSqr;
            best = candidate;
        }

        return best;
    }

    private bool IsInsideBush(Transform targetTransform)
    {
        if (targetTransform == null || string.IsNullOrWhiteSpace(bushTag)) return false;
        int hitCount = Physics.OverlapSphereNonAlloc(targetTransform.position + Vector3.up * 0.6f, 0.45f, ScanBuffer, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < hitCount; i++)
        {
            Collider c = ScanBuffer[i];
            if (c == null || c.transform == targetTransform || c.transform.IsChildOf(targetTransform)) continue;
            if (HasTagInParents(c.gameObject, bushTag)) return true;
        }
        return false;
    }

    private static bool HasTagInParents(GameObject go, string tag)
    {
        if (go == null || string.IsNullOrWhiteSpace(tag)) return false;
        for (Transform t = go.transform; t != null; t = t.parent)
        {
            if (t.gameObject.CompareTag(tag)) return true;
        }
        return false;
    }

    private void OnDrawGizmosSelected()
    {
        if (!showGizmos) return;
        Vector3 center = transform.position + Vector3.up * Mathf.Max(0f, heightOffset);
        Gizmos.color = isEngaged ? Color.red : Color.yellow;
        Gizmos.DrawWireSphere(center, GetCurrentVisionRadius());

        if (grenadeDangerRadius > 0f)
        {
            Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.85f);
            Gizmos.DrawWireSphere(center, grenadeDangerRadius);
        }
    }
}