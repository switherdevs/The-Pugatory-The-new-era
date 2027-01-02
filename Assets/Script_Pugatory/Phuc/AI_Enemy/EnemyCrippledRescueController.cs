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

    [Header("Chia Vai Tro (Dragger + Runner)")]
    [Tooltip("(Moi luot cuu ho toi da 1 Dragger + 1 Runner. Runner di tim Medic, Dragger ke xac.)")]
    [SerializeField] private float runnerTtl = 7f;
    [Tooltip("(Thoi gian cho truoc khi mot luot cuu ho duoc cap lai Runner sau khi Runner xong viec / het TTL)")]
    [SerializeField] private float runnerRetryCooldown = 4f;
    [Tooltip("(Khoang cach toi da tu Runner toi Medic de coi nhu da 'goi' duoc Medic)")]
    [SerializeField] private float runnerNominateDistance = 3.5f;
    [Tooltip("(Mot cap (call, medic) bi tu choi se bi Runner bo qua trong bao lau, tinh bang giay)")]
    [SerializeField] private float medicRejectCooldown = 5f;
    [Tooltip("(Runner huy vai tro ngay khi Player cach <= nguong nay, tinh bang met)")]
    [SerializeField] private float runnerPlayerAbortRadius = 15f;
    [Tooltip("(Runner dung yen khong tien duoc toi Medic trong bao lau thi coi Medic do la khong toi duoc, tinh bang giay)")]
    [SerializeField] private float runnerStallTimeout = 1.5f;

    [Header("Keo Xac")]
    [Tooltip("(Khoang cach toi da de ke cuu ho coi nhu da nam duoc quai gay chan)")]
    [SerializeField] private float grabDistance = 1.8f;
    [Tooltip("(Khoang cach quai gay chan bi keo di phia sau ke cuu ho)")]
    [SerializeField] private float dragOffset = 1.5f;
    [Tooltip("(Toc do keo xac bam theo ke cuu ho, m/s; phai lon hon toc do chay cua ke cuu ho)")]
    [SerializeField] private float dragFollowSpeed = 9f;
    [Tooltip("(Thoi gian toi da cho mot luot keo, qua han se tha ra an toan)")]
    [SerializeField] private float maxDragDuration = 25f;
    [Tooltip("(Thoi gian toi da de ke cuu ho tiep can va nam duoc quai gay chan, qua han se huy cap de thu lai)")]
    [SerializeField] private float maxApproachDuration = 8f;
    [Tooltip("(Khoang cach toi da tu ke cuu ho toi diem nup de coi nhu da keo xong)")]
    [SerializeField] private float arrivalTolerance = 0.8f;
    [Tooltip("(Khoang cach toi da giua ke cuu ho va xac truoc khi coi la mat xac va huy luot keo)")]
    [SerializeField] private float dragLostBodyDistance = 15f;
    [Tooltip("(Thoi gian toi da de keo not xac ve diem nup sau khi ke cuu ho da toi noi)")]
    [SerializeField] private float dragSettleTimeout = 2f;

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

    // Runner role: per call (victim) at most one Runner that walks to a Medic and calls it in.
    private readonly List<RunnerCall> runnerCalls = new List<RunnerCall>();
    private readonly Dictionary<EnemyAI, RunnerCall> runnerByVictim = new Dictionary<EnemyAI, RunnerCall>();
    private readonly Dictionary<EnemyAI, RunnerCall> runnerByRunner = new Dictionary<EnemyAI, RunnerCall>();
    private readonly Dictionary<EnemyAI, float> runnerBlockedUntil = new Dictionary<EnemyAI, float>();

    // (victim -> medic -> until): a medic this call already failed to physically reach. Kept
    // separate from EnemyMedicController's reject table because "I cannot walk to that medic" is a
    // pathing fact, not a refusal by the medic.
    private readonly Dictionary<EnemyAI, Dictionary<EnemyMedicController, float>> runnerUnreachableUntil
        = new Dictionary<EnemyAI, Dictionary<EnemyMedicController, float>>();

    private float nextPairScanTime;

    public int ActiveRunnerCount => runnerCalls.Count;

    public int TotalRunnerCalls { get; private set; }

    public int TotalRunnerRejects { get; private set; }

    public int TotalRunnerTtlReleases { get; private set; }

    public int TotalRunnerPlayerAborts { get; private set; }

    /// <summary>Number of times a Runner gave up on a Medic it had no navigable route to
    /// (partial path: the agent stopped at the closest reachable point).</summary>
    public int TotalRunnerUnreachable { get; private set; }

    /// <summary>Number of times a dragged body had to be resynced onto the rescuer's trail point
    /// because it fell far behind (teleport / desync). 0 on a clean drag.</summary>
    public int TotalCarryResyncs { get; private set; }

    public int TotalOffMeshReleases { get; private set; }

    /// <summary>Anchor point the last completed drag dropped the body on (the sampled cover
    /// point). Diagnostics for the verification pass.</summary>
    public Vector3 LastDragAnchor { get; private set; }

    /// <summary>True when the last completed drag ended on a real anchor point (not a timeout).</summary>
    public bool HasDragAnchor { get; private set; }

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
          .Append(" runners=").Append(runnerCalls.Count)
          .Append(" guarded=").Append(guardedVictims.Count)
          .Append(" completed=").Append(TotalDragsCompleted)
          .Append(" grenadeAborts=").Append(TotalGrenadeAborts)
          .Append(" runnerCalls=").Append(TotalRunnerCalls)
          .Append(" runnerRejects=").Append(TotalRunnerRejects)
          .Append(" runnerTtl=").Append(TotalRunnerTtlReleases)
          .Append(" runnerPlayerAborts=").Append(TotalRunnerPlayerAborts)
          .Append(" runnerUnreachable=").Append(TotalRunnerUnreachable)
          .Append(" carryResyncs=").Append(TotalCarryResyncs)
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
        MaintainRunners(now);
        MaintainGuards(now);
        PruneCooldownTables(now);

        if (now >= nextPairScanTime)
        {
            nextPairScanTime = now + Mathf.Max(0.1f, pairScanInterval);
            ScanForPairs();
            ScanForRunners();
        }
    }

    /// <summary>Drops expired cooldown entries so the dictionaries never grow without bound.</summary>
    private void PruneCooldownTables(float now)
    {
        if (pairBlockedUntil.Count > 0)
        {
            List<EnemyAI> stale = null;
            foreach (KeyValuePair<EnemyAI, float> kv in pairBlockedUntil)
            {
                if (kv.Key == null || now >= kv.Value)
                {
                    if (stale == null) stale = new List<EnemyAI>();
                    stale.Add(kv.Key);
                }
            }
            if (stale != null)
            {
                for (int i = 0; i < stale.Count; i++)
                {
                    pairBlockedUntil.Remove(stale[i]);
                }
            }
        }

        if (runnerBlockedUntil.Count > 0)
        {
            List<EnemyAI> stale = null;
            foreach (KeyValuePair<EnemyAI, float> kv in runnerBlockedUntil)
            {
                if (kv.Key == null || now >= kv.Value)
                {
                    if (stale == null) stale = new List<EnemyAI>();
                    stale.Add(kv.Key);
                }
            }
            if (stale != null)
            {
                for (int i = 0; i < stale.Count; i++)
                {
                    runnerBlockedUntil.Remove(stale[i]);
                }
            }
        }

        if (runnerUnreachableUntil.Count > 0)
        {
            List<EnemyAI> staleVictims = null;
            foreach (KeyValuePair<EnemyAI, Dictionary<EnemyMedicController, float>> kv in runnerUnreachableUntil)
            {
                if (kv.Key == null)
                {
                    if (staleVictims == null) staleVictims = new List<EnemyAI>();
                    staleVictims.Add(kv.Key);
                    continue;
                }

                Dictionary<EnemyMedicController, float> map = kv.Value;
                if (map == null)
                {
                    if (staleVictims == null) staleVictims = new List<EnemyAI>();
                    staleVictims.Add(kv.Key);
                    continue;
                }

                List<EnemyMedicController> staleMedics = null;
                foreach (KeyValuePair<EnemyMedicController, float> inner in map)
                {
                    if (inner.Key == null || now >= inner.Value)
                    {
                        if (staleMedics == null) staleMedics = new List<EnemyMedicController>();
                        staleMedics.Add(inner.Key);
                    }
                }
                if (staleMedics != null)
                {
                    for (int i = 0; i < staleMedics.Count; i++)
                    {
                        map.Remove(staleMedics[i]);
                    }
                }
                if (map.Count == 0)
                {
                    if (staleVictims == null) staleVictims = new List<EnemyAI>();
                    staleVictims.Add(kv.Key);
                }
            }
            if (staleVictims != null)
            {
                for (int i = 0; i < staleVictims.Count; i++)
                {
                    runnerUnreachableUntil.Remove(staleVictims[i]);
                }
            }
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

            // The body is carried along the rescuer's trail, so a small gap is normal and is
            // corrected by the carry itself (see UpdateVictimTransform). Only a body that has
            // genuinely been lost (teleported away, rescuer yanked off by a squad order) drops
            // the pair — the drag self-heals instead of aborting on a snap threshold.
            if (pair.phase == RescuePhase.Dragging
                && pair.rescuer != null && pair.victim != null
                && FlatDistance(pair.rescuer.transform.position, pair.victim.transform.position)
                    > Mathf.Max(6f, dragLostBodyDistance))
            {
                pairBlockedUntil[pair.victim] = now + Mathf.Max(0.5f, pairRetryCooldown);
                AbortPair(pair, "lost body");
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

    // ---------------------------------------------------------------------------------------
    // Runner role: per call at most one Runner walks to a Medic and calls it in. TTL = 7s,
    // instant abort when the player or a grenade is within 15m. Releasing the Runner never
    // aborts the whole call: the Dragger keeps dragging.
    // ---------------------------------------------------------------------------------------

    private void MaintainRunners(float now)
    {
        for (int i = runnerCalls.Count - 1; i >= 0; i--)
        {
            RunnerCall call = runnerCalls[i];
            if (call == null)
            {
                runnerCalls.RemoveAt(i);
                continue;
            }

            if (call.runner == null || call.victim == null
                || call.runner.IsDead || call.victim.IsDead
                || !call.runner.isActiveAndEnabled || !call.victim.isActiveAndEnabled
                || !call.victim.IsCrippled)
            {
                ReleaseRunner(call, "invalid");
                continue;
            }

            bool grenade = (call.runnerSensor != null && call.runnerSensor.HasGrenadeThreat)
                || (call.victimSensor != null && call.victimSensor.HasGrenadeThreat);
            if (grenade)
            {
                ReleaseRunner(call, "grenade");
                continue;
            }

            if (PlayerWithin(call.runnerSensor, runnerPlayerAbortRadius)
                || PlayerWithin(call.victimSensor, runnerPlayerAbortRadius))
            {
                TotalRunnerPlayerAborts++;
                ReleaseRunner(call, "player close");
                continue;
            }

            if (now >= call.expireTime)
            {
                TotalRunnerTtlReleases++;
                ReleaseRunner(call, "ttl");
                continue;
            }
        }
    }

    private void ScanForRunners()
    {
        IReadOnlyList<EnemyAI> all = EnemyAI.AllEnemies;
        if (all == null || all.Count == 0)
        {
            return;
        }

        for (int i = 0; i < all.Count; i++)
        {
            EnemyAI victim = all[i];
            if (victim == null || !victim.isActiveAndEnabled || victim.IsDead || !victim.IsCrippled)
            {
                continue;
            }
            // NOTE: guardedVictims is deliberately NOT checked here. A guard means "this body is
            // already parked in cover, do not drag it again"; the victim is still crippled and
            // still needs a Medic, so the Runner role must remain available for it.
            if (runnerByVictim.ContainsKey(victim))
            {
                continue;
            }

            float blockedUntil;
            if (runnerBlockedUntil.TryGetValue(victim, out blockedUntil) && Time.time < blockedUntil)
            {
                continue;
            }

            EnemyAI runner = FindRunner(all, victim);
            if (runner == null)
            {
                continue;
            }

            // Only start a call when at least one medic is reachable and not inside a reject window.
            EnemyMedicController medic = PickMedicFor(victim);
            if (medic == null)
            {
                continue;
            }

            CreateRunnerCall(runner, victim);
        }
    }

    private EnemyAI FindRunner(IReadOnlyList<EnemyAI> all, EnemyAI victim)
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
            if (other.IsCrippled || other.IsMedic || other.RescueBusy || other.TacticalTick != null)
            {
                continue;
            }
            if (pairByRescuer.ContainsKey(other) || runnerByRunner.ContainsKey(other) || guardedVictims.Contains(other))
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

    private EnemyMedicController PickMedicFor(EnemyAI victim)
    {
        IReadOnlyList<EnemyMedicController> active = EnemyMedicController.ActiveMedics;
        EnemyMedicController best = null;
        float bestDistance = float.MaxValue;
        Vector3 victimPos = victim.transform.position;

        for (int i = 0; i < active.Count; i++)
        {
            EnemyMedicController medic = active[i];
            if (medic == null || !medic.isActiveAndEnabled)
            {
                continue;
            }
            if (medic.IsChanneling || medic.CurrentVictim != null)
            {
                continue;
            }
            if (EnemyMedicController.IsCallRejected(victim, medic))
            {
                continue;
            }
            if (IsRunnerUnreachable(victim, medic))
            {
                continue;
            }

            float distance = Vector3.Distance(medic.transform.position, victimPos);
            if (distance < bestDistance)
            {
                best = medic;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>
    /// True when every active medic is inside its unreachable window for this victim, i.e. the
    /// Runner has already proven it has no navigable route to any of them. Used to end the call
    /// instead of letting it idle until the TTL runs out.
    /// </summary>
    private bool NoReachableMedic(EnemyAI victim)
    {
        if (victim == null)
        {
            return false;
        }

        IReadOnlyList<EnemyMedicController> active = EnemyMedicController.ActiveMedics;
        int activeCount = 0;
        for (int i = 0; i < active.Count; i++)
        {
            EnemyMedicController medic = active[i];
            if (medic == null || !medic.isActiveAndEnabled)
            {
                continue;
            }
            activeCount++;
            if (!IsRunnerUnreachable(victim, medic))
            {
                return false;
            }
        }

        return activeCount > 0;
    }

    private bool IsRunnerUnreachable(EnemyAI victim, EnemyMedicController medic)
    {
        if (victim == null || medic == null)
        {
            return false;
        }

        Dictionary<EnemyMedicController, float> map;
        if (!runnerUnreachableUntil.TryGetValue(victim, out map) || map == null)
        {
            return false;
        }

        float until;
        if (!map.TryGetValue(medic, out until))
        {
            return false;
        }

        if (Time.time >= until)
        {
            map.Remove(medic);
            if (map.Count == 0)
            {
                runnerUnreachableUntil.Remove(victim);
            }
            return false;
        }

        return true;
    }

    private void MarkRunnerUnreachable(EnemyAI victim, EnemyMedicController medic)
    {
        if (victim == null || medic == null)
        {
            return;
        }

        Dictionary<EnemyMedicController, float> map;
        if (!runnerUnreachableUntil.TryGetValue(victim, out map) || map == null)
        {
            map = new Dictionary<EnemyMedicController, float>();
            runnerUnreachableUntil[victim] = map;
        }

        map[medic] = Time.time + Mathf.Max(0.5f, medicRejectCooldown);
    }

    private void CreateRunnerCall(EnemyAI runner, EnemyAI victim)
    {
        RunnerCall call = new RunnerCall
        {
            runner = runner,
            victim = victim,
            runnerMover = runner.Mover,
            runnerSensor = runner.Sensor,
            victimSensor = victim.Sensor,
            expireTime = Time.time + Mathf.Max(1f, runnerTtl)
        };

        runnerCalls.Add(call);
        runnerByRunner[runner] = call;
        runnerByVictim[victim] = call;
        runner.RescueTick = s_tickDelegate;
        runner.RescueBusy = true;
        TotalRunnerCalls++;

        if (logRescueEvents)
        {
            Debug.Log("[Rescue] Runner " + runner.name + " -> goi Medic cho " + victim.name);
        }
    }

    private void ReleaseRunner(RunnerCall call, string reason)
    {
        if (call == null)
        {
            return;
        }

        runnerCalls.Remove(call);
        if (call.runner != null)
        {
            RunnerCall mapped;
            if (runnerByRunner.TryGetValue(call.runner, out mapped) && mapped == call)
            {
                runnerByRunner.Remove(call.runner);
            }
            if (call.runner.RescueTick == s_tickDelegate)
            {
                call.runner.RescueTick = null;
            }
            call.runner.RescueBusy = false;
        }
        if (call.victim != null)
        {
            RunnerCall mapped;
            if (runnerByVictim.TryGetValue(call.victim, out mapped) && mapped == call)
            {
                runnerByVictim.Remove(call.victim);
            }
            // TTL release is a role release, not a call abort: the Dragger keeps working. Only
            // the Runner side gets a retry cooldown so it does not re-enter the same call instantly.
            runnerBlockedUntil[call.victim] = Time.time + Mathf.Max(0.5f, runnerRetryCooldown);
        }

        if (logRescueEvents)
        {
            Debug.Log("[Rescue] Runner ket thuc: " + reason);
        }
    }

    private bool TickRunner(RunnerCall call, Transform target)
    {
        if (call == null || call.runner == null || call.victim == null)
        {
            return false;
        }

        EnemyNavMover mover = call.runnerMover;
        NavMeshAgent agent = mover != null ? mover.Agent : null;
        if (agent == null || !agent.isOnNavMesh)
        {
            return false;
        }

        // Strict Medic-call priority: the Runner owns this frame until the call completes, fails
        // or expires. EnemyAI.Update skips its own state/movement while we return true, so the
        // speed it would normally have written has to be asserted here through the single
        // authority (EnemyBodyStatusEffect) or the Runner keeps a stale speed and never arrives.
        AssertRunnerSpeed(call.runner);

        EnemyMedicController medic = PickMedicFor(call.victim);
        if (medic == null)
        {
            // A medic may already be channeling this exact victim (it self-acquires when idle).
            // Then the Runner's job is done: release the role instead of idling until TTL.
            if (AnyMedicOwns(call.victim))
            {
                call.runner.RescueBusy = false;
                ReleaseRunner(call, "already served");
                return false;
            }

            // Every active medic is a body this Runner already proved it cannot walk to: there is
            // nothing left to try, so end the call instead of idling here until the TTL expires.
            if (NoReachableMedic(call.victim))
            {
                ReleaseRunner(call, "no route");
                return false;
            }

            // No medic free right now: hold position instead of drifting on a stale path while
            // the call waits for TTL. Any other system's destination write is discarded next frame.
            mover.Stop();
            return true;
        }

        Vector3 medicPos = medic.transform.position;
        float flat = FlatDistance(agent.transform.position, medicPos);
        if (flat <= Mathf.Max(0.5f, runnerNominateDistance))
        {
            if (EnemyMedicController.TryAcceptCall(medic, call.victim))
            {
                call.runner.RescueBusy = false;
                ReleaseRunner(call, "called in");
                return false;
            }

            TotalRunnerRejects++;
            // Try the alternate medic on the next scan instead of re-calling this one.
            runnerBlockedUntil[call.victim] = Time.time + Mathf.Max(0.5f, runnerRetryCooldown);
            mover.Stop();
            return true;
        }

        // A NavMeshAgent whose destination is not fully connected walks to the closest reachable
        // point and then stops: hasPath flips to false while the destination never moved, so
        // EnemyNavMover.MoveTo keeps early-returning true on its hysteresis and no new path is ever
        // requested. Without this the Runner idles a few metres short of the Medic until the call
        // TTL expires (run8: flat=4.2 hasPath=False for 4.9s -> "Runner ket thuc: ttl").
        // Progress is measured on the actual flat gap rather than on hasPath, because a partial
        // path re-arms hasPath for a frame and would reset a flag-based timer forever.
        if (call.stallRepathTried && !agent.pathPending && agent.hasPath
            && agent.pathStatus != NavMeshPathStatus.PathComplete)
        {
            // The fresh path request itself came back partial: this Medic cannot be walked to.
            GiveUpOnMedic(call, medic, mover);
            return true;
        }

        if (call.stallMedic != medic || call.stallStartTime < 0f)
        {
            call.stallMedic = medic;
            call.stallFlatAtStart = flat;
            call.stallStartTime = Time.time;
            call.stallRepathTried = false;
        }
        else if (flat <= call.stallFlatAtStart - 0.3f)
        {
            // Real progress toward this Medic: restart the window from the new position.
            call.stallFlatAtStart = flat;
            call.stallStartTime = Time.time;
            call.stallRepathTried = false;
        }
        else if (Time.time - call.stallStartTime >= Mathf.Max(0.3f, runnerStallTimeout))
        {
            // No progress for the whole window. Re-request the path once first: a foreign
            // ResetPath / Stop can clear hasPath while this Medic IS reachable.
            if (!call.stallRepathTried)
            {
                call.stallRepathTried = true;
                call.stallStartTime = Time.time;
                mover.ClearDestination();
                mover.MoveTo(medicPos);
                return true;
            }

            // Still no progress after a fresh path: stop chasing this Medic and let the scan
            // nominate the alternate one instead of idling until the TTL runs out.
            GiveUpOnMedic(call, medic, mover);
            return true;
        }

        mover.SetStoppingDistance(Mathf.Max(0.3f, runnerNominateDistance * 0.5f));
        if (!mover.MoveTo(medicPos))
        {
            // No route to that medic right now: drop the stale path so the Runner does not keep
            // walking somewhere else while the call is still pending.
            mover.Stop();
            return true;
        }

        FacePosition(call.runner.transform, medicPos);
        return true;
    }

    /// <summary>
    /// Marks a Medic as physically unreachable for this call and drops the Runner's path, so the
    /// next tick (or the next scan) nominates the alternate Medic instead of idling on a partial
    /// path until the TTL expires.
    /// </summary>
    private void GiveUpOnMedic(RunnerCall call, EnemyMedicController medic, EnemyNavMover mover)
    {
        if (call == null)
        {
            return;
        }

        TotalRunnerUnreachable++;
        MarkRunnerUnreachable(call.victim, medic);
        call.stallStartTime = -1f;
        call.stallRepathTried = false;
        call.stallMedic = null;
        if (mover != null)
        {
            mover.Stop();
        }
    }

    /// <summary>
    /// Asserts the Runner's movement speed through the body-status authority while it is running
    /// a Medic call. EnemyAI.Update returns before UpdateMovementSpeed during a rescue tick, so
    /// without this the Runner would inherit whatever speed the last state left behind.
    /// </summary>
    private static void AssertRunnerSpeed(EnemyAI runner)
    {
        if (runner == null)
        {
            return;
        }

        float speed = runner.ChaseSpeed > 0.01f ? runner.ChaseSpeed : 0f;
        if (runner.BodyStatus != null)
        {
            runner.BodyStatus.DatTocDoMongMuon(speed);
        }
    }

    private static bool PlayerWithin(EnemyTargetSensor sensor, float radius)
    {
        if (sensor == null)
        {
            return false;
        }
        return sensor.DistanceToPlayer <= Mathf.Max(1f, radius);
    }

    private static bool AnyMedicOwns(EnemyAI victim)
    {
        if (victim == null)
        {
            return false;
        }
        IReadOnlyList<EnemyMedicController> active = EnemyMedicController.ActiveMedics;
        for (int i = 0; i < active.Count; i++)
        {
            EnemyMedicController medic = active[i];
            if (medic != null && medic.CurrentVictim == victim)
            {
                return true;
            }
        }
        return false;
    }

    private void MaintainGuards(float now)
    {
        for (int i = guardedVictims.Count - 1; i >= 0; i--)
        {
            EnemyAI victim = guardedVictims[i];
            // The guard owns a rescued crippled body until the Medic heals it (IsCrippled clears)
            // or it dies. It must NOT be dropped just because the victim momentarily has no
            // target: probe 7 / run4 showed that dropping it lets ScanForPairs re-pair the same
            // victim immediately, restarting the whole drag and churning the anchored position.
            bool stillValid = victim != null
                && victim.isActiveAndEnabled
                && !victim.IsDead
                && victim.IsCrippled;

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

        RunnerCall runnerCall;
        if (runnerByRunner.TryGetValue(ai, out runnerCall))
        {
            return TickRunner(runnerCall, target);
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
            pairBlockedUntil[pair.victim] = Time.time + Mathf.Max(0.5f, pairRetryCooldown);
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
            pairBlockedUntil[pair.victim] = Time.time + Mathf.Max(0.5f, pairRetryCooldown);
            AbortPair(pair, "cannot reach cover");
            return false;
        }

        FacePosition(pair.rescuer.transform, pair.coverPoint);

        bool arrived = FlatDistance(agent.transform.position, pair.coverPoint) <= Mathf.Max(0.3f, arrivalTolerance)
            || mover.ReachedDestination;
        bool timedOut = Time.time - pair.dragStartTime >= Mathf.Max(2f, maxDragDuration);

        if (timedOut)
        {
            pairBlockedUntil[pair.victim] = Time.time + Mathf.Max(0.5f, pairRetryCooldown);
            AbortPair(pair, "drag timeout");
            return false;
        }

        if (arrived)
        {
            // The rescuer stops at arrivalTolerance while the body still trails dragOffset behind
            // it, so completing right away teleports the body the last couple of metres to the
            // anchor (probe 7: step=2.51m). Walk the body the rest of the way in at drag speed
            // first, and only complete once it is actually at the pocket.
            //
            // The drop point is the pocket separated from the rescuer: anchoring the body on the
            // rescuer's own feet re-enables its NavMeshAgent while overlapping, and avoidance
            // resolves that overlap in one frame with a huge velocity spike (measured: vVel=96.71
            // m/s, body flung 0.99m = sum of both radii). Resolving the point here means the body
            // walks to it smoothly and the final anchor is a no-op.
            Vector3 anchorPoint = ResolveBodyDropPoint(pair,
                pair.hasCoverPoint ? pair.coverPoint : pair.rescuer.transform.position);
            float bodyGap = FlatDistance(pair.victim.transform.position, anchorPoint);
            // The threshold must be small: anything left un-walked is snapped in ONE frame by
            // AnchorVictimOnNavMesh. At dragFollowSpeed (9 m/s) a 0.5m allowance produced a
            // 0.493m single-sample jump at completion (measured in probe_drag7: maxFrameStep
            // 0.493 @1.30s, ~30 m/s against a 9 m/s drag speed). 0.12m is under one drag-speed
            // frame at 60fps, so the snap is imperceptible; the settle walk covers the rest in
            // ~0.06s. The dragSettleTimeout fallback still bounds the wait if the body is stuck.
            float settleThreshold = Mathf.Max(0.12f, dragOffset * 0.08f);
            if (bodyGap > settleThreshold)
            {
                if (pair.settleStartTime < 0f)
                {
                    pair.settleStartTime = Time.time;
                }
                if (Time.time - pair.settleStartTime < Mathf.Max(0.5f, dragSettleTimeout))
                {
                    MoveVictimToward(pair, anchorPoint);
                    return true;
                }
            }
            CompleteDrag(pair, false);
            return false;
        }

        UpdateVictimTransform(pair);
        return true;
    }

    // ---------------------------------------------------------------------------------------
    // Drag mechanics
    // ---------------------------------------------------------------------------------------

    private void BeginDrag(RescuePair pair)
    {
        pair.phase = RescuePhase.Dragging;
        pair.dragStartTime = Time.time;
        pair.settleStartTime = -1f;
        // A new drag has no anchor yet: the release anchor is only valid for the drag that set it.
        HasDragAnchor = false;
        LastDragAnchor = default;

        // Fresh trail: the body follows the path the rescuer walks from this moment on.
        pair.trail.Clear();
        if (pair.rescuer != null)
        {
            pair.trail.Add(pair.rescuer.transform.position);
            pair.lastRescuerPos = pair.rescuer.transform.position;
            pair.hasLastRescuerPos = true;
        }
        else
        {
            pair.hasLastRescuerPos = false;
        }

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
                // Order matters: ResetPath() clears the stop flag, so the agent must be stopped
                // AFTER the path is dropped or it reports isStopped=false while being carried.
                victimAgent.ResetPath();
                victimAgent.velocity = Vector3.zero;
                victimAgent.isStopped = true;
            }

            // Stop the agent from driving the transform; the coordinator moves the body instead.
            victimAgent.updatePosition = false;
            victimAgent.updateRotation = false;
        }

        // A kinematic Rigidbody with interpolation ON only commits transform writes on the physics
        // tick, so the per-frame carry lands at roughly half the commanded speed (probe 16:
        // sumBody/sumPred = 0.51 with Interpolate vs 1.00 with None) and the body falls metres
        // behind the rescuer. The body is script-driven while dragged, so render interpolation is
        // pure loss here; it is restored in ReleaseVictim.
        Rigidbody victimBody = pair.victimBody;
        if (victimBody == null)
        {
            victimBody = pair.victim.GetComponent<Rigidbody>();
            pair.victimBody = victimBody;
        }
        if (victimBody != null)
        {
            if (!pair.hasVictimInterpolation)
            {
                pair.victimInterpolation = victimBody.interpolation;
                pair.hasVictimInterpolation = true;
            }
            if (victimBody.interpolation != RigidbodyInterpolation.None)
            {
                victimBody.interpolation = RigidbodyInterpolation.None;
            }
        }

        EnemyCoverController victimCover = pair.victim.CoverController;
        if (victimCover != null)
        {
            victimCover.AbandonCover();
        }

        pair.victim.RescueBusy = true;
    }

    /// <summary>Moves the dragged body along the rescuer's actual trail, so it follows the same
    /// on-mesh route (including ramps and drops) instead of cutting corners off the NavMesh.</summary>
    private void UpdateVictimTransform(RescuePair pair)
    {
        if (pair == null || pair.victim == null || pair.rescuer == null)
        {
            return;
        }

        RecordTrail(pair);

        Vector3 target;
        if (!TryGetTrailPointBehind(pair, Mathf.Max(0.4f, dragOffset), out target))
        {
            target = pair.rescuer.transform.position;
        }

        MoveVictimToward(pair, target);

        Vector3 faceDir = pair.rescuer.transform.position - pair.victim.transform.position;
        faceDir.y = 0f;
        if (faceDir.sqrMagnitude > 0.0001f)
        {
            Quaternion look = Quaternion.LookRotation(faceDir.normalized);
            pair.victim.transform.rotation = Quaternion.Slerp(pair.victim.transform.rotation, look, 8f * Time.deltaTime);
        }
    }

    /// <summary>Appends the rescuer's position to the drag trail whenever it has moved enough
    /// that a new waypoint is meaningful. The trail is what the body follows.</summary>
    private void RecordTrail(RescuePair pair)
    {
        if (pair == null || pair.rescuer == null)
        {
            return;
        }

        Vector3 pos = pair.rescuer.transform.position;
        List<Vector3> trail = pair.trail;
        if (trail.Count == 0)
        {
            trail.Add(pos);
            return;
        }

        if (FlatDistance(trail[trail.Count - 1], pos) < 0.2f)
        {
            return;
        }

        trail.Add(pos);
        if (trail.Count > 160)
        {
            trail.RemoveAt(0);
        }
    }

    /// <summary>Walks the recorded trail backwards from the rescuer and returns the point
    /// <paramref name="distanceBehind"/> metres of path length behind it.</summary>
    private bool TryGetTrailPointBehind(RescuePair pair, float distanceBehind, out Vector3 point)
    {
        point = default;
        List<Vector3> trail = pair.trail;
        if (trail.Count == 0)
        {
            return false;
        }

        Vector3 cursor = pair.rescuer.transform.position;
        float remaining = Mathf.Max(0.1f, distanceBehind);

        for (int i = trail.Count - 1; i >= 0; i--)
        {
            Vector3 p = trail[i];
            float d = Vector3.Distance(cursor, p);
            if (d >= remaining)
            {
                point = Vector3.Lerp(cursor, p, remaining / Mathf.Max(0.0001f, d));
                return true;
            }
            remaining -= d;
            cursor = p;
        }

        point = trail[0];
        return true;
    }

    /// <summary>Moves the dragged body one step toward <paramref name="target"/> at a speed that
    /// always tracks the rescuer's own per-frame displacement (so the gap never opens into a
    /// teleport resync) and keeps it on the NavMesh. The victim's own agent is not driving the
    /// transform while dragged.</summary>
    private void MoveVictimToward(RescuePair pair, Vector3 target)
    {
        if (pair == null || pair.victim == null)
        {
            return;
        }

        float dt = Mathf.Max(0.0001f, Time.deltaTime);
        float requiredSpeed = Mathf.Max(0.5f, dragFollowSpeed);
        if (pair.rescuer != null)
        {
            Vector3 rescuerPos = pair.rescuer.transform.position;
            if (pair.hasLastRescuerPos)
            {
                float rescuerStep = Vector3.Distance(rescuerPos, pair.lastRescuerPos);
                requiredSpeed = Mathf.Max(requiredSpeed, (rescuerStep / dt) * 1.3f);
            }
            pair.lastRescuerPos = rescuerPos;
            pair.hasLastRescuerPos = true;
        }

        Vector3 current = pair.victim.transform.position;
        float step = requiredSpeed * dt;
        Vector3 next = Vector3.MoveTowards(current, target, step);

        NavMeshHit hit;
        if (NavMesh.SamplePosition(next, out hit, 2.5f, NavMesh.AllAreas))
        {
            next = hit.position;
            pair.lastSafePosition = hit.position;
            pair.hasLastSafePosition = true;
        }
        else if (NavMesh.SamplePosition(target, out hit, 2.5f, NavMesh.AllAreas))
        {
            next = hit.position;
        }

        pair.victim.transform.position = next;
    }

    /// <summary>Nudges a body drop point out of the rescuer's own footprint so the two NavMeshAgents
    /// are not overlapping when the victim's agent is re-enabled.
    ///
    /// Measured cause of the release "pop" (probe_drag7 with agent instrumentation): the drag ends
    /// with the body anchored on the pocket the rescuer is standing on, so ReleaseVictim re-enables
    /// the victim's agent while it overlaps the rescuer. Obstacle avoidance resolves that overlap in
    /// ONE frame: the victim's agent velocity spiked to 96.71 m/s and the body was flung 0.99m away,
    /// landing at exactly the sum of both agent radii (0.50 + 0.50). Nothing was moving before that
    /// frame and the body then held still, so it is purely the release overlap.
    ///
    /// The separation distance is the sum of the two agent radii plus a small margin, so the pair is
    /// already legal when the agent wakes up and avoidance has nothing to resolve. The point is kept
    /// on the NavMesh and inside the same cover pocket (a circle sample around the pocket centre);
    /// if no separated point can be found the original point is returned unchanged.
    ///
    /// The nudge must not leave the pocket's enclosure: EnemyMedicController.IsInVerifiedEnclosedCover
    /// requires EnemyCoverController.IsEnclosedCover on the VICTIM's position before it will channel,
    /// so a drop point that is merely "near" the pocket makes the Medic abort with "left cover".
    /// Candidates are therefore scored strictly enclosed first (same threat/mask/eye the pocket was
    /// found with), and only fall back to the widest gap when nothing enclosed exists.</summary>
    private Vector3 ResolveBodyDropPoint(RescuePair pair, Vector3 point)
    {
        if (pair == null || pair.rescuer == null)
        {
            return point;
        }

        NavMeshAgent victimAgent = pair.victimMover != null ? pair.victimMover.Agent : null;
        NavMeshAgent rescuerAgent = pair.rescuerMover != null ? pair.rescuerMover.Agent : null;
        float victimRadius = victimAgent != null ? victimAgent.radius : 0.5f;
        float rescuerRadius = rescuerAgent != null ? rescuerAgent.radius : 0.5f;
        // Avoidance separates to the sum of the radii; add a margin so the pair is comfortably
        // legal rather than exactly tangent (which still produces a tiny corrective nudge).
        float minSeparation = victimRadius + rescuerRadius + 0.15f;

        Vector3 rescuerPos = pair.rescuer.transform.position;
        if (FlatDistance(point, rescuerPos) >= minSeparation)
        {
            return point;
        }

        // Resolve the threat the pocket was chosen against, so the enclosure test below is the
        // same one the Medic will apply.
        Transform threat = pair.rescuerSensor != null ? pair.rescuerSensor.CurrentTarget : null;
        if (threat == null && pair.victimSensor != null)
        {
            threat = pair.victimSensor.CurrentTarget;
        }
        LayerMask mask = pair.rescuerSensor != null ? pair.rescuerSensor.ObstacleMask : ~0;
        float eye = pair.rescuerSensor != null ? pair.rescuerSensor.EyeHeight : 1.6f;
        bool canCheckEnclosure = threat != null;

        // Sample a ring around the pocket at the separation distance and take the candidate that is
        // furthest from the rescuer while still being on the NavMesh and inside the pocket. Keeping
        // the sample close to the pocket (not to the rescuer) preserves the cover guarantee.
        Vector3 best = point;
        float bestGap = FlatDistance(point, rescuerPos);
        Vector3 bestEnclosed = point;
        float bestEnclosedGap = -1f;
        for (int i = 0; i < 16; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
            Vector3 cand = point + dir * minSeparation;
            NavMeshHit hit;
            if (!NavMesh.SamplePosition(cand, out hit, 1.5f, NavMesh.AllAreas))
            {
                continue;
            }

            float gap = FlatDistance(hit.position, rescuerPos);
            if (gap > bestGap + 0.001f)
            {
                best = hit.position;
                bestGap = gap;
            }

            // Enclosure is scored independently of the widest gap: a candidate only has to be
            // separated enough to be legal, so an enclosed one beats a wider exposed one.
            if (canCheckEnclosure
                && gap >= minSeparation - 0.05f
                && gap > bestEnclosedGap
                && EnemyCoverController.IsEnclosedCover(hit.position, threat.position, mask, eye, rescueEnclosureDistance))
            {
                bestEnclosed = hit.position;
                bestEnclosedGap = gap;
            }
        }

        if (bestEnclosedGap > 0f)
        {
            return bestEnclosed;
        }

        return best;
    }

    /// <summary>Places the body on a known on-mesh point (the pocket) at the end of a drag so it
    /// is actually dropped inside cover, and resyncs the victim's agent to that position.</summary>
    private void AnchorVictimOnNavMesh(RescuePair pair, Vector3 point)
    {
        EnemyAI victim = pair.victim;
        if (victim == null)
        {
            return;
        }

        point = ResolveBodyDropPoint(pair, point);

        NavMeshHit hit;
        if (NavMesh.SamplePosition(point, out hit, 3f, NavMesh.AllAreas))
        {
            point = hit.position;
        }

        float flat = FlatDistance(victim.transform.position, point);
        if (flat > 2.5f)
        {
            // The body was not near the pocket (teleport / desync): count it as a resync so the
            // diagnostic stays honest, but still anchor it instead of aborting the rescue.
            TotalCarryResyncs++;
        }

        victim.transform.position = point;
        pair.lastSafePosition = point;
        pair.hasLastSafePosition = true;

        if (logRescueEvents)
        {
            // The enclosure check is a Physics query, so the body's collider must already be at the
            // new spot or the result describes the previous position (measured: drop-time said
            // enclosed=True while the probe, one frame later, said False).
            Physics.SyncTransforms();
            NavMeshAgent agent = pair.victimMover != null ? pair.victimMover.Agent : null;
            Transform diagThreat = pair.rescuerSensor != null ? pair.rescuerSensor.CurrentTarget : null;
            if (diagThreat == null && pair.victimSensor != null)
            {
                diagThreat = pair.victimSensor.CurrentTarget;
            }
            LayerMask diagMask = pair.rescuerSensor != null ? pair.rescuerSensor.ObstacleMask : ~0;
            float diagEye = pair.rescuerSensor != null ? pair.rescuerSensor.EyeHeight : 1.6f;
            bool diagEnclosed = diagThreat != null
                && EnemyCoverController.IsEnclosedCover(point, diagThreat.position, diagMask, diagEye, rescueEnclosureDistance);
            bool diagPocketEnclosed = diagThreat != null && pair.hasCoverPoint
                && EnemyCoverController.IsEnclosedCover(pair.coverPoint, diagThreat.position, diagMask, diagEye, rescueEnclosureDistance);
            Debug.Log("[Rescue] anchor set point=" + point.ToString("F2")
                + " transform=" + victim.transform.position.ToString("F2")
                + " flat=" + flat.ToString("F2")
                + " agentEnabled=" + (agent != null && agent.enabled)
                + " updPos=" + (agent != null && agent.updatePosition)
                + " threat=" + (diagThreat != null ? diagThreat.name : "null")
                + " threatPos=" + (diagThreat != null ? diagThreat.position.ToString("F2") : "n/a")
                + " enclosed=" + diagEnclosed
                + " pocketEnclosed=" + diagPocketEnclosed
                + " pocket=" + (pair.hasCoverPoint ? pair.coverPoint.ToString("F2") : "none"));
        }
    }

    private void CompleteDrag(RescuePair pair, bool timedOut)
    {
        EnemyAI victim = pair.victim;
        bool rangedVictim = victim != null && victim.RangedAttack != null;

        // The body trails behind the rescuer along its trail, so when the rescuer reaches the
        // pocket the body is still a little behind in the open. Anchor it on the covered point
        // before releasing so the rescue actually ends with the body inside cover.
        if (!timedOut && victim != null && pair.hasCoverPoint)
        {
            NavMeshHit coverHit;
            if (NavMesh.SamplePosition(pair.coverPoint, out coverHit, 3f, NavMesh.AllAreas))
            {
                AnchorVictimOnNavMesh(pair, coverHit.position);
                // Report the point the body was ACTUALLY dropped on (the anchor resolves the drop
                // point away from the rescuer's feet - see ResolveBodyDropPoint), not the raw
                // pocket, so LastDragAnchor matches victim.transform.position.
                LastDragAnchor = victim.transform.position;
                HasDragAnchor = true;
            }
            else
            {
                // The pocket is no longer on the NavMesh (dynamic obstacle / geometry change):
                // fall back to anchoring where the body already is, which the carry kept on-mesh.
                NavMeshHit bodyHit;
                if (NavMesh.SamplePosition(victim.transform.position, out bodyHit, 4f, NavMesh.AllAreas))
                {
                    AnchorVictimOnNavMesh(pair, bodyHit.position);
                    LastDragAnchor = bodyHit.position;
                    HasDragAnchor = true;
                }
                else
                {
                    pairBlockedUntil[victim] = Time.time + Mathf.Max(0.5f, pairRetryCooldown);
                    AbortPair(pair, "cover point left navmesh");
                    return;
                }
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
            // The drag moved the body with updatePosition=false, so the agent's internal
            // position is still the pre-drag point. Neither Warp() nor a nextPosition write
            // reliably commits the new spot: probe 7 showed the nextPosition setter silently
            // reading back the stale internal value (nextPos stayed at the last carried point),
            // and probe 19 Part 1 showed it reading back correctly yet still snapping the body
            // back when transform control was handed over. The one strategy that holds
            // deterministically is the documented re-placement (probe 19 C/D/E, probe 20 S6/S7:
            // endDev 0.00, maxDev 0.00 after a 12 m carry): disable the agent, move the
            // transform, re-enable it so the agent re-reads the transform as its new internal
            // position.
            //
            // That re-placement is NOT enough on its own: the body carries a kinematic Rigidbody
            // with interpolation ON (prefab Enemy_TamXa, m_Interpolate: 1), and such a body keeps
            // its own physics pose and re-blends the transform between the old and the new pose.
            // After a teleport the interpolator therefore pulls the transform back toward where
            // the body used to be. Probe 28 measured 24/60 snap-backs (up to 51 m) with the
            // interpolation left ON, probe 29 3/40 with only the restore; forcing
            // interpolation=None for the teleport and calling Physics.SyncTransforms() before
            // restoring it gave 0/40 in both probes. This is the same mechanism already proven
            // for the drag-lag bug (probe 16).
            if (agent.enabled)
            {
                Rigidbody teleportBody = pair.victimBody != null ? pair.victimBody : victim.GetComponent<Rigidbody>();
                if (teleportBody != null)
                {
                    teleportBody.interpolation = RigidbodyInterpolation.None;
                }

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

                Vector3 target = pos;
                if (sampled)
                {
                    target = hit.position;
                }
                else if (pair.rescuer != null && pair.rescuerMover != null && pair.rescuerMover.Agent != null
                    && pair.rescuerMover.Agent.isOnNavMesh)
                {
                    // No NavMesh anywhere near the body. Teleporting it to an unsampled point
                    // would strand the agent off-mesh, so fall back to the rescuer's own (on-mesh)
                    // position instead of leaving the victim unreachable.
                    target = pair.rescuer.transform.position;
                }
                else
                {
                    TotalOffMeshReleases++;
                }

                agent.enabled = false;
                victim.transform.position = target;
                agent.enabled = true;
                agent.updatePosition = true;
                agent.updateRotation = true;

                if (agent.isOnNavMesh)
                {
                    // ResetPath() clears the stop flag, so assert isStopped afterwards.
                    agent.ResetPath();
                    agent.velocity = Vector3.zero;
                    agent.isStopped = true;
                }

                if (logRescueEvents)
                {
                    Debug.Log("[Rescue] release commit=" + agent.isOnNavMesh + " to=" + target.ToString("F2")
                        + " nextPos=" + agent.nextPosition.ToString("F2")
                        + " transform=" + victim.transform.position.ToString("F2")
                        + " onNav=" + agent.isOnNavMesh);
                }
            }

            agent.updatePosition = true;
            agent.updateRotation = true;
        }

        // Restore the render interpolation the drag disabled (see LockVictim). The physics pose
        // must be flushed first: restoring Interpolate while the physics pose is still the
        // pre-teleport one lets the interpolator drag the body back (probe 28/29).
        Rigidbody victimBody = pair.victimBody;
        if (victimBody == null)
        {
            victimBody = victim.GetComponent<Rigidbody>();
        }
        if (victimBody != null)
        {
            Physics.SyncTransforms();
            if (pair.hasVictimInterpolation)
            {
                victimBody.interpolation = pair.victimInterpolation;
                pair.hasVictimInterpolation = false;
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
        public float settleStartTime = -1f;
        public float approachStartTime;
        public Vector3 lastSafePosition;
        public bool hasLastSafePosition;
        public Rigidbody victimBody;
        public RigidbodyInterpolation victimInterpolation;
        public bool hasVictimInterpolation;
        public Vector3 lastRescuerPos;
        public bool hasLastRescuerPos;
        public readonly List<Vector3> trail = new List<Vector3>(160);
    }

    /// <summary>Runner role instance: one per call (victim), max 1 Runner per call.</summary>
    private sealed class RunnerCall
    {
        public EnemyAI runner;
        public EnemyAI victim;
        public EnemyNavMover runnerMover;
        public EnemyTargetSensor runnerSensor;
        public EnemyTargetSensor victimSensor;
        public float expireTime;
        // Stall detection: a Runner that stops closing the gap to a Medic it has no route to must
        // not idle until the TTL. -1 = no measurement yet.
        public EnemyMedicController stallMedic;
        public float stallStartTime = -1f;
        public float stallFlatAtStart = -1f;
        public bool stallRepathTried;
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
