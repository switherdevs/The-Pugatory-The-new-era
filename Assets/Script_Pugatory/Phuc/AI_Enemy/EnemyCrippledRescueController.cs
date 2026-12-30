using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Singleton coordinator for the crippled-enemy rescue behaviour. Like the squad coordinator it
/// never lives on a prefab: it bootstraps itself once per play session and hooks enemies through
/// <see cref="EnemyAI.RescueTick"/>, so EnemyAI stays a thin orchestrator.
///
/// Rules:
///  * A permanently crippled enemy (EnemyBodyStatusEffect.DangBiGayChan) is paired with the
///    nearest healthy ally that is not already rescuing someone.
///  * The rescuer walks to the body, grabs it (the victim's NavMeshAgent stops driving its
///    transform), drags it to an enclosed pocket that breaks line of sight and is backed by at
///    least two walls (EnemyCoverController.TryFindEnclosedCover, reserved through the shared
///    cover reservation list), then lets go and warps the victim back onto the NavMesh.
///  * No pocket available: the rescuer engages the player normally until the player dies or
///    leaves its detection radius, then retries. The crippled unit keeps fighting on its own
///    (ranged fires weakened, melee defends with extended reach).
///  * Grenade while dragging: the drag is aborted immediately so the rescuer's own (highest
///    priority) grenade-flee logic takes over. A crippled unit never flees a grenade.
///  * Post-drag guard: a rescued RANGED unit holds its ground and keeps firing instead of
///    chasing; a rescued MELEE unit resumes normal chasing.
/// </summary>
[DisallowMultipleComponent]
public class EnemyCrippledRescueController : MonoBehaviour
{
    private enum RescuePhase { MovingToBody, Dragging, Engaging }

    [Header("Ghep Cap Cuu Ho")]
    [Tooltip("(Khoang cach toi da de mot dong doi khoe manh duoc ghep lam ke keo quai gay chan)")]
    [SerializeField] private float maxPairDistance = 40f;
    [Tooltip("(Chu ky quet lai danh sach quai gay chan chua co nguoi keo, tinh bang giay)")]
    [SerializeField] private float pairScanInterval = 0.5f;
    [Tooltip("(Thoi gian cho truoc khi mot quai gay chan duoc ghep cap lai sau khi cap cu bi huy)")]
    [SerializeField] private float pairRetryCooldown = 3f;

    [Header("Keo Xac")]
    [Tooltip("(Khoang cach toi da de ke cuu ho coi nhu da nam duoc quai gay chan)")]
    [SerializeField] private float grabDistance = 1.8f;
    [Tooltip("(Khoang cach quai gay chan bi keo di phia sau ke cuu ho)")]
    [SerializeField] private float dragOffset = 1.5f;
    [Tooltip("(Do muot khi quai gay chan bam theo ke cuu ho; cang lon cang bam sat)")]
    [SerializeField] private float dragFollowSharpness = 14f;
    [Tooltip("(Thoi gian toi da cho mot luot keo, qua han se tha ra an toan)")]
    [SerializeField] private float maxDragDuration = 25f;
    [Tooltip("(Thoi gian toi da de ke cuu ho tiep can va nam duoc quai gay chan, qua han se huy cap de thu lai)")]
    [SerializeField] private float maxApproachDuration = 8f;
    [Tooltip("(Khoang cach toi da tu ke cuu ho toi diem nup de coi nhu da keo xong)")]
    [SerializeField] private float arrivalTolerance = 0.8f;

    [Header("Tim Cho Nup Cho Cap Cuu Ho")]
    [Tooltip("(Ban kinh quet vat can de tim goc nup cho cap cuu ho)")]
    [SerializeField] private float rescueCoverRadius = 22f;
    [Tooltip("(Khoang cach toi da toi vat can thu hai de coi la goc nup kin)")]
    [SerializeField] private float rescueEnclosureDistance = 4f;
    [Tooltip("(Chu ky thu lai tim cho nup khi chua tim duoc, tinh bang giay)")]
    [SerializeField] private float coverRetryInterval = 2f;

    [Header("Hau Keo")]
    [Tooltip("(Sau khi duoc keo xong, quai gay chan ban xa se dung tai cho ban tiep chu khong duoi theo Player)")]
    [SerializeField] private bool postDragRangedGuard = true;

    [Header("Debug")]
    [SerializeField] private bool logRescueEvents = false;

    private static EnemyCrippledRescueController s_instance;
    private static readonly System.Func<EnemyAI, Transform, bool> s_tickDelegate = TickStatic;
    private static readonly System.Func<EnemyAI, Transform, bool> s_guardDelegate = GuardStatic;

    private readonly List<RescuePair> pairs = new List<RescuePair>();
    private readonly Dictionary<EnemyAI, RescuePair> pairByVictim = new Dictionary<EnemyAI, RescuePair>();
    private readonly Dictionary<EnemyAI, RescuePair> pairByRescuer = new Dictionary<EnemyAI, RescuePair>();
    private readonly Dictionary<EnemyAI, float> pairBlockedUntil = new Dictionary<EnemyAI, float>();
    private readonly List<EnemyAI> guardedVictims = new List<EnemyAI>();

    private float nextPairScanTime;

    public static EnemyCrippledRescueController Instance
    {
        get
        {
            if (s_instance == null && Application.isPlaying)
            {
                EnsureInstance();
            }
            return s_instance;
        }
    }

    public int PairCount => pairs.Count;

    public int ActiveDragCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < pairs.Count; i++)
            {
                if (pairs[i] != null && pairs[i].phase == RescuePhase.Dragging)
                {
                    count++;
                }
            }
            return count;
        }
    }

    public int GuardedCount => guardedVictims.Count;

    public int TotalDragsCompleted { get; private set; }

    public int TotalGrenadeAborts { get; private set; }

    /// <summary>Snapshot used by the manual PlayMode verification pass.</summary>
    public string DescribeState()
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        sb.Append("pairs=").Append(pairs.Count)
          .Append(" dragging=").Append(ActiveDragCount)
          .Append(" guarded=").Append(guardedVictims.Count)
          .Append(" completed=").Append(TotalDragsCompleted)
          .Append(" grenadeAborts=").Append(TotalGrenadeAborts)
          .Append('\n');

        for (int i = 0; i < pairs.Count; i++)
        {
            RescuePair p = pairs[i];
            if (p == null)
            {
                continue;
            }
            sb.Append("  rescuer=").Append(p.rescuer != null ? p.rescuer.name : "?")
              .Append(" victim=").Append(p.victim != null ? p.victim.name : "?")
              .Append(" phase=").Append(p.phase)
              .Append(" hasCover=").Append(p.hasCoverPoint)
              .Append(" dist=").Append(p.rescuer != null && p.victim != null
                  ? Vector3.Distance(p.rescuer.transform.position, p.victim.transform.position).ToString("0.0")
                  : "?")
              .Append('\n');
        }

        for (int i = 0; i < guardedVictims.Count; i++)
        {
            EnemyAI v = guardedVictims[i];
            sb.Append("  guard=").Append(v != null ? v.name : "?").Append('\n');
        }

        return sb.ToString();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        s_instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureInstance();
    }

    private static void EnsureInstance()
    {
        if (s_instance != null || !Application.isPlaying)
        {
            return;
        }

        EnemyCrippledRescueController existing = FindFirstObjectByType<EnemyCrippledRescueController>();
        if (existing != null)
        {
            s_instance = existing;
            return;
        }

        GameObject host = new GameObject("EnemyCrippledRescueController (Auto)");
        s_instance = host.AddComponent<EnemyCrippledRescueController>();
        DontDestroyOnLoad(host);
    }

    private void Awake()
    {
        if (s_instance == null)
        {
            s_instance = this;
        }
    }

    private void OnDestroy()
    {
        if (s_instance == this)
        {
            s_instance = null;
        }
    }

    // ---------------------------------------------------------------------------------------
    // Coordinator loop
    // ---------------------------------------------------------------------------------------

    private void Update()
    {
        float now = Time.time;

        MaintainPairs(now);
        MaintainGuards(now);

        if (now >= nextPairScanTime)
        {
            nextPairScanTime = now + Mathf.Max(0.1f, pairScanInterval);
            ScanForPairs();
        }
    }

    private void MaintainPairs(float now)
    {
        for (int i = pairs.Count - 1; i >= 0; i--)
        {
            RescuePair pair = pairs[i];
            if (pair == null)
            {
                pairs.RemoveAt(i);
                continue;
            }

            if (pair.rescuer == null || pair.victim == null
                || pair.rescuer.IsDead || pair.victim.IsDead
                || !pair.rescuer.isActiveAndEnabled || !pair.victim.isActiveAndEnabled)
            {
                AbortPair(pair, "invalid");
                continue;
            }

            // Highest priority: a grenade near either side aborts the pair immediately so the rescuer's
            // own grenade-flee logic (which runs before any hook) can take over next frame.
            bool grenadeThreat = (pair.rescuerSensor != null && pair.rescuerSensor.HasGrenadeThreat)
                || (pair.victimSensor != null && pair.victimSensor.HasGrenadeThreat);
            if (grenadeThreat)
            {
                TotalGrenadeAborts++;
                pairBlockedUntil[pair.victim] = now + Mathf.Max(0.5f, pairRetryCooldown);
                AbortPair(pair, "grenade");
                continue;
            }

            if (pair.phase == RescuePhase.Engaging)
            {
                // Fallback ends the moment the player dies or leaves the rescuer's detection range.
                if (pair.rescuerSensor == null || pair.rescuerSensor.CurrentTarget == null)
                {
                    pairBlockedUntil[pair.victim] = now + Mathf.Max(0.5f, pairRetryCooldown);
                    AbortPair(pair, "target lost");
                    continue;
                }

                if (now >= pair.nextCoverSearchTime)
                {
                    pair.nextCoverSearchTime = now + Mathf.Max(0.5f, coverRetryInterval);
                    Vector3 pocket;
                    if (TryFindCover(pair, out pocket))
                    {
                        pair.coverPoint = pocket;
                        pair.hasCoverPoint = true;
                        pair.phase = RescuePhase.MovingToBody;
                        pair.approachStartTime = now;
                        LockVictim(pair);
                        pair.victim.RescueTick = s_tickDelegate;
                    }
                }
                continue;
            }

            // A pair that drifts apart (rescue blocked by geometry, rescuer dragged away by the
            // squad, etc.) is dropped instead of hanging forever.
            if (pair.phase == RescuePhase.MovingToBody
                && FlatDistance(pair.rescuer.transform.position, pair.victim.transform.position) > Mathf.Max(5f, maxPairDistance))
            {
                AbortPair(pair, "too far");
            }
        }
    }

    private void MaintainGuards(float now)
    {
        for (int i = guardedVictims.Count - 1; i >= 0; i--)
        {
            EnemyAI victim = guardedVictims[i];
            bool stillValid = victim != null
                && victim.isActiveAndEnabled
                && !victim.IsDead
                && victim.Sensor != null
                && victim.Sensor.CurrentTarget != null;

            if (stillValid)
            {
                continue;
            }

            if (victim != null && victim.RescueTick == s_guardDelegate)
            {
                victim.RescueTick = null;
            }
            guardedVictims.RemoveAt(i);
        }
    }

    private void ScanForPairs()
    {
        IReadOnlyList<EnemyAI> all = EnemyAI.AllEnemies;
        if (all == null || all.Count == 0)
        {
            return;
        }

        for (int i = 0; i < all.Count; i++)
        {
            EnemyAI victim = all[i];
            if (victim == null || !victim.isActiveAndEnabled || victim.IsDead)
            {
                continue;
            }
            if (!victim.IsCrippled)
            {
                continue;
            }
            if (pairByVictim.ContainsKey(victim) || guardedVictims.Contains(victim) || victim.RescueBusy)
            {
                continue;
            }

            float blockedUntil;
            if (pairBlockedUntil.TryGetValue(victim, out blockedUntil) && Time.time < blockedUntil)
            {
                continue;
            }

            EnemyAI best = FindBestRescuer(all, victim);
            if (best != null)
            {
                CreatePair(best, victim);
            }
        }
    }

    private EnemyAI FindBestRescuer(IReadOnlyList<EnemyAI> all, EnemyAI victim)
    {
        EnemyAI best = null;
        float bestDistance = float.MaxValue;
        Vector3 victimPos = victim.transform.position;
        float maxDistance = Mathf.Max(4f, maxPairDistance);

        for (int i = 0; i < all.Count; i++)
        {
            EnemyAI other = all[i];
            if (other == null || other == victim || !other.isActiveAndEnabled || other.IsDead)
            {
                continue;
            }
            if (other.IsCrippled || other.IsMedic || other.RescueBusy)
            {
                continue;
            }
            if (pairByRescuer.ContainsKey(other) || guardedVictims.Contains(other))
            {
                continue;
            }
            if (other.Sensor == null || other.Mover == null || other.Mover.Agent == null)
            {
                continue;
            }

            float distance = Vector3.Distance(other.transform.position, victimPos);
            if (distance > maxDistance || distance >= bestDistance)
            {
                continue;
            }

            best = other;
            bestDistance = distance;
        }

        return best;
    }

    private void CreatePair(EnemyAI rescuer, EnemyAI victim)
    {
        RescuePair pair = new RescuePair
        {
            rescuer = rescuer,
            victim = victim,
            rescuerMover = rescuer.Mover,
            victimMover = victim.Mover,
            rescuerSensor = rescuer.Sensor,
            victimSensor = victim.Sensor,
            phase = RescuePhase.MovingToBody,
            approachStartTime = Time.time,
            nextCoverSearchTime = Time.time
        };

        rescuer.RescueBusy = true;
        victim.RescueBusy = true;
        rescuer.RescueTick = s_tickDelegate;
        victim.RescueTick = s_tickDelegate;

        pairs.Add(pair);
        pairByRescuer[rescuer] = pair;
        pairByVictim[victim] = pair;
        LockVictim(pair);

        if (logRescueEvents)
        {
            Debug.Log("[Rescue] " + rescuer.name + " -> keo " + victim.name);
        }
    }

    private void RemovePair(RescuePair pair)
    {
        pairs.Remove(pair);
        if (pair.rescuer != null)
        {
            RescuePair mapped;
            if (pairByRescuer.TryGetValue(pair.rescuer, out mapped) && mapped == pair)
            {
                pairByRescuer.Remove(pair.rescuer);
            }
        }
        if (pair.victim != null)
        {
            RescuePair mapped;
            if (pairByVictim.TryGetValue(pair.victim, out mapped) && mapped == pair)
            {
                pairByVictim.Remove(pair.victim);
            }
        }
    }

    // ---------------------------------------------------------------------------------------
    // Per-frame hook (EnemyAI.RescueTick)
    // ---------------------------------------------------------------------------------------

    private static bool TickStatic(EnemyAI ai, Transform target)
    {
        EnemyCrippledRescueController ctrl = s_instance;
        if (ctrl == null || ai == null)
        {
            return false;
        }
        return ctrl.TickHook(ai, target);
    }

    private bool TickHook(EnemyAI ai, Transform target)
    {
        RescuePair pair;
        if (pairByRescuer.TryGetValue(ai, out pair))
        {
            return TickRescuer(pair, target);
        }

        if (pairByVictim.TryGetValue(ai, out pair))
        {
            // The victim stays passive from the moment a rescuer is assigned (MovingToBody) until
            // release: otherwise it keeps chasing/covering and the rescuer keeps re-pathing to a
            // moving body (grab oscillation). In Engaging fallback it fights normally again.
            return pair.phase != RescuePhase.Engaging;
        }

        return false;
    }

    private bool TickRescuer(RescuePair pair, Transform target)
    {
        if (pair == null || pair.rescuer == null || pair.victim == null)
        {
            return false;
        }
        if (pair.phase == RescuePhase.Engaging)
        {
            return false; // fallback: normal EnemyAI / squad / cover drives the rescuer
        }

        EnemyNavMover mover = pair.rescuerMover;
        NavMeshAgent agent = mover != null ? mover.Agent : null;
        if (agent == null || !agent.isOnNavMesh)
        {
            return false; // let EnemyAI's own off-mesh recovery run
        }

        if (pair.phase == RescuePhase.MovingToBody)
        {
            return TickMovingToBody(pair, target);
        }

        if (pair.phase == RescuePhase.Dragging)
        {
            return TickDragging(pair, target);
        }

        return false;
    }

    private bool TickMovingToBody(RescuePair pair, Transform target)
    {
        EnemyNavMover mover = pair.rescuerMover;
        LockVictim(pair);
        Vector3 bodyPos = pair.victim.transform.position;

        if (FlatDistance(mover.Agent.transform.position, bodyPos) <= Mathf.Max(0.5f, grabDistance))
        {
            BeginDrag(pair);
            UpdateVictimTransform(pair);
            return true;
        }

        if (Time.time - pair.approachStartTime >= Mathf.Max(1f, maxApproachDuration))
        {
            pairBlockedUntil[pair.victim] = Time.time + Mathf.Max(0.5f, pairRetryCooldown);
            AbortPair(pair, "grab timeout");
            return false;
        }

        mover.SetStoppingDistance(Mathf.Max(0.3f, grabDistance * 0.5f));
        if (!mover.MoveTo(bodyPos))
        {
            // No route to the body right now: drop the pair and retry after the cooldown.
            pairBlockedUntil[pair.victim] = Time.time + Mathf.Max(0.5f, pairRetryCooldown);
            AbortPair(pair, "no path to body");
            return false;
        }

        FacePosition(pair.rescuer.transform, bodyPos);

        EnemyRangedAttack ranged = pair.rescuer.RangedAttack;
        if (ranged != null && pair.rescuerSensor != null && pair.rescuerSensor.HasLineOfSight)
        {
            ranged.SetFireAllowed(true);
            ranged.TryAttack(target);
        }

        return true;
    }

    private bool TickDragging(RescuePair pair, Transform target)
    {
        EnemyNavMover mover = pair.rescuerMover;
        NavMeshAgent agent = mover.Agent;
        if (agent == null || !agent.isOnNavMesh)
        {
            AbortPair(pair, "agent left navmesh");
            return false;
        }

        LockVictim(pair);

        if (!pair.hasCoverPoint)
        {
            Vector3 pocket;
            if (TryFindCover(pair, out pocket))
            {
                pair.coverPoint = pocket;
                pair.hasCoverPoint = true;
                pair.nextCoverSearchTime = Time.time + Mathf.Max(0.5f, coverRetryInterval);
                mover.ClearDestination();
            }
            else
            {
                // No enclosed pocket: fall back to engaging the player. The body is released so it
                // keeps fighting on its own; the coordinator retries the cover search later.
                pair.phase = RescuePhase.Engaging;
                pair.nextCoverSearchTime = Time.time + Mathf.Max(0.5f, coverRetryInterval);
                ReleaseVictim(pair);
                if (pair.victim != null && pair.victim.RescueTick == s_tickDelegate)
                {
                    pair.victim.RescueTick = null;
                }
                return false;
            }
        }

        mover.SetStoppingDistance(Mathf.Max(0.25f, arrivalTolerance * 0.5f));
        if (!mover.MoveTo(pair.coverPoint))
        {
            AbortPair(pair, "cannot reach cover");
            return false;
        }

        FacePosition(pair.rescuer.transform, pair.coverPoint);
        UpdateVictimTransform(pair);

        bool arrived = FlatDistance(agent.transform.position, pair.coverPoint) <= Mathf.Max(0.3f, arrivalTolerance)
            || mover.ReachedDestination;
        bool timedOut = Time.time - pair.dragStartTime >= Mathf.Max(2f, maxDragDuration);

        if (timedOut)
        {
            AbortPair(pair, "drag timeout");
            return false;
        }

        if (arrived)
        {
            CompleteDrag(pair, false);
            return false;
        }

        return true;
    }

    // ---------------------------------------------------------------------------------------
    // Drag mechanics
    // ---------------------------------------------------------------------------------------

    private void BeginDrag(RescuePair pair)
    {
        pair.phase = RescuePhase.Dragging;
        pair.dragStartTime = Time.time;

        // Keep any cover pocket already reserved while approaching; only search fresh when none.
        if (!pair.hasCoverPoint)
        {
            pair.nextCoverSearchTime = 0f;
        }

        LockVictim(pair);

        // Start the drag path with a clean mover cache: the cached approach destination is close
        // to the body and would otherwise trigger the hysteresis early-return in MoveTo.
        if (pair.rescuerMover != null)
        {
            pair.rescuerMover.ClearDestination();
        }

        // External owners take over movement: drop any stale cover claim on the rescuer.
        EnemyCoverController rescuerCover = pair.rescuer.CoverController;
        if (rescuerCover != null)
        {
            rescuerCover.AbandonCover();
        }
    }

    /// <summary>Freezes the victim's own movement/cover from pairing until release.</summary>
    private void LockVictim(RescuePair pair)
    {
        if (pair == null || pair.victim == null)
        {
            return;
        }

        if (pair.victimMover != null)
        {
            pair.victimMover.ClearDestination();
        }

        NavMeshAgent victimAgent = pair.victimMover != null ? pair.victimMover.Agent : null;
        if (victimAgent != null && victimAgent.enabled)
        {
            if (victimAgent.isOnNavMesh)
            {
                victimAgent.isStopped = true;
                victimAgent.ResetPath();
            }

            // Stop the agent from driving the transform; the coordinator moves the body instead.
            victimAgent.updatePosition = false;
            victimAgent.updateRotation = false;
        }

        EnemyCoverController victimCover = pair.victim.CoverController;
        if (victimCover != null)
        {
            victimCover.AbandonCover();
        }

        pair.victim.RescueBusy = true;
    }

    /// <summary>Moves the dragged body to a trailing point behind the rescuer, snapped to the
    /// NavMesh when possible so releasing it later is always safe.</summary>
    private void UpdateVictimTransform(RescuePair pair)
    {
        if (pair == null || pair.victim == null || pair.rescuer == null)
        {
            return;
        }

        Vector3 rescuerPos = pair.rescuer.transform.position;
        Vector3 dir = pair.coverPoint - rescuerPos;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f)
        {
            dir = pair.rescuer.transform.forward;
            dir.y = 0f;
        }
        if (dir.sqrMagnitude < 0.01f)
        {
            dir = Vector3.forward;
        }
        dir.Normalize();

        Vector3 desired = rescuerPos - dir * Mathf.Max(0.4f, dragOffset);
        desired.y = pair.victim.transform.position.y;

        NavMeshHit hit;
        if (NavMesh.SamplePosition(desired, out hit, 2f, NavMesh.AllAreas))
        {
            desired = hit.position;
        }

        float sharpness = Mathf.Max(1f, dragFollowSharpness);
        float k = 1f - Mathf.Exp(-sharpness * Time.deltaTime);
        pair.victim.transform.position = Vector3.Lerp(pair.victim.transform.position, desired, k);

        NavMeshHit safeHit;
        if (NavMesh.SamplePosition(pair.victim.transform.position, out safeHit, 1.5f, NavMesh.AllAreas))
        {
            pair.lastSafePosition = safeHit.position;
            pair.hasLastSafePosition = true;
        }

        Vector3 faceDir = rescuerPos - pair.victim.transform.position;
        faceDir.y = 0f;
        if (faceDir.sqrMagnitude > 0.0001f)
        {
            Quaternion look = Quaternion.LookRotation(faceDir.normalized);
            pair.victim.transform.rotation = Quaternion.Slerp(pair.victim.transform.rotation, look, 8f * Time.deltaTime);
        }
    }

    private void CompleteDrag(RescuePair pair, bool timedOut)
    {
        EnemyAI victim = pair.victim;
        bool rangedVictim = victim != null && victim.RangedAttack != null;

        // The body trails behind the rescuer while dragging, so when the rescuer reaches the
        // pocket the victim is still lagging in the open. Snap the body onto the covered point
        // before releasing it so it is actually dropped behind cover.
        if (!timedOut && victim != null && pair.hasCoverPoint)
        {
            NavMeshHit snapHit;
            if (NavMesh.SamplePosition(pair.coverPoint, out snapHit, 1.5f, NavMesh.AllAreas))
            {
                victim.transform.position = snapHit.position;
            }
            else
            {
                victim.transform.position = pair.coverPoint;
            }
        }

        ReleaseVictim(pair);

        if (victim != null)
        {
            victim.RescueTick = null;
            if (rangedVictim && postDragRangedGuard && !victim.IsDead)
            {
                // Post-drag guard: ranged crippled units fire from where they were dropped
                // instead of chasing (their legs are broken). Melee crippled units resume the
                // normal chase and defend with their extended reach.
                if (!guardedVictims.Contains(victim))
                {
                    guardedVictims.Add(victim);
                }
                victim.RescueTick = s_guardDelegate;
            }
        }

        if (pair.rescuer != null)
        {
            pair.rescuer.RescueTick = null;
            pair.rescuer.RescueBusy = false;
        }

        RemovePair(pair);

        if (!timedOut)
        {
            TotalDragsCompleted++;
        }

        if (logRescueEvents)
        {
            Debug.Log("[Rescue] Hoan tat keo" + (timedOut ? " (het thoi gian an toan)" : string.Empty));
        }
    }

    private void AbortPair(RescuePair pair, string reason)
    {
        if (pair == null)
        {
            return;
        }

        ReleaseVictim(pair);

        if (pair.victim != null && pair.victim.RescueTick == s_tickDelegate)
        {
            pair.victim.RescueTick = null;
        }

        if (pair.rescuer != null)
        {
            if (pair.rescuer.RescueTick == s_tickDelegate)
            {
                pair.rescuer.RescueTick = null;
            }
            pair.rescuer.RescueBusy = false;
        }

        RemovePair(pair);

        if (logRescueEvents)
        {
            Debug.Log("[Rescue] Huy cap cuu ho: " + reason);
        }
    }

    /// <summary>
    /// Detaches the body: restores agent-driven movement, warps it back onto the NavMesh (safe
    /// when the agent is off-mesh or disabled) and drops the cover reservation.
    /// </summary>
    private void ReleaseVictim(RescuePair pair)
    {
        EnemyAI victim = pair.victim;
        if (victim == null)
        {
            return;
        }

        NavMeshAgent agent = pair.victimMover != null ? pair.victimMover.Agent : null;
        if (agent != null)
        {
            agent.updatePosition = true;
            agent.updateRotation = true;

            if (agent.enabled)
            {
                Vector3 pos = victim.transform.position;
                NavMeshHit hit;
                bool sampled = SampleNavMeshRadii(pos, 3f, 6f, out hit);
                if (!sampled && pair.hasLastSafePosition)
                {
                    sampled = SampleNavMeshRadii(pair.lastSafePosition, 2f, 4f, out hit);
                }
                if (!sampled && pair.rescuer != null)
                {
                    // Last resort: drop the body next to the rescuer, which is standing on the mesh.
                    sampled = SampleNavMeshRadii(pair.rescuer.transform.position, 3f, 6f, out hit);
                }

                if (sampled)
                {
                    agent.Warp(hit.position);
                    victim.transform.position = hit.position;
                }

                if (agent.isOnNavMesh)
                {
                    agent.isStopped = true;
                    agent.ResetPath();
                }
            }
        }

        victim.RescueBusy = false;
        if (pair.victimMover != null)
        {
            pair.victimMover.ClearDestination();
        }
        EnemyCoverController.ReleaseReservation(victim);
    }

    // ---------------------------------------------------------------------------------------
    // Post-drag guard (ranged crippled units hold their ground)
    // ---------------------------------------------------------------------------------------

    private static bool GuardStatic(EnemyAI ai, Transform target)
    {
        if (ai == null || ai.IsDead || target == null)
        {
            return false;
        }

        EnemyNavMover mover = ai.Mover;
        if (mover != null && mover.Agent != null && mover.Agent.isOnNavMesh)
        {
            mover.SetStoppingDistance(0.4f);
            mover.Stop();
        }

        FacePosition(ai.transform, target.position);

        EnemyRangedAttack ranged = ai.RangedAttack;
        EnemyTargetSensor sensor = ai.Sensor;
        if (ranged != null && sensor != null && sensor.HasLineOfSight)
        {
            ranged.SetFireAllowed(true);
            ranged.TryAttack(target);
        }

        return true;
    }

    // ---------------------------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------------------------

    private bool TryFindCover(RescuePair pair, out Vector3 point)
    {
        point = default;
        if (pair == null || pair.victim == null || pair.rescuerSensor == null)
        {
            return false;
        }

        Transform threat = pair.rescuerSensor.CurrentTarget;
        if (threat == null && pair.victimSensor != null)
        {
            threat = pair.victimSensor.CurrentTarget;
        }
        if (threat == null)
        {
            return false;
        }

        return EnemyCoverController.TryFindEnclosedCover(
            pair.rescuer.transform.position,
            threat,
            pair.victim, // reservation owner (UnityEngine.Object)
            pair.rescuerSensor.ObstacleMask,
            pair.rescuerSensor.EyeHeight,
            rescueCoverRadius,
            rescueEnclosureDistance,
            0.6f,
            out point);
    }

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    private static void FacePosition(Transform self, Vector3 targetPosition)
    {
        if (self == null)
        {
            return;
        }

        Vector3 dir = targetPosition - self.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f)
        {
            return;
        }

        Quaternion look = Quaternion.LookRotation(dir);
        self.rotation = Quaternion.Slerp(self.rotation, look, 10f * Time.deltaTime);
    }

    private sealed class RescuePair
    {
        public EnemyAI rescuer;
        public EnemyAI victim;
        public EnemyNavMover rescuerMover;
        public EnemyNavMover victimMover;
        public EnemyTargetSensor rescuerSensor;
        public EnemyTargetSensor victimSensor;
        public RescuePhase phase;
        public Vector3 coverPoint;
        public bool hasCoverPoint;
        public float nextCoverSearchTime;
        public float dragStartTime;
        public float approachStartTime;
        public Vector3 lastSafePosition;
        public bool hasLastSafePosition;
    }

    private static bool SampleNavMeshRadii(Vector3 pos, float nearRadius, float farRadius, out NavMeshHit hit)
    {
        if (NavMesh.SamplePosition(pos, out hit, Mathf.Max(0.1f, nearRadius), NavMesh.AllAreas))
        {
            return true;
        }
        return NavMesh.SamplePosition(pos, out hit, Mathf.Max(nearRadius, farRadius), NavMesh.AllAreas);
    }
}
