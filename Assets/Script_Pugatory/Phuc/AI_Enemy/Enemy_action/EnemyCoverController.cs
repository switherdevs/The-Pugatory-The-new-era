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

    private const int ObstacleBufferSize = 24;
    private const float MinEffectiveSearchRadius = 12f;
    private const float MaxEffectiveSearchRadius = 26f;

    private static readonly List<EnemyCoverController> s_activeUsers = new List<EnemyCoverController>();
    private static readonly Collider[] s_obstacleBuffer = new Collider[ObstacleBufferSize];
    private const int RescueRayBufferSize = 16;
    private static readonly RaycastHit[] s_rescueRayBuffer = new RaycastHit[RescueRayBufferSize];
    private const int EnclosingSeenSize = 16;
    private static readonly Collider[] s_enclosingSeen = new Collider[EnclosingSeenSize];
    private static NavMeshPath s_rescuePath;
    private static readonly Vector3[] s_rescueCorners = new Vector3[16];
    private static readonly Vector3[] s_ringDirections =
    {
        new Vector3(0, 0, 1), new Vector3(1, 0, 1).normalized, new Vector3(1, 0, 0), new Vector3(1, 0, -1).normalized,
        new Vector3(0, 0, -1), new Vector3(-1, 0, -1).normalized, new Vector3(-1, 0, 0), new Vector3(-1, 0, 1).normalized
    };

    private EnemyTargetSensor sensor;
    private EnemyNavMover mover;
    private EnemyRangedAttack rangedAttack;
    private NavMeshPath travelPath;
    private EnemyAI enemyAI;
    private bool isMedic;
    private readonly Vector3[] travelCorners = new Vector3[8];

    private bool hasCover;
    private CoverPhase phase;
    private Vector3 hidePoint;
    private Vector3 peekPoint;
    private float nextSearchTime;
    private float hideTimer;
    private float hideDurationTarget;
    private int shotsFiredThisBurst;
    private float peekExposedTimer;

    public bool HasCover => hasCover;

    public Vector3 HidePoint => hidePoint;

    public Vector3 PeekPoint => peekPoint;

    /// <summary>Effective radius actually used for obstacle scanning: at least the serialized
    /// searchRadius, but stretched to the weapon's engagement envelope so a long-range unit
    /// still finds cover instead of giving up. Clamped to keep the overlap query cheap.</summary>
    public float EffectiveSearchRadius
    {
        get
        {
            float weaponDriven = rangedAttack != null ? rangedAttack.PreferredMaxDistance * 0.45f : 0f;
            return Mathf.Clamp(Mathf.Max(searchRadius, weaponDriven), MinEffectiveSearchRadius, MaxEffectiveSearchRadius);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        s_activeUsers.Clear();
        s_reservations.Clear();
        System.Array.Clear(s_obstacleBuffer, 0, s_obstacleBuffer.Length);
        System.Array.Clear(s_rescueRayBuffer, 0, s_rescueRayBuffer.Length);
        System.Array.Clear(s_enclosingSeen, 0, s_enclosingSeen.Length);
        s_rescuePath = null;
    }

    private void Awake()
    {
        sensor = GetComponent<EnemyTargetSensor>();
        mover = GetComponent<EnemyNavMover>();
        rangedAttack = GetComponent<EnemyRangedAttack>();
        enemyAI = GetComponent<EnemyAI>();
        isMedic = GetComponent<EnemyMedicController>() != null || (enemyAI != null && enemyAI.IsMedic);
        travelPath = new NavMeshPath();
        if (isMedic)
        {
            enabled = false; // medics run their own channel and must never enter cover bursts
        }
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
        ReleaseReservation(this);
    }

    /// <summary>
    /// Drives one frame of cover behavior. Returns true while it is handling movement and
    /// combat itself (caller should skip its own chase/attack logic that frame); false means
    /// there is no usable cover right now and the caller should fall back to its normal
    /// ranged behavior.
    /// </summary>
    public bool TickCover(Transform target)
    {
        if (target == null || isMedic || (enemyAI != null && enemyAI.IsMedic))
        {
            return false;
        }

        // Gay chan vinh vien = khoa di chuyen: khong tim cover, khong chay vao hide/peek point.
        // Tra ve false de EnemyAI tu xu ly (HandleCrippledHold: dung yen + tu ve).
        if (enemyAI != null && enemyAI.IsCrippled)
        {
            if (hasCover)
            {
                AbandonCover();
            }
            return false;
        }

        // Release cover the moment the player leaves the engagement envelope: staying pinned
        // behind a wall we can no longer shoot past just looks broken, and the owner wants
        // EnemyAI's Chase to take over and close the distance again.
        if (hasCover && rangedAttack != null)
        {
            float dist = Vector3.Distance(transform.position, target.position);
            if (dist > rangedAttack.PreferredMaxDistance)
            {
                ReleaseCover();
                return false;
            }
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

    /// <summary>
    /// Public release used by external owners (squad relay / rescue pairing) that take over
    /// movement, so the controller does not resume a stale hide point later.
    /// </summary>
    public void AbandonCover()
    {
        hasCover = false;
        hideTimer = 0f;
        shotsFiredThisBurst = 0;
        peekExposedTimer = 0f;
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

        float scanRadius = EffectiveSearchRadius;
        int count = Physics.OverlapSphereNonAlloc(transform.position, scanRadius, s_obstacleBuffer, sensor.ObstacleMask, QueryTriggerInteraction.Ignore);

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

                if (Vector3.Distance(candidateHide, transform.position) > scanRadius + 1f)
                {
                    continue; // ring candidates can drift outside the scan sphere on huge colliders
                }

                if (!HasLineOfSightBetween(candidateHide, target.position, blockedExpected: true))
                {
                    continue; // this spot doesn't actually hide us from the player
                }

                if (IsClaimedByOther(candidateHide) || IsReservedByOther(candidateHide, this))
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

                float travelCost = ComputeTravelCost(candidateHide);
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

    /// <summary>
    /// Real walking distance to a candidate hide point. Straight-line distance picks spots on the
    /// far side of a wall the agent then has to walk all the way around, so prefer the NavMesh
    /// path length when one exists and fall back to the straight line only if pathing fails.
    /// </summary>
    private float ComputeTravelCost(Vector3 candidate)
    {
        float straight = Vector3.Distance(transform.position, candidate);
        if (travelPath == null)
        {
            return straight;
        }

        if (!NavMesh.CalculatePath(transform.position, candidate, NavMesh.AllAreas, travelPath))
        {
            return straight;
        }

        if (travelPath.status == NavMeshPathStatus.PathInvalid)
        {
            return straight;
        }

        float pathLength = 0f;
        int cornerCount = travelPath.GetCornersNonAlloc(travelCorners);
        for (int i = 1; i < cornerCount; i++)
        {
            pathLength += Vector3.Distance(travelCorners[i - 1], travelCorners[i]);
        }

        if (travelPath.status == NavMeshPathStatus.PathPartial)
        {
            return pathLength + 1000f; // reachable only partway: strongly disfavour
        }

        return pathLength > 0.01f ? pathLength : straight;
    }

    private static readonly List<CoverReservation> s_reservations = new List<CoverReservation>();

    private struct CoverReservation
    {
        public Vector3 position;
        public Object owner;
    }

    /// <summary>
    /// Reserves a world position so other cover users steer clear of it (used by the crippled
    /// rescue pairing, where a rescuer needs a second wall to drag a body behind). Returns false
    /// when another live owner already holds a reservation within claimRadius of the point.
    /// </summary>
    public static bool TryReservePoint(Vector3 point, Object owner)
    {
        if (owner == null)
        {
            return false;
        }

        PruneReservations(owner);

        for (int i = 0; i < s_reservations.Count; i++)
        {
            if (Vector3.Distance(s_reservations[i].position, point) < 1.5f)
            {
                return false;
            }
        }

        s_reservations.Add(new CoverReservation { position = point, owner = owner });
        return true;
    }

    public static void ReleaseReservation(Object owner)
    {
        if (owner == null)
        {
            return;
        }

        PruneReservations(owner);
    }

    private static void PruneReservations(Object self)
    {
        for (int i = s_reservations.Count - 1; i >= 0; i--)
        {
            Object existing = s_reservations[i].owner;
            if (existing == null || ReferenceEquals(existing, self))
            {
                s_reservations.RemoveAt(i);
            }
        }
    }

    private static bool IsReservedByOther(Vector3 point, Object self)
    {
        for (int i = 0; i < s_reservations.Count; i++)
        {
            CoverReservation existing = s_reservations[i];
            if (existing.owner == null || ReferenceEquals(existing.owner, self))
            {
                continue;
            }
            if (Vector3.Distance(existing.position, point) < 1.5f)
            {
                return true;
            }
        }
        return false;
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

    /// <summary>
    /// Static "rescue pocket" finder: a NavMesh spot that breaks line of sight to the threat AND
    /// is enclosed by at least two distinct obstacles (a wall on one side and a second wall/corner
    /// within <paramref name="enclosureDistance"/>), so a rescuer dragging a crippled body behind
    /// it is not exposed from a flank. Static because melee prefabs carry no cover controller but
    /// still need to drag bodies to safety; it shares the same reservation list as
    /// <see cref="TryReservePoint"/> so two rescuers never pick the same pocket.
    /// </summary>
    public static bool TryFindEnclosedCover(
        Vector3 origin,
        Transform threat,
        Object reservationOwner,
        LayerMask obstacleMask,
        float eyeHeight,
        float scanRadius,
        float enclosureDistance,
        float clearance,
        out Vector3 point)
    {
        point = default;
        if (threat == null)
        {
            return false;
        }

        float radius = Mathf.Max(6f, scanRadius);
        float safeClearance = Mathf.Max(0.2f, clearance);
        int count = Physics.OverlapSphereNonAlloc(origin, radius, s_obstacleBuffer, obstacleMask, QueryTriggerInteraction.Ignore);

        bool found = false;
        float bestCost = float.MaxValue;
        Vector3 bestPoint = default;

        for (int i = 0; i < count; i++)
        {
            Collider col = s_obstacleBuffer[i];
            if (col == null)
            {
                continue;
            }

            // Enemy body parts can sit on a layer that is inside the obstacle mask ("pack" on
            // layer 0). A character is never a cover wall - deriving a pocket from it puts the
            // body "behind" a backpack (probe 30).
            if (IsCharacterCollider(col))
            {
                continue;
            }

            Bounds bounds = col.bounds;
            Vector3 center = bounds.center;
            float ringRadius = Mathf.Max(bounds.extents.x, bounds.extents.z) + safeClearance;

            for (int d = 0; d < s_ringDirections.Length; d++)
            {
                Vector3 candidate = center + s_ringDirections[d] * ringRadius;

                NavMeshHit hit;
                if (!NavMesh.SamplePosition(candidate, out hit, safeClearance + 1f, NavMesh.AllAreas))
                {
                    continue;
                }

                candidate = hit.position;
                if (Vector3.Distance(candidate, origin) > radius + 1f)
                {
                    continue;
                }

                if (!HasLineOfSightBetweenStatic(candidate, threat.position, true, obstacleMask, eyeHeight))
                {
                    continue; // not actually hidden from the threat
                }

                if (IsReservedByOtherStatic(candidate))
                {
                    continue;
                }

                if (CountEnclosingObstacles(candidate, col, obstacleMask, eyeHeight, enclosureDistance) < 2)
                {
                    continue; // only one wall: exposed from a flank
                }

                // The candidate must also pass the strict check (no free "primary" wall) that
                // IsEnclosedCover applies and that EnemyMedicController.IsInVerifiedEnclosedCover
                // uses to gate the heal. Without this the rescuer can anchor a body on a marginal
                // pocket that only counts as enclosed because the collider it was derived from is
                // counted for free - and the Medic then refuses to channel from the drop point.
                if (!IsEnclosedCover(candidate, threat.position, obstacleMask, eyeHeight, enclosureDistance))
                {
                    continue;
                }

                float cost = ComputeTravelCostStatic(origin, candidate);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestPoint = candidate;
                    found = true;
                }
            }
        }

        if (!found)
        {
            return false;
        }

        if (reservationOwner != null && !TryReservePoint(bestPoint, reservationOwner))
        {
            return false;
        }

        point = bestPoint;
        return true;
    }

    /// <summary>
    /// Verifies that an existing world point breaks line of sight to the threat and is enclosed
    /// by at least two distinct obstacles within <paramref name="enclosureDistance"/>.
    /// </summary>
    public static bool IsEnclosedCover(Vector3 point, Vector3 threatPosition, LayerMask obstacleMask, float eyeHeight, float enclosureDistance)
    {
        if (!HasLineOfSightBetweenStatic(point, threatPosition, true, obstacleMask, eyeHeight))
        {
            return false;
        }
        return CountEnclosingObstacles(point, null, obstacleMask, eyeHeight, enclosureDistance) >= 2;
    }

    private static bool HasLineOfSightBetweenStatic(Vector3 fromGround, Vector3 toGround, bool blockedExpected, LayerMask mask, float eyeHeight)
    {
        Vector3 origin = fromGround + Vector3.up * eyeHeight;
        Vector3 targetPoint = toGround + Vector3.up * (eyeHeight * 0.5f);
        Vector3 toTarget = targetPoint - origin;
        float dist = toTarget.magnitude;
        if (dist <= 0.05f)
        {
            return !blockedExpected;
        }

        // A character's own body parts can sit on a layer that is INSIDE the obstacle mask: the
        // enemy prefabs carry non-trigger BoxColliders on layer 0 ("pack"), and
        // EnemyTargetSensor.BuildObstacleMask only clears the enemy's own layer + Ally. A raw
        // Raycast therefore reports the body itself as a wall, so a body standing in an open
        // field reads as "hidden from the threat" (probe 30: the ring at an open-field body hit
        // [4:pack (2) L0 CHAR d=0.33][5:pack (1) L0 CHAR d=0.32] and nothing else). Only world
        // geometry may count as cover.
        int hits = Physics.RaycastNonAlloc(
            origin, toTarget / dist, s_rescueRayBuffer, dist, mask, QueryTriggerInteraction.Ignore);
        bool blocked = false;
        for (int h = 0; h < hits; h++)
        {
            Collider hitCol = s_rescueRayBuffer[h].collider;
            if (hitCol == null || IsCharacterCollider(hitCol))
            {
                continue;
            }
            blocked = true;
            break;
        }
        return blocked == blockedExpected;
    }

    /// <summary>
    /// True when the collider belongs to a character (enemy, ally or the player) rather than to
    /// world geometry. Character colliders must never count as cover: their layers are not all
    /// excluded by the obstacle mask (enemy prefab "pack" colliders live on layer 0), so they
    /// would otherwise be counted as enclosing walls and as line-of-sight blockers.
    /// </summary>
    private static bool IsCharacterCollider(Collider col)
    {
        if (col == null)
        {
            return false;
        }
        if (col.GetComponentInParent<EnemyAI>() != null)
        {
            return true;
        }
        if (col.GetComponentInParent<EnemyTargetSensor>() != null)
        {
            return true;
        }
        if (col.GetComponentInParent<SquadTeammate>() != null)
        {
            return true;
        }
        Transform root = col.transform.root;
        return root != null && (root.CompareTag("Player") || col.CompareTag("Player"));
    }

    private static float ComputeTravelCostStatic(Vector3 from, Vector3 candidate)
    {
        float straight = Vector3.Distance(from, candidate);
        if (s_rescuePath == null)
        {
            s_rescuePath = new NavMeshPath();
        }

        if (!NavMesh.CalculatePath(from, candidate, NavMesh.AllAreas, s_rescuePath))
        {
            return straight;
        }

        if (s_rescuePath.status == NavMeshPathStatus.PathInvalid)
        {
            return straight;
        }

        float pathLength = 0f;
        int cornerCount = s_rescuePath.GetCornersNonAlloc(s_rescueCorners);
        for (int i = 1; i < cornerCount; i++)
        {
            pathLength += Vector3.Distance(s_rescueCorners[i - 1], s_rescueCorners[i]);
        }

        if (s_rescuePath.status == NavMeshPathStatus.PathPartial)
        {
            return pathLength + 1000f;
        }

        return pathLength > 0.01f ? pathLength : straight;
    }

    /// <summary>
    /// Counts how many DISTINCT world obstacle colliders sit within <paramref name="enclosureDistance"/>
    /// around a candidate pocket (horizontal ring raycast at eye height). The collider the pocket
    /// is already hiding behind counts as one, so a value of 2+ means a corner / second wall.
    ///
    /// Character colliders are ignored: enemy prefabs carry "pack" BoxColliders on layer 0, which
    /// is inside the obstacle mask, and counting those made an open field read as enclosed
    /// (probe 30: count=2 with zero world geometry within 4m). The count is also de-duplicated by
    /// collider - the previous version incremented per ray DIRECTION, so two rays hitting the same
    /// wall counted as two obstacles despite this method's contract.
    /// </summary>
    private static int CountEnclosingObstacles(Vector3 fromGround, Collider primary, LayerMask mask, float eyeHeight, float enclosureDistance)
    {
        float maxDist = Mathf.Max(1f, enclosureDistance);
        Vector3 origin = fromGround + Vector3.up * eyeHeight;
        int distinct = 0;
        int seen = 0;
        if (primary != null)
        {
            if (!IsCharacterCollider(primary))
            {
                s_enclosingSeen[seen++] = primary;
                distinct = 1;
            }
        }

        for (int d = 0; d < s_ringDirections.Length; d++)
        {
            int hits = Physics.RaycastNonAlloc(
                origin,
                s_ringDirections[d],
                s_rescueRayBuffer,
                maxDist,
                mask,
                QueryTriggerInteraction.Ignore);

            for (int h = 0; h < hits; h++)
            {
                Collider hitCol = s_rescueRayBuffer[h].collider;
                if (hitCol == null || hitCol == primary || IsCharacterCollider(hitCol))
                {
                    continue;
                }

                // One obstacle can span several ring directions (a long wall): only a NEW collider
                // proves a corner.
                bool alreadySeen = false;
                for (int s = 0; s < seen; s++)
                {
                    if (s_enclosingSeen[s] == hitCol)
                    {
                        alreadySeen = true;
                        break;
                    }
                }
                if (alreadySeen)
                {
                    continue;
                }

                if (seen < EnclosingSeenSize)
                {
                    s_enclosingSeen[seen++] = hitCol;
                }
                distinct++;
                if (distinct >= 2)
                {
                    return distinct;
                }
                break; // one extra wall on this direction is enough to prove a corner
            }
        }

        return distinct;
    }

    private static bool IsReservedByOtherStatic(Vector3 point)
    {
        for (int i = 0; i < s_reservations.Count; i++)
        {
            CoverReservation existing = s_reservations[i];
            if (existing.owner == null)
            {
                continue;
            }
            if (Vector3.Distance(existing.position, point) < 1.5f)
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