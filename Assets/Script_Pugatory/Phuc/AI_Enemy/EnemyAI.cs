using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum EnemyState { Idle, Chase, Attack, Return, Patrol, Investigate, Suspect, Ambush }

/// <summary>
/// Orchestrator only: reads EnemyTargetSensor, drives EnemyNavMover, and calls into whichever
/// combat component is present (EnemyMeleeAttack or EnemyRangedAttack — exactly one should be
/// attached; that choice IS the melee/ranged classification). Contains no detection, no
/// pathfinding math and no damage logic of its own, so each concern stays in one place.
///
/// Auto-setup: RequireComponent cascades to add EnemyTargetSensor, EnemyNavMover and (through
/// it) NavMeshAgent if any are missing, so a fresh GameObject only needs this script plus one
/// combat script dropped on it — no manual wiring required.
/// </summary>
[RequireComponent(typeof(EnemyTargetSensor))]
[RequireComponent(typeof(EnemyNavMover))]
[DisallowMultipleComponent]
public class EnemyAI : MonoBehaviour
{
    [Header("Fallback (only used if neither Melee nor Ranged attack component is attached)")]
    [SerializeField] private float fallbackAttackRange = 2f;

    [Header("Timing")]
    [Tooltip("How often the high-level state (Idle/Chase/Attack/Return) is re-evaluated. Movement itself still updates every frame.")]
    [SerializeField] private float stateCheckInterval = 0.1f;

    [Tooltip("Distance from spawn point below which the enemy is considered 'home' and goes Idle.")]
    [SerializeField] private float returnThreshold = 0.5f;

    [Header("Random Patrol")]
    [SerializeField] private bool enableRandomPatrol = true;
    [SerializeField] private float patrolRadius = 6f;
    [SerializeField] private float patrolMinWaitTime = 1f;
    [SerializeField] private float patrolMaxWaitTime = 3f;

    [Header("Investigate (last known position)")]
    [Tooltip("Toi da bao nhieu giay dung lai tai vi tri cuoi cung thay Player truoc khi chuyen sang Patrol/Return.")]
    [SerializeField] private float investigateWaitTime = 3f;

    [Header("Movement Speed & Formation Order")]
    [Tooltip("Toc do chay nhanh khi o trang thai Chase.")]
    [SerializeField] private float chaseSpeed = 6.5f;
    [Tooltip("Toc do bo chay khi phat hien luu dan (uu tien cao nhat, ke ca khi dang duoi Player).")]
    [SerializeField] private float grenadeFleeSpeed = 8.5f;
    [Tooltip("Khoang cach moi buoc bo chay tinh tu vi tri hien tai theo huong tranh luu dan.")]
    [SerializeField] private float grenadeFleeDistance = 8f;
    [Tooltip("Khoang cach gian cach phia sau giua cac quai theo thu tu uu tien (can chien truoc, mau cao truoc, mau yeu sau).")]
    [SerializeField] private float formationSpacing = 1.25f;

    [Header("Debug / Test (State & Path)")]
    [SerializeField] private EnemyState state = EnemyState.Idle;
    [Tooltip("Bat de giu nguyen trang thai chon o dropdown 'State' khi dang test trong Play Mode.")]
    [SerializeField] private bool lockStateFromInspector = false;
    [Tooltip("Hien thi vong tron cac thong so (tuan tra, tam danh, giu khoang cach, gian cach doi hinh) trong Scene.")]
    [SerializeField] private bool showParameterGizmos = true;
    [Tooltip("Hien thi duong di bang LineRenderer trong Game/Scene view.")]
    [SerializeField] private bool showPathLineRenderer = true;
    [SerializeField] private float pathLineWidth = 0.08f;

    private static readonly List<EnemyAI> s_allEnemies = new List<EnemyAI>();

    private EnemyTargetSensor sensor;
    private EnemyNavMover mover;
    private EnemyMeleeAttack meleeAttack;
    private EnemyRangedAttack rangedAttack;
    private EnemyCoverController coverController;
    private EnemyMedicController medicController;
    private HealthSystem healthSystem;
    private EnemyBodyStatusEffect bodyStatus;

    private Vector3 spawnPosition;
    private float nextStateCheck;

    private Vector3 currentPatrolPoint;
    private bool hasPatrolPoint;
    private float patrolWaitTimer;
    private float currentWaitTarget;
    private float baseAgentSpeed;
    private float combatStoppingDistance;
    private bool hasCachedBaseSpeed;
    private LineRenderer pathLine;

    private Vector3 investigatePoint;
    private float investigateTimer;
    private float investigateWaitOverride = -1f;
    private float stateOverrideUntil;
    private bool isFleeingGrenade;

    public EnemyState CurrentState => state;

    /// <summary>Per-enemy noise cursor owned by <see cref="EnemyStealthSensor"/> so one event is
    /// consumed once even when several enemies hear it.</summary>
    public int NoiseStamp { get; set; }

    /// <summary>
    /// Holds the state machine on <paramref name="newState"/> for a fixed window. Only writes the
    /// state field plus its timer; EvaluateState honours the window on its first line, so the
    /// Update priority chain (medic -> grenade flee -> rescue -> tactical -> state) is untouched.
    /// </summary>
    public void OverrideState(EnemyState newState, float durationSeconds)
    {
        state = newState;
        stateOverrideUntil = Time.time + Mathf.Max(0.05f, durationSeconds);
        hasPatrolPoint = false;
        patrolWaitTimer = 0f;
    }

    /// <summary>Points Investigate at an arbitrary world position with an explicit dwell time.</summary>
    public void SetInvestigatePoint(Vector3 point, float waitSeconds)
    {
        investigatePoint = point;
        investigateTimer = 0f;
        hasPatrolPoint = false;
        investigateWaitOverride = waitSeconds;
    }

    /// <summary>
    /// Optional external controller hook (squad relay / flanker). Returns true while the external
    /// controller owns movement and combat for this frame; EnemyAI then skips its own stopping
    /// distance / speed sync and its state run, exactly like EnemyCoverController.TickCover does.
    /// </summary>
    public System.Func<EnemyAI, Transform, bool> TacticalTick { get; set; }

    public EnemyTargetSensor Sensor
    {
        get { if (sensor == null) AutoAssignComponents(); return sensor; }
    }

    public EnemyNavMover Mover
    {
        get { if (mover == null) AutoAssignComponents(); return mover; }
    }

    public EnemyRangedAttack RangedAttack
    {
        get { if (rangedAttack == null) AutoAssignComponents(); return rangedAttack; }
    }

    public EnemyCoverController CoverController
    {
        get { if (coverController == null) AutoAssignComponents(); return coverController; }
    }

    public EnemyMedicController MedicController
    {
        get { if (medicController == null) medicController = GetComponent<EnemyMedicController>(); return medicController; }
    }

    public bool IsMedic => MedicController != null;

    public float ChaseSpeed => chaseSpeed;

    public bool IsDead
    {
        get
        {
            if (healthSystem == null) AutoAssignComponents();
            return healthSystem != null && healthSystem.DaChet;
        }
    }

    /// <summary>Single authority for slow / stun / cripple / posture. Lazily resolved because the
    /// component may be added at runtime by EnemyBodyPartHitbox.Awake on prefabs that do not
    /// serialize it.</summary>
    public EnemyBodyStatusEffect BodyStatus
    {
        get
        {
            if (bodyStatus == null)
            {
                bodyStatus = GetComponent<EnemyBodyStatusEffect>();
            }
            return bodyStatus;
        }
    }

    /// <summary>True while this unit has a permanent leg cripple.</summary>
    public bool IsCrippled => BodyStatus != null && BodyStatus.DangBiGayChan;

    /// <summary>
    /// Optional external controller hook for the crippled-rescue coordinator (drag / being
    /// dragged). Same contract as <see cref="TacticalTick"/>: return true to own movement and
    /// combat for this frame. It runs before the squad hook so a dragged body is never also
    /// driven by squad relay logic.
    /// </summary>
    public System.Func<EnemyAI, Transform, bool> RescueTick { get; set; }

    /// <summary>Set by the rescue coordinator while this unit is part of an active drag pair.</summary>
    public bool RescueBusy { get; set; }

    /// <summary>Read-only view of the live enemy registry (enabled EnemyAI components only).</summary>
    public static IReadOnlyList<EnemyAI> AllEnemies => s_allEnemies;

    public float FormationPriorityScore
    {
        get
        {
            float typeBonus = IsMeleePriority() ? 100000f : 0f;
            float currentHp = healthSystem != null ? healthSystem.MauHienTai : 100f;
            float maxHpRatio = (healthSystem != null && healthSystem.MauToiDa > 0.01f)
                ? (healthSystem.MauHienTai / healthSystem.MauToiDa) * 100f
                : 50f;
            return typeBonus + currentHp * 10f + maxHpRatio;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticEnemies()
    {
        s_allEnemies.Clear();
    }

    private void OnEnable()
    {
        AutoAssignComponents();

        // Idempotent attach so runtime-spawned prefab instances get the stealth authority too.
        // Separate component, so it survives EnemyWallClimber setting this component's enabled=false.
        if (!TryGetComponent(out EnemyStealthSensor _))
        {
            gameObject.AddComponent<EnemyStealthSensor>();
        }

        // Same idempotent attach for the melee ambusher brain (runtime-spawned instances).
        EnemyGrappleController.EnsureAttached(this);

        if (healthSystem != null && healthSystem.DaChet)
        {
            enabled = false;
            return;
        }

        if (!s_allEnemies.Contains(this))
        {
            s_allEnemies.Add(this);
        }
    }

    private void OnDisable()
    {
        s_allEnemies.Remove(this);
        if (pathLine != null)
        {
            pathLine.enabled = false;
        }
    }

    private void AutoAssignComponents()
    {
        if (sensor == null) sensor = GetComponent<EnemyTargetSensor>();
        if (mover == null) mover = GetComponent<EnemyNavMover>();
        if (meleeAttack == null) meleeAttack = GetComponent<EnemyMeleeAttack>();
        if (rangedAttack == null) rangedAttack = GetComponent<EnemyRangedAttack>();
        if (coverController == null) coverController = GetComponent<EnemyCoverController>();
        if (medicController == null) medicController = GetComponent<EnemyMedicController>();
        if (healthSystem == null) healthSystem = GetComponent<HealthSystem>();
    }

    private bool IsMeleePriority()
    {
        return meleeAttack != null || rangedAttack == null;
    }

    private void Awake()
    {
        AutoAssignComponents();
        CacheBaseAgentSpeed();
        EnsurePathLineRenderer();
    }

    private void Start()
    {
        AutoAssignComponents();
        if (healthSystem != null && healthSystem.DaChet)
        {
            enabled = false;
            return;
        }

        spawnPosition = transform.position;
        CacheBaseAgentSpeed();
        RefreshCombatStoppingDistance();

        mover.SetStoppingDistance(combatStoppingDistance);

        if (enableRandomPatrol)
        {
            state = EnemyState.Patrol;
            SyncStoppingDistanceForState();
            PickNextPatrolPoint();
        }
    }

    private void Update()
    {
        AutoAssignComponents();

        if (healthSystem != null && healthSystem.DaChet)
        {
            if (mover != null) mover.Stop();
            if (pathLine != null) pathLine.enabled = false;
            enabled = false;
            return;
        }

        // Medic channel runs before grenade flee so a grenade abort releases the victim and lets
        // TryHandleGrenadeFlee drive the medic away immediately. While channeling, TickMedic
        // returns true and owns the frame (no combat/movement from normal AI).
        if (MedicController != null && MedicController.TickMedic(this))
        {
            UpdatePathLineRenderer();
            return;
        }

        // Uu tien cao nhat: thay luu dan la bo chay ngay, ke ca khi dang duoi/danh Player.
        // Quai da gay chan vinh vien thi KHONG bo chay nua (khong the chay), chi tiep tuc chien dau.
        if (!IsCrippled && TryHandleGrenadeFlee())
        {
            UpdatePathLineRenderer();
            return;
        }

        if (!lockStateFromInspector && Time.time >= nextStateCheck)
        {
            nextStateCheck = Time.time + stateCheckInterval;
            EvaluateState();
        }

        // Optional crippled-rescue coordinator (drag / dragged). Runs before the squad hook so a
        // body being carried is never simultaneously driven by relay logic.
        if (RescueTick != null)
        {
            Transform rescueTarget = sensor != null ? sensor.CurrentTarget : null;
            if (RescueTick(this, rescueTarget))
            {
                UpdatePathLineRenderer();
                return;
            }
        }

        // Optional tactical controller (squad relay / flanker). Returning true means it owns
        // movement and combat this frame, so our own stopping-distance / speed sync must not run
        // (same contract as EnemyCoverController.TickCover).
        if (TacticalTick != null)
        {
            Transform tacticalTarget = sensor != null ? sensor.CurrentTarget : null;
            if (tacticalTarget != null && TacticalTick(this, tacticalTarget))
            {
                UpdatePathLineRenderer();
                return;
            }
        }

        SyncStoppingDistanceForState();
        UpdateMovementSpeed();
        RunState();
        UpdatePathLineRenderer();
    }

    private bool TryHandleGrenadeFlee()
    {
        if (sensor == null || !sensor.HasGrenadeThreat)
        {
            isFleeingGrenade = false;
            return false;
        }

        // Gay chan = khong the chay: khong duoc ghi de isStopped/speed/destination cua agent.
        if (IsCrippled)
        {
            isFleeingGrenade = false;
            return false;
        }

        isFleeingGrenade = true;
        hasPatrolPoint = false;
        patrolWaitTimer = 0f;

        NavMeshAgent agent = mover != null ? mover.Agent : GetComponent<NavMeshAgent>();
        if (agent == null)
        {
            return true;
        }

        if (!agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit selfHit, 4f, NavMesh.AllAreas))
        {
            agent.Warp(selfHit.position);
        }

        if (!agent.isOnNavMesh)
        {
            return true;
        }

        CacheBaseAgentSpeed();
        float fleeSpeed = grenadeFleeSpeed > 0.01f
            ? grenadeFleeSpeed
            : (chaseSpeed > 0.01f ? chaseSpeed : baseAgentSpeed);

        agent.isStopped = false;
        agent.stoppingDistance = 0.2f;
        agent.speed = fleeSpeed;

        Vector3 awayDir = transform.position - sensor.NearestGrenadePosition;
        awayDir.y = 0f;
        if (awayDir.sqrMagnitude < 0.0001f)
        {
            awayDir = -transform.forward;
            awayDir.y = 0f;
        }
        if (awayDir.sqrMagnitude < 0.0001f)
        {
            awayDir = Vector3.back;
        }
        awayDir.Normalize();

        float stepDist = Mathf.Max(3f, grenadeFleeDistance);
        float[] angleOffsets = { 0f, 35f, -35f, 75f, -75f, 115f, -115f, 180f };

        for (int i = 0; i < angleOffsets.Length; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, angleOffsets[i], 0f) * awayDir;
            Vector3 candidate = transform.position + dir * stepDist;

            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 4.5f, NavMesh.AllAreas))
            {
                agent.SetDestination(hit.position);
                return true;
            }
        }

        agent.SetDestination(transform.position + awayDir * stepDist);
        return true;
    }

    private void SyncStoppingDistanceForState()
    {
        if (mover == null || mover.Agent == null)
        {
            return;
        }

        float desiredStopping = state == EnemyState.Patrol
            ? Mathf.Min(0.35f, Mathf.Max(0.15f, patrolRadius * 0.15f))
            : (state == EnemyState.Investigate ? 0.35f : combatStoppingDistance);

        if (!Mathf.Approximately(mover.Agent.stoppingDistance, desiredStopping))
        {
            mover.SetStoppingDistance(desiredStopping);
        }
    }

    private void CacheBaseAgentSpeed()
    {
        NavMeshAgent agent = mover != null ? mover.Agent : GetComponent<NavMeshAgent>();
        if (agent == null)
        {
            return;
        }

        if (!hasCachedBaseSpeed && agent.speed > 0.01f)
        {
            baseAgentSpeed = agent.speed;
            hasCachedBaseSpeed = true;
        }
        else if (!hasCachedBaseSpeed)
        {
            baseAgentSpeed = 3.5f;
            hasCachedBaseSpeed = true;
        }
    }

    private void UpdateMovementSpeed()
    {
        CacheBaseAgentSpeed();
        NavMeshAgent agent = mover != null ? mover.Agent : null;
        if (agent == null || !hasCachedBaseSpeed)
        {
            return;
        }

        float targetSpeed = baseAgentSpeed;
        if (isFleeingGrenade && grenadeFleeSpeed > 0f)
        {
            targetSpeed = grenadeFleeSpeed;
        }
        else if ((state == EnemyState.Chase || state == EnemyState.Investigate) && chaseSpeed > 0f)
        {
            targetSpeed = chaseSpeed;
        }

        // Speed is written ONLY through the single authority (EnemyBodyStatusEffect), which
        // multiplies it by the active slow / cripple / stun factor. Writing agent.speed directly
        // here is what used to erase leg slow and stun.
        if (bodyStatus != null)
        {
            bodyStatus.DatTocDoMongMuon(targetSpeed);
            return;
        }

        if (IsCrippled)
        {
            // No authority present but the unit is crippled: never write a non-zero speed.
            if (agent.isOnNavMesh)
            {
                agent.speed = 0f;
            }
            return;
        }

        if (targetSpeed > 0.01f && !Mathf.Approximately(agent.speed, targetSpeed))
        {
            agent.speed = targetSpeed;
        }
    }

    /// <summary>
    /// Recomputes the melee/ranged stopping distance from the live combat components. Called by
    /// EnemyBodyStatusEffect when the unit becomes crippled, because a crippled melee unit gains
    /// a slightly longer reach.
    /// </summary>
    public void RefreshCombatStoppingDistance()
    {
        if (rangedAttack != null)
        {
            combatStoppingDistance = rangedAttack.PreferredMinDistance;
        }
        else if (meleeAttack != null)
        {
            combatStoppingDistance = meleeAttack.AttackRange * 0.85f;
        }
        else
        {
            combatStoppingDistance = fallbackAttackRange * 0.85f;
        }
    }

    private void EnsurePathLineRenderer()
    {
        if (!showPathLineRenderer)
        {
            if (pathLine != null)
            {
                pathLine.enabled = false;
            }
            return;
        }

        if (pathLine == null)
        {
            pathLine = GetComponent<LineRenderer>();
            if (pathLine == null)
            {
                pathLine = gameObject.AddComponent<LineRenderer>();
            }
        }

        pathLine.enabled = true;
        pathLine.useWorldSpace = true;
        pathLine.startWidth = pathLineWidth;
        pathLine.endWidth = pathLineWidth;
        pathLine.numCapVertices = 4;

        if (pathLine.sharedMaterial == null)
        {
            Shader unlitShader = Shader.Find("Sprites/Default");
            if (unlitShader != null)
            {
                pathLine.sharedMaterial = new Material(unlitShader);
                pathLine.sharedMaterial.color = Color.cyan;
            }
        }
    }

    private void UpdatePathLineRenderer()
    {
        if (!showPathLineRenderer)
        {
            if (pathLine != null && pathLine.enabled)
            {
                pathLine.enabled = false;
            }
            return;
        }

        if (pathLine == null)
        {
            EnsurePathLineRenderer();
            if (pathLine == null) return;
        }

        pathLine.enabled = true;
        pathLine.startWidth = pathLineWidth;
        pathLine.endWidth = pathLineWidth;

        NavMeshAgent agent = mover != null ? mover.Agent : null;
        if (agent == null || !agent.isOnNavMesh || !agent.hasPath || agent.path.corners.Length == 0)
        {
            pathLine.positionCount = 0;
            return;
        }

        Vector3[] corners = agent.path.corners;
        pathLine.positionCount = corners.Length;
        for (int i = 0; i < corners.Length; i++)
        {
            pathLine.SetPosition(i, corners[i] + Vector3.up * 0.15f);
        }
    }

    private void EvaluateState()
    {
        // A stealth / grapple tier owns the state for its window; the normal evaluator must not
        // stomp it. This is the only place the override is consumed, so Update's call order is
        // unchanged. A live target always wins: an enemy that actually sees the player drops the
        // override instead of standing in a sweep while being shot.
        if (Time.time < stateOverrideUntil && sensor.CurrentTarget == null)
        {
            return;
        }
        stateOverrideUntil = 0f;

        Transform target = sensor.CurrentTarget;

        if (target == null)
        {
            if (state != EnemyState.Investigate && state != EnemyState.Patrol && state != EnemyState.Return
                && sensor.HasLastKnownPosition)
            {
                investigatePoint = sensor.LastKnownPosition;
                investigateTimer = 0f;
                state = EnemyState.Investigate;
                return;
            }

            if (state == EnemyState.Investigate)
            {
                return;
            }

            if (enableRandomPatrol)
            {
                if (state != EnemyState.Patrol)
                {
                    state = EnemyState.Patrol;
                    hasPatrolPoint = false;
                }
                return;
            }

            bool atHome = (transform.position - spawnPosition).sqrMagnitude <= returnThreshold * returnThreshold;
            state = atHome ? EnemyState.Idle : EnemyState.Return;
            return;
        }

        sensor.ConsumeLastKnownPosition();
        hasPatrolPoint = false;
        patrolWaitTimer = 0f;

        if (rangedAttack != null)
        {
            // Ranged units proactively fight and seek cover as soon as the player is inside
            // shooting range; they only fall back to Chase once the player is beyond
            // preferredMaxDistance (they then need to close the gap to re-engage).
            bool inShootRange = sensor.DistanceToPlayer <= rangedAttack.PreferredMaxDistance;
            state = inShootRange ? EnemyState.Attack : EnemyState.Chase;
        }
        else if (meleeAttack != null)
        {
            bool inMeleeRange = sensor.DistanceToPlayer <= meleeAttack.AttackRange;
            state = (inMeleeRange && sensor.HasLineOfSight) ? EnemyState.Attack : EnemyState.Chase;
        }
        else
        {
            state = sensor.DistanceToPlayer <= fallbackAttackRange ? EnemyState.Attack : EnemyState.Chase;
        }
    }

    private void RunState()
    {
        // Gay chan vinh vien = khoa di chuyen hoan toan. Khong tuan tra, khong duoi, khong keo gian:
        // quai dung tai cho, xoay ve muc tieu va tu ve (melee voi tam voi tang / ranged neu co LOS).
        if (IsCrippled)
        {
            HandleCrippledHold();
            return;
        }

        switch (state)
        {
            case EnemyState.Idle:
                mover.Stop();
                break;

            case EnemyState.Patrol:
                HandlePatrol();
                break;

            case EnemyState.Investigate:
                HandleInvestigate();
                break;

            case EnemyState.Return:
                mover.MoveTo(GetFormationDestination(spawnPosition, isChasing: false));
                if (mover.ReachedDestination)
                {
                    state = EnemyState.Idle;
                }
                break;

            case EnemyState.Chase:
                HandleChase();
                break;

            case EnemyState.Attack:
                HandleAttack();
                break;

            case EnemyState.Suspect:
                // Sweep rotation and the flashlight are owned by EnemyStealthSensor.
                mover.Stop();
                break;

            case EnemyState.Ambush:
                // Hide-point positioning and the lunge are owned by EnemyGrappleController.
                break;
        }
    }

    private int CountHigherPriorityAllies()
    {
        float myScore = FormationPriorityScore;
        int higherCount = 0;

        for (int i = 0; i < s_allEnemies.Count; i++)
        {
            EnemyAI other = s_allEnemies[i];
            if (other == null || other == this || !other.isActiveAndEnabled)
            {
                continue;
            }

            if (other.healthSystem != null && other.healthSystem.DaChet)
            {
                continue;
            }

            if (Mathf.Abs(other.transform.position.y - transform.position.y) > 4f)
            {
                continue;
            }

            float otherScore = other.FormationPriorityScore;
            if (otherScore > myScore + 0.01f)
            {
                higherCount++;
            }
            else if (Mathf.Abs(otherScore - myScore) <= 0.01f && other.GetInstanceID() < GetInstanceID())
            {
                higherCount++;
            }
        }

        return higherCount;
    }

    private Vector3 GetFormationDestination(Vector3 rawDestination, bool isChasing)
    {
        float spacing = Mathf.Max(0.25f, formationSpacing);
        int rankBehind = CountHigherPriorityAllies();
        if (rankBehind <= 0)
        {
            return rawDestination;
        }

        Vector3 forwardDir = rawDestination - transform.position;
        forwardDir.y = 0f;
        if (forwardDir.sqrMagnitude <= 0.0001f)
        {
            forwardDir = transform.forward;
            forwardDir.y = 0f;
        }
        if (forwardDir.sqrMagnitude <= 0.0001f)
        {
            forwardDir = Vector3.forward;
        }
        forwardDir.Normalize();

        float maxOffset = isChasing ? Mathf.Max(spacing * 1.5f, combatStoppingDistance * 0.75f) : spacing * 3f;
        float offsetDistance = Mathf.Min(maxOffset, rankBehind * spacing * 0.65f);
        return rawDestination - forwardDir * offsetDistance;
    }

    private void HandlePatrol()
    {
        if (!enableRandomPatrol)
        {
            state = EnemyState.Return;
            return;
        }

        if (!hasPatrolPoint)
        {
            PickNextPatrolPoint();
        }

        if (hasPatrolPoint)
        {
            Vector3 patrolTarget = GetFormationDestination(currentPatrolPoint, isChasing: false);
            bool moved = mover.MoveTo(patrolTarget);
            if (!moved)
            {
                hasPatrolPoint = false;
                return;
            }

            if (mover.ReachedDestination)
            {
                mover.Stop();
                patrolWaitTimer += Time.deltaTime;
                if (patrolWaitTimer >= currentWaitTarget)
                {
                    patrolWaitTimer = 0f;
                    hasPatrolPoint = false;
                }
            }
        }
    }

    private void HandleInvestigate()
    {
        Vector3 dest = GetFormationDestination(investigatePoint, isChasing: false);
        bool moved = mover.MoveTo(dest);

        if (!moved)
        {
            FinishInvestigate();
            return;
        }

        if (mover.ReachedDestination)
        {
            mover.Stop();
            investigateTimer += Time.deltaTime;
            float wait = investigateWaitOverride > 0f ? investigateWaitOverride : investigateWaitTime;
            if (investigateTimer >= Mathf.Max(0.1f, wait))
            {
                FinishInvestigate();
            }
        }
    }

    private void FinishInvestigate()
    {
        sensor.ConsumeLastKnownPosition();
        investigateTimer = 0f;
        investigateWaitOverride = -1f;
        hasPatrolPoint = false;
        state = enableRandomPatrol ? EnemyState.Patrol : EnemyState.Return;
    }

    private void PickNextPatrolPoint()
    {
        Vector3 origin = Application.isPlaying ? spawnPosition : transform.position;
        float radius = Mathf.Max(0.5f, patrolRadius);

        for (int attempt = 0; attempt < 6; attempt++)
        {
            Vector2 randomCircle = Random.insideUnitCircle * radius;
            Vector3 candidate = new Vector3(origin.x + randomCircle.x, origin.y, origin.z + randomCircle.y);

            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, Mathf.Max(2f, radius), NavMesh.AllAreas))
            {
                currentPatrolPoint = hit.position;
                hasPatrolPoint = true;
                patrolWaitTimer = 0f;
                currentWaitTarget = Mathf.Max(0f, Random.Range(patrolMinWaitTime, patrolMaxWaitTime));
                return;
            }
        }

        currentPatrolPoint = origin;
        hasPatrolPoint = true;
        patrolWaitTimer = 0f;
        currentWaitTarget = Mathf.Max(0f, Random.Range(patrolMinWaitTime, patrolMaxWaitTime));
    }

    private void HandleCrippledHold()
    {
        // Dung yen tuyet doi: agent bi khoa boi EnemyBodyStatusEffect, o day chi xoay huong va ban/da.
        mover.Stop();

        Transform target = sensor != null ? sensor.CurrentTarget : null;
        if (target == null)
        {
            return;
        }

        FaceTarget(target.position);

        if (meleeAttack != null)
        {
            meleeAttack.TryAttack(target);
        }
        else if (rangedAttack != null && sensor.HasLineOfSight)
        {
            rangedAttack.TryAttack(target);
        }
    }

    private void HandleChase()
    {
        Transform target = sensor.CurrentTarget;
        if (target == null)
        {
            return;
        }

        // Quai gay chan khong duoc doi vi tri du chi mot buoc (ke ca keo gian khoang cach).
        if (IsCrippled)
        {
            HandleCrippledHold();
            return;
        }

        if (coverController != null && rangedAttack != null && coverController.TickCover(target))
        {
            return;
        }

        if (rangedAttack != null && sensor.HasLineOfSight && sensor.DistanceToPlayer < rangedAttack.PreferredMinDistance)
        {
            Vector3 away = transform.position - target.position;
            away.y = 0f;
            away = away.sqrMagnitude > 0.0001f ? away.normalized : -transform.forward;
            mover.MoveTo(transform.position + away * 3f);
            FaceTarget(target.position);
            if (sensor.DistanceToPlayer <= rangedAttack.PreferredMaxDistance)
            {
                rangedAttack.TryAttack(target);
            }
            return;
        }

        Vector3 chaseDest = GetFormationDestination(target.position, isChasing: true);
        mover.MoveTo(chaseDest);
    }

    private void HandleAttack()
    {
        Transform target = sensor.CurrentTarget;
        if (target == null)
        {
            return;
        }

        if (IsCrippled)
        {
            HandleCrippledHold();
            return;
        }

        if (coverController != null && rangedAttack != null && coverController.TickCover(target))
        {
            return;
        }

        if (rangedAttack != null && sensor.HasLineOfSight && sensor.DistanceToPlayer < rangedAttack.PreferredMinDistance)
        {
            Vector3 away = transform.position - target.position;
            away.y = 0f;
            away = away.sqrMagnitude > 0.0001f ? away.normalized : -transform.forward;
            mover.MoveTo(transform.position + away * 2.5f);
        }
        else
        {
            mover.Stop();
        }

        FaceTarget(target.position);

        if (meleeAttack != null)
        {
            meleeAttack.TryAttack(target);
        }
        else if (rangedAttack != null)
        {
            // Ranged units enter Attack state purely on distance (so they proactively seek cover
            // and fight), therefore the shot itself must still require an unobstructed line.
            if (sensor.HasLineOfSight)
            {
                rangedAttack.TryAttack(target);
            }
        }
    }

    private void FaceTarget(Vector3 targetPosition)
    {
        Vector3 dir = targetPosition - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f)
        {
            return;
        }
        Quaternion look = Quaternion.LookRotation(dir);
        transform.rotation = Quaternion.Slerp(transform.rotation, look, 10f * Time.deltaTime);
    }

    private static void DrawCircleGizmo(Vector3 center, float radius, Color color, int segments = 48)
    {
        if (radius <= 0.01f) return;

        Color prevColor = Gizmos.color;
        Gizmos.color = color;

        int safeSegments = Mathf.Max(12, segments);
        float step = (Mathf.PI * 2f) / safeSegments;
        Vector3 flatCenter = new Vector3(center.x, center.y + 0.08f, center.z);

        Vector3 prevPoint = flatCenter + new Vector3(Mathf.Cos(0f) * radius, 0f, Mathf.Sin(0f) * radius);
        for (int i = 1; i <= safeSegments; i++)
        {
            float angle = i * step;
            Vector3 nextPoint = flatCenter + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            Gizmos.DrawLine(prevPoint, nextPoint);
            prevPoint = nextPoint;
        }

        Gizmos.color = prevColor;
    }

    private void OnDrawGizmos()
    {
        if (!showParameterGizmos) return;

        if (meleeAttack == null) meleeAttack = GetComponent<EnemyMeleeAttack>();
        if (rangedAttack == null) rangedAttack = GetComponent<EnemyRangedAttack>();

        Vector3 homeCenter = Application.isPlaying ? spawnPosition : transform.position;

        if (enableRandomPatrol)
        {
            DrawCircleGizmo(homeCenter, Mathf.Max(0.5f, patrolRadius), new Color(0.2f, 0.85f, 1f, 0.75f));
        }

        DrawCircleGizmo(homeCenter, Mathf.Max(0.1f, returnThreshold), new Color(0.3f, 1f, 0.45f, 0.7f));
        DrawCircleGizmo(transform.position, Mathf.Max(0.25f, formationSpacing), new Color(0.55f, 0.45f, 1f, 0.65f));

        if (rangedAttack != null)
        {
            DrawCircleGizmo(transform.position, rangedAttack.PreferredMinDistance, new Color(1f, 0.75f, 0.1f, 0.85f));
            DrawCircleGizmo(transform.position, rangedAttack.PreferredMaxDistance, new Color(1f, 0.25f, 0.25f, 0.85f));
        }
        else if (meleeAttack != null)
        {
            DrawCircleGizmo(transform.position, meleeAttack.AttackRange, new Color(1f, 0.25f, 0.25f, 0.85f));
        }
        else
        {
            DrawCircleGizmo(transform.position, Mathf.Max(0.1f, fallbackAttackRange), new Color(1f, 0.25f, 0.25f, 0.85f));
        }
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 center = Application.isPlaying ? spawnPosition : transform.position;

        if (enableRandomPatrol)
        {
            Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.45f);
            Gizmos.DrawWireSphere(center, patrolRadius);

            if (hasPatrolPoint)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawSphere(currentPatrolPoint, 0.25f);
                Gizmos.DrawLine(transform.position, currentPatrolPoint);
            }
        }

        if (state == EnemyState.Investigate)
        {
            Gizmos.color = new Color(1f, 0.4f, 1f, 0.85f);
            Gizmos.DrawSphere(investigatePoint, 0.25f);
            Gizmos.DrawLine(transform.position, investigatePoint);
        }

        if (showParameterGizmos)
        {
            if (sensor == null) sensor = GetComponent<EnemyTargetSensor>();
            if (sensor != null)
            {
                DrawCircleGizmo(transform.position, 15f, new Color(1f, 0.6f, 0f, 0.45f));
            }
        }

        NavMeshAgent agent = mover != null ? mover.Agent : GetComponent<NavMeshAgent>();
        if (agent != null && agent.hasPath && agent.path.corners.Length > 1)
        {
            Gizmos.color = Color.yellow;
            Vector3[] corners = agent.path.corners;
            for (int i = 0; i < corners.Length - 1; i++)
            {
                Gizmos.DrawLine(corners[i] + Vector3.up * 0.15f, corners[i + 1] + Vector3.up * 0.15f);
                Gizmos.DrawSphere(corners[i + 1] + Vector3.up * 0.15f, 0.14f);
            }
        }

        float atkRange = rangedAttack != null
            ? rangedAttack.PreferredMaxDistance
            : (meleeAttack != null ? meleeAttack.AttackRange : fallbackAttackRange);

        Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.45f);
        Gizmos.DrawWireSphere(transform.position, atkRange);
    }
}