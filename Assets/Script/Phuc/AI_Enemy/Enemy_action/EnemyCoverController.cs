using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Optional cover behavior for ranged enemies: finds a nearby obstacle that blocks line of
/// sight to the player, moves behind it, waits, steps out just far enough to get a clear shot,
/// fires a burst, steps back into hiding, and repeats. Attach alongside EnemyRangedAttack on
/// any enemy that should use cover; an enemy without this component behaves exactly as before
/// (plain kiting from EnemyAI). Cover search uses only colliders that already block
/// EnemyTargetSensor's own line-of-sight raycast, so no extra layer/tag setup is required.
///
/// Orchestration note: EnemyAI calls TickCover(target) from its Chase/Attack handling. While
/// this returns true, it is fully driving movement (via EnemyNavMover) and combat (via
/// EnemyRangedAttack) for this enemy; EnemyAI's own chase/attack logic is skipped that frame.
/// Returning false (no cover found, or cover no longer usable) hands control straight back to
/// EnemyAI's existing kiting behavior — nothing extra needs to run for that fallback.
/// </summary>
[RequireComponent(typeof(EnemyTargetSensor))]
[RequireComponent(typeof(EnemyNavMover))]
[RequireComponent(typeof(EnemyRangedAttack))]
[DisallowMultipleComponent]
public class EnemyCoverController : MonoBehaviour
{
    [Header("Cover Search")]
    [Tooltip("How far around the enemy to look for obstacles to hide behind.")]
    [SerializeField] private float searchRadius = 12f;
    [Tooltip("Minimum time between search attempts (whether or not one succeeds), so a failed search isn't retried every frame.")]
    [SerializeField] private float searchCooldown = 1.5f;
    [Tooltip("Extra distance kept past an obstacle's edge when standing behind it.")]
    [SerializeField] private float obstacleClearance = 0.6f;
    [Tooltip("How far to step out from the hide point to get a clear shot.")]
    [SerializeField] private float peekOffset = 0.8f;
    [Tooltip("Minimum distance kept from a hide point another enemy is already using.")]
    [SerializeField] private float claimRadius = 1.5f;
    [Tooltip("Eye height used for this controller's own visibility checks (should roughly match EnemyTargetSensor's).")]
    [SerializeField] private float eyeHeight = 1.6f;

    [Header("Peek & Fire Cycle")]
    [Tooltip("Number of shots fired per 'pop out' before ducking back into cover.")]
    [SerializeField] private int shotsPerBurst = 3;
    [SerializeField] private float minHideTime = 1f;
    [SerializeField] private float maxHideTime = 2.5f;
    [Tooltip("Safety cap: duck back into cover if a burst takes longer than shotsPerBurst * this many seconds (e.g. attack cooldown is slow).")]
    [SerializeField] private float maxSecondsPerBurstShot = 1.2f;

    [Header("Gizmos")]
    [Tooltip("Bat/tat hien thi Gizmos tim cho nup va diem nup/ban trong Scene.")]
    [SerializeField] private bool showGizmos = true;
    [Tooltip("Bat de hien thi Gizmos ngay ca khi khong chon quai.")]
    [SerializeField] private bool showGizmosAlways = false;

    private enum CoverPhase { MovingToHide, Hidden, Peeking }

    private static readonly List<EnemyCoverController> s_activeUsers = new List<EnemyCoverController>();
    private static readonly Collider[] s_obstacleBuffer = new Collider[12];
    private static readonly Vector3[] s_ringDirections =
    {
        new Vector3(0, 0, 1), new Vector3(1, 0, 1).normalized, new Vector3(1, 0, 0), new Vector3(1, 0, -1).normalized,
        new Vector3(0, 0, -1), new Vector3(-1, 0, -1).normalized, new Vector3(-1, 0, 0), new Vector3(-1, 0, 1).normalized
    };

    private EnemyTargetSensor sensor;
    private EnemyNavMover mover;
    private EnemyRangedAttack rangedAttack;

    private bool hasCover;
    private CoverPhase phase;
    private Vector3 hidePoint;
    private Vector3 peekPoint;
    private float nextSearchTime;
    private float hideTimer;
    private float hideDurationTarget;
    private int shotsFiredThisBurst;
    private float peekExposedTimer;

    private void Awake()
    {
        sensor = GetComponent<EnemyTargetSensor>();
        mover = GetComponent<EnemyNavMover>();
        rangedAttack = GetComponent<EnemyRangedAttack>();
    }

    private void OnEnable()
    {
        if (!s_activeUsers.Contains(this))
        {
            s_activeUsers.Add(this);
        }
    }

    private void OnDisable()
    {
        s_activeUsers.Remove(this);
        hasCover = false;
    }

    /// <summary>
    /// Drives one frame of cover behavior. Returns true while it is handling movement and
    /// combat itself (caller should skip its own chase/attack logic that frame); false means
    /// there is no usable cover right now and the caller should fall back to its normal
    /// ranged behavior.
    /// </summary>
    public bool TickCover(Transform target)
    {
        if (target == null)
        {
            return false;
        }

        if (!hasCover)
        {
            return TryAcquireCover(target);
        }

        switch (phase)
        {
            case CoverPhase.MovingToHide: return RunMovingToHide(target);
            case CoverPhase.Hidden: return RunHidden(target);
            case CoverPhase.Peeking: return RunPeeking(target);
            default: return false;
        }
    }

    private bool TryAcquireCover(Transform target)
    {
        if (Time.time < nextSearchTime)
        {
            return false;
        }

        float distToTarget = Vector3.Distance(transform.position, target.position);
        if (distToTarget > rangedAttack.PreferredMaxDistance * 1.5f)
        {
            // Still far away: let EnemyAI's normal chase close the gap first instead of
            // spending a search (and its cooldown) on a point we'd have to walk a long way to.
            return false;
        }

        nextSearchTime = Time.time + searchCooldown;

        if (!FindCoverPoint(target, out hidePoint, out peekPoint))
        {
            return false;
        }

        hasCover = true;
        phase = CoverPhase.MovingToHide;
        return RunMovingToHide(target);
    }

    private bool RunMovingToHide(Transform target)
    {
        if (!mover.MoveTo(hidePoint))
        {
            ReleaseCover();
            return false;
        }

        FaceDirection(target.position);

        if (mover.ReachedDestination)
        {
            mover.Stop();
            phase = CoverPhase.Hidden;
            hideTimer = 0f;
            hideDurationTarget = Random.Range(minHideTime, maxHideTime);
        }
        return true;
    }

    private bool RunHidden(Transform target)
    {
        mover.Stop();
        hideTimer += Time.deltaTime;

        if (hideTimer < hideDurationTarget)
        {
            return true;
        }

        if (!IsHidePointStillValid(target))
        {
            ReleaseCover();
            return false;
        }

        shotsFiredThisBurst = 0;
        peekExposedTimer = 0f;
        phase = CoverPhase.Peeking;
        return true;
    }

    private bool RunPeeking(Transform target)
    {
        float distToTarget = Vector3.Distance(transform.position, target.position);
        if (distToTarget < rangedAttack.PreferredMinDistance)
        {
            // Player closed the distance too much: let EnemyAI's existing "too close, back
            // away" logic handle it instead of fighting over movement with this controller.
            ReleaseCover();
            return false;
        }

        mover.MoveTo(peekPoint);
        FaceDirection(target.position);
        peekExposedTimer += Time.deltaTime;

        bool atPeek = mover.ReachedDestination;
        if (atPeek && sensor.HasLineOfSight)
        {
            if (rangedAttack.TryAttack(target))
            {
                shotsFiredThisBurst++;
            }
        }

        bool burstDone = shotsFiredThisBurst >= Mathf.Max(1, shotsPerBurst);
        bool exposedTooLong = peekExposedTimer >= Mathf.Max(1f, shotsPerBurst * maxSecondsPerBurstShot);
        bool lostSightAtPeek = atPeek && !sensor.HasLineOfSight;

        if (burstDone || exposedTooLong || lostSightAtPeek)
        {
            phase = CoverPhase.Hidden;
            hideTimer = 0f;
            hideDurationTarget = Random.Range(minHideTime, maxHideTime);
        }

        return true;
    }

    private void ReleaseCover()
    {
        hasCover = false;
    }

    private void FaceDirection(Vector3 targetPosition)
    {
        Vector3 dir = targetPosition - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f)
        {
            return;
        }
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 10f * Time.deltaTime);
    }

    private bool IsHidePointStillValid(Transform target)
    {
        // The hide point must still break line of sight, and the peek point must still offer
        // a clear shot — both can change if the player repositions while we were waiting.
        return HasLineOfSightBetween(hidePoint, target.position, blockedExpected: true)
            && HasLineOfSightBetween(peekPoint, target.position, blockedExpected: false);
    }

    private bool HasLineOfSightBetween(Vector3 fromGround, Vector3 toGround, bool blockedExpected)
    {
        Vector3 origin = fromGround + Vector3.up * eyeHeight;
        Vector3 targetPoint = toGround + Vector3.up * (eyeHeight * 0.5f);
        Vector3 toTarget = targetPoint - origin;
        float dist = toTarget.magnitude;

        if (dist <= 0.05f)
        {
            return !blockedExpected;
        }

        bool blocked = Physics.Raycast(origin, toTarget / dist, dist, sensor.ObstacleMask, QueryTriggerInteraction.Ignore);
        return blocked == blockedExpected;
    }

    private bool FindCoverPoint(Transform target, out Vector3 hide, out Vector3 peek)
    {
        hide = default;
        peek = default;

        int count = Physics.OverlapSphereNonAlloc(transform.position, searchRadius, s_obstacleBuffer, sensor.ObstacleMask, QueryTriggerInteraction.Ignore);

        bool found = false;
        float bestTravelCost = float.MaxValue;
        Vector3 bestHide = default, bestPeek = default;

        for (int i = 0; i < count; i++)
        {
            Collider col = s_obstacleBuffer[i];
            if (col == null)
            {
                continue;
            }

            Bounds bounds = col.bounds;
            Vector3 center = bounds.center;
            float ringRadius = Mathf.Max(bounds.extents.x, bounds.extents.z) + obstacleClearance;

            for (int d = 0; d < s_ringDirections.Length; d++)
            {
                Vector3 candidateHide = center + s_ringDirections[d] * ringRadius;

                if (!NavMesh.SamplePosition(candidateHide, out NavMeshHit hideHit, obstacleClearance + 1f, NavMesh.AllAreas))
                {
                    continue;
                }
                candidateHide = hideHit.position;

                if (!HasLineOfSightBetween(candidateHide, target.position, blockedExpected: true))
                {
                    continue; // this spot doesn't actually hide us from the player
                }

                if (IsClaimedByOther(candidateHide))
                {
                    continue;
                }

                Vector3 towardTarget = target.position - candidateHide;
                towardTarget.y = 0f;
                if (towardTarget.sqrMagnitude < 0.0001f)
                {
                    continue;
                }
                towardTarget.Normalize();

                Vector3 candidatePeek = candidateHide + towardTarget * peekOffset;
                if (!NavMesh.SamplePosition(candidatePeek, out NavMeshHit peekHit, peekOffset + 0.5f, NavMesh.AllAreas))
                {
                    continue;
                }
                candidatePeek = peekHit.position;

                if (!HasLineOfSightBetween(candidatePeek, target.position, blockedExpected: false))
                {
                    continue; // stepping out here still wouldn't give a clear shot
                }

                float peekDistToTarget = Vector3.Distance(candidatePeek, target.position);
                if (peekDistToTarget < rangedAttack.PreferredMinDistance || peekDistToTarget > rangedAttack.PreferredMaxDistance)
                {
                    continue;
                }

                float travelCost = Vector3.Distance(transform.position, candidateHide);
                if (travelCost < bestTravelCost)
                {
                    bestTravelCost = travelCost;
                    bestHide = candidateHide;
                    bestPeek = candidatePeek;
                    found = true;
                }
            }
        }

        if (found)
        {
            hide = bestHide;
            peek = bestPeek;
        }
        return found;
    }

    private bool IsClaimedByOther(Vector3 point)
    {
        for (int i = 0; i < s_activeUsers.Count; i++)
        {
            EnemyCoverController other = s_activeUsers[i];
            if (other == null || other == this || !other.hasCover)
            {
                continue;
            }
            if (Vector3.Distance(other.hidePoint, point) < claimRadius)
            {
                return true;
            }
        }
        return false;
    }

    private void OnDrawGizmos()
    {
        if (!showGizmos || !showGizmosAlways)
        {
            return;
        }
        DrawCoverGizmos(alphaScale: 0.5f);
    }

    private void OnDrawGizmosSelected()
    {
        if (!showGizmos)
        {
            return;
        }
        DrawCoverGizmos(alphaScale: 1f);
    }

    private void DrawCoverGizmos(float alphaScale)
    {
        float s = Mathf.Clamp01(alphaScale);

        Gizmos.color = new Color(0.15f, 0.75f, 1f, 0.45f * s);
        DrawHorizontalCircleGizmo(transform.position, Mathf.Max(0.5f, searchRadius), 48);

        if (!hasCover)
        {
            return;
        }

        Vector3 hideRaised = hidePoint + Vector3.up * 0.15f;
        Vector3 peekRaised = peekPoint + Vector3.up * 0.15f;
        Vector3 selfRaised = transform.position + Vector3.up * 0.15f;

        Gizmos.color = new Color(0.1f, 0.6f, 1f, 0.9f * s);
        Gizmos.DrawSphere(hideRaised, 0.22f);
        DrawHorizontalCircleGizmo(hidePoint, Mathf.Max(0.1f, claimRadius), 24);

        Gizmos.color = new Color(1f, 0.85f, 0.1f, 0.9f * s);
        Gizmos.DrawSphere(peekRaised, 0.22f);
        Gizmos.DrawLine(hideRaised, peekRaised);

        Vector3 activeDest = phase == CoverPhase.Peeking ? peekRaised : hideRaised;
        Gizmos.color = new Color(0.35f, 1f, 0.65f, 0.85f * s);
        Gizmos.DrawLine(selfRaised, activeDest);

        if (sensor != null && sensor.CurrentTarget != null)
        {
            Vector3 aimPoint = sensor.CurrentTarget.position + Vector3.up * (eyeHeight * 0.5f);
            Gizmos.color = new Color(1f, 0.35f, 0.25f, 0.75f * s);
            Gizmos.DrawLine(peekPoint + Vector3.up * eyeHeight, aimPoint);
        }
    }

    private static void DrawHorizontalCircleGizmo(Vector3 center, float radius, int segments)
    {
        if (radius <= 0.01f)
        {
            return;
        }

        int safeSegments = Mathf.Max(12, segments);
        float step = (Mathf.PI * 2f) / safeSegments;
        Vector3 basePos = new Vector3(center.x, center.y + 0.07f, center.z);

        Vector3 prev = basePos + new Vector3(Mathf.Cos(0f) * radius, 0f, Mathf.Sin(0f) * radius);
        for (int i = 1; i <= safeSegments; i++)
        {
            float rad = i * step;
            Vector3 next = basePos + new Vector3(Mathf.Cos(rad) * radius, 0f, Mathf.Sin(rad) * radius);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
}