using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum EnemyState { Idle, Chase, Attack, Return, Patrol, Investigate }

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
    private HealthSystem healthSystem;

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
    private bool isFleeingGrenade;

    public EnemyState CurrentState => state;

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

        // Uu tien cao nhat: thay luu dan la bo chay ngay, ke ca khi dang duoi/danh Player
        if (TryHandleGrenadeFlee())
        {
            UpdatePathLineRenderer();
            return;
        }

        if (!lockStateFromInspector && Time.time >= nextStateCheck)
        {
            nextStateCheck = Time.time + stateCheckInterval;
            EvaluateState();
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

        if (targetSpeed > 0.01f && !Mathf.Approximately(agent.speed, targetSpeed))
        {
            agent.speed = targetSpeed;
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
            bool inShootRange = sensor.DistanceToPlayer <= rangedAttack.PreferredMaxDistance;
            state = (sensor.HasLineOfSight && inShootRange) ? EnemyState.Attack : EnemyState.Chase;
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
            if (investigateTimer >= Mathf.Max(0.1f, investigateWaitTime))
            {
                FinishInvestigate();
            }
        }
    }

    private void FinishInvestigate()
    {
        sensor.ConsumeLastKnownPosition();
        investigateTimer = 0f;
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

    private void HandleChase()
    {
        Transform target = sensor.CurrentTarget;
        if (target == null)
        {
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
            rangedAttack.TryAttack(target);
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